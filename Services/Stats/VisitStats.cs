using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Nights.Data;
using Nights.Infrastructure.Middleware;
using Nights.Models.Entities;
using Nights.Services.Implementations;

namespace Nights.Services.Stats;

/// <summary>
/// Ziyaret sayacı. İstekler yalnızca bellekte sayılır, dakikada bir toplu yazılır; böylece
/// sayfa açılışına veritabanı yükü binmez. IP adresi hiçbir yere yazılmaz: gün içinde
/// "aynı ziyaretçi mi" sorusu, her gün değişen rastgele anahtarla alınan özetle yanıtlanır.
/// </summary>
public sealed class VisitCounter
{
    private const int MaxPathsPerDay = 400;
    private const int MaxVisitorsPerDay = 100_000;

    public sealed record Pending(DateOnly Day, string Path, int Views, int Visitors);

    private readonly Lock _gate = new();
    private readonly Dictionary<(DateOnly Day, string Path), (int Views, int Visitors)> _pending = [];
    private readonly HashSet<string> _seen = new(StringComparer.Ordinal);
    private readonly HashSet<string> _paths = new(StringComparer.Ordinal);
    private DateOnly _day;
    private byte[] _dailyKey = RandomNumberGenerator.GetBytes(32);

    public static DateOnly Today => DateOnly.FromDateTime(AuditLogService.ToTurkeyTime(DateTime.UtcNow));

    public void Record(string path, string? ip, string? userAgent)
    {
        lock (_gate)
        {
            var today = Today;
            if (today != _day)
            {
                _day = today;
                _seen.Clear();
                _paths.Clear();
                _dailyKey = RandomNumberGenerator.GetBytes(32);
            }

            // Rastgele adreslerle tablo şişirilemesin
            if (!_paths.Contains(path) && (_paths.Count >= MaxPathsPerDay || !_paths.Add(path)))
                path = "(diğer)";

            var visitor = Convert.ToHexString(HMACSHA256.HashData(_dailyKey, Encoding.UTF8.GetBytes($"{ip}|{userAgent}")).AsSpan(0, 12));
            Add(today, path, IsNew($"{visitor}|{path}"));
            Add(today, DailyPageView.AllPaths, IsNew(visitor));
        }
    }

    private bool IsNew(string key) => _seen.Count < MaxVisitorsPerDay && _seen.Add(key);

    private void Add(DateOnly day, string path, bool newVisitor)
    {
        var current = _pending.GetValueOrDefault((day, path));
        _pending[(day, path)] = (current.Views + 1, current.Visitors + (newVisitor ? 1 : 0));
    }

    public List<Pending> Drain()
    {
        lock (_gate)
        {
            var result = _pending.Select(p => new Pending(p.Key.Day, p.Key.Path, p.Value.Views, p.Value.Visitors)).ToList();
            _pending.Clear();
            return result;
        }
    }

    public void PutBack(IEnumerable<Pending> items)
    {
        lock (_gate)
        {
            foreach (var item in items)
            {
                var current = _pending.GetValueOrDefault((item.Day, item.Path));
                _pending[(item.Day, item.Path)] = (current.Views + item.Views, current.Visitors + item.Visitors);
            }
        }
    }
}

public sealed class VisitStatsFlushWorker(
    VisitCounter counter,
    IServiceScopeFactory scopes,
    ILogger<VisitStatsFlushWorker> logger) : BackgroundService
{
    private const int KeepDays = 400;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        var lastCleanup = DateOnly.MinValue;
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                await FlushAsync(stoppingToken);
                if (lastCleanup == VisitCounter.Today) continue;
                lastCleanup = VisitCounter.Today;
                await CleanupAsync(stoppingToken);
            }
        }
        catch (OperationCanceledException)
        {
            // Uygulama kapanıyor
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        await FlushAsync(cancellationToken);
    }

    private async Task FlushAsync(CancellationToken ct)
    {
        var items = counter.Drain();
        if (items.Count == 0) return;
        try
        {
            using var scope = scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var days = items.Select(i => i.Day).Distinct().ToList();
            var paths = items.Select(i => i.Path).Distinct().ToList();
            var existing = await db.DailyPageViews
                .Where(v => days.Contains(v.Day) && paths.Contains(v.Path))
                .ToListAsync(ct);

            foreach (var item in items)
            {
                var row = existing.FirstOrDefault(v => v.Day == item.Day && v.Path == item.Path);
                if (row == null)
                {
                    row = new DailyPageView { Day = item.Day, Path = item.Path };
                    db.DailyPageViews.Add(row);
                    existing.Add(row);
                }
                row.Views += item.Views;
                row.Visitors += item.Visitors;
            }
            await db.SaveChangesAsync(ct);
        }
        catch (Exception ex)
        {
            counter.PutBack(items);
            if (ex is not OperationCanceledException)
                logger.LogWarning(ex, "[VisitStats] Ziyaret sayıları yazılamadı, sonraki turda yeniden denenecek.");
        }
    }

    private async Task CleanupAsync(CancellationToken ct)
    {
        try
        {
            using var scope = scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var limit = VisitCounter.Today.AddDays(-KeepDays);
            await db.DailyPageViews.Where(v => v.Day < limit).ExecuteDeleteAsync(ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "[VisitStats] Eski ziyaret kayıtları temizlenemedi.");
        }
    }
}

public sealed class VisitStatsMiddleware(RequestDelegate next, VisitCounter counter)
{
    private static readonly string[] IgnoredPrefixes =
        ["/api", "/hubs", "/live-demo", "/Admin", TailscaleAdminIpFilterMiddleware.SecretAdminPrefix, "/Identity", "/hata", "/Home/Error"];

    private static readonly string[] BotMarkers =
        ["bot", "crawl", "spider", "slurp", "curl", "wget", "python", "http", "preview", "monitor", "scan"];

    public async Task InvokeAsync(HttpContext context)
    {
        // Yol, sonraki ara katmanlar (hata sayfası gibi) değiştirmeden okunur
        var path = context.Request.Path.Value ?? "/";
        await next(context);

        if (!HttpMethods.IsGet(context.Request.Method) ||
            context.Response.StatusCode != StatusCodes.Status200OK ||
            context.Response.ContentType?.StartsWith("text/html", StringComparison.OrdinalIgnoreCase) != true ||
            context.Request.Headers.XRequestedWith.Count > 0 ||
            IgnoredPrefixes.Any(p => path.StartsWith(p, StringComparison.OrdinalIgnoreCase)))
            return;

        var agent = context.Request.Headers.UserAgent.ToString();
        if (agent.Length < 20 || BotMarkers.Any(m => agent.Contains(m, StringComparison.OrdinalIgnoreCase)))
            return;

        path = path.TrimEnd('/').ToLowerInvariant();
        if (path.Length == 0) path = "/";
        if (path.Length > 200) path = path[..200];
        counter.Record(path, context.Connection.RemoteIpAddress?.ToString(), agent);
    }
}
