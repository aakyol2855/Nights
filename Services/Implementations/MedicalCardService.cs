using System.Collections.Concurrent;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Encodings.Web;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Nights.Data;
using Nights.Models.Entities;

namespace Nights.Services.Implementations;

/// <summary>
/// Tıp kartlarının çalışma tarafı. Sunucu zayıf bir Wi-Fi kartıyla çalıştığı için her paket bir kez sıkıştırılıp
/// bellekte tutulur, tarayıcı da onu sürümü değişene kadar saklar; kart başına istek yoktur.
/// </summary>
public sealed partial class MedicalCardService(ApplicationDbContext db, IMemoryCache cache, IWebHostEnvironment env)
{
    public const int MaxProgressPerRequest = 200;
    private static readonly DateTime Earliest = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly ConcurrentDictionary<int, SemaphoreSlim> PackLocks = new();

    public sealed record PackInfo(int Id, int Version, int Cards);

    /// <summary>State boşsa kart hiç çalışılmamış hale döner (geri alma).</summary>
    public sealed record ProgressItem(string Key, long UpdatedMs, ProgressState? State);
    public sealed record ProgressState(double IntervalDays, long DueMs, int Reviews, int Lapses, long FirstMs);

    [GeneratedRegex("^[0-9a-f]{8,16}$")]
    private static partial Regex KeyPattern();

    public static bool IsKey(string? value) => value != null && KeyPattern().IsMatch(value);

    public static string ImageDirectory(IWebHostEnvironment env) =>
        Path.Combine(env.ContentRootPath, "Storage", "uploads", "tip-kartlari");

    public string? ImagePath(string hash)
    {
        if (!IsKey(hash)) return null;
        var path = Path.Combine(ImageDirectory(env), hash + ".webp");
        return File.Exists(path) ? path : null;
    }

    public Task<List<PackInfo>> GetPacksAsync(CancellationToken ct) =>
        db.MedicalCardPacks.AsNoTracking()
            .Where(p => p.IsActive)
            .OrderBy(p => p.Id)
            .Select(p => new PackInfo(p.Id, p.Version, p.Cards.Count(c => !c.IsHidden)))
            .ToListAsync(ct);

    /// <summary>Paketin sıkıştırılmış JSON hali; paket yoksa ya da kapalıysa null.</summary>
    public async Task<(byte[] Body, int Version)?> GetPackBodyAsync(int id, bool brotli, CancellationToken ct)
    {
        var version = await db.MedicalCardPacks.AsNoTracking()
            .Where(p => p.Id == id && p.IsActive).Select(p => (int?)p.Version).FirstOrDefaultAsync(ct);
        if (version is not { } v) return null;

        var key = $"tipkart_{id}_{v}_{(brotli ? "br" : "gz")}";
        if (cache.TryGetValue(key, out byte[]? body)) return (body!, v);

        // Aynı anda gelen iki istek sıkıştırmayı iki kez yaptırmasın
        var gate = PackLocks.GetOrAdd(id, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(ct);
        try
        {
            if (cache.TryGetValue(key, out body)) return (body!, v);
            body = await BuildPackAsync(id, brotli, ct);
            cache.Set(key, body, new MemoryCacheEntryOptions { SlidingExpiration = TimeSpan.FromHours(12) });
            return (body, v);
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task<byte[]> BuildPackAsync(int id, bool brotli, CancellationToken ct)
    {
        var cards = await db.MedicalCards.AsNoTracking()
            .Where(c => c.PackId == id && !c.IsHidden).OrderBy(c => c.Id).ToListAsync(ct);

        var json = new MemoryStream();
        await using (var w = new Utf8JsonWriter(json, new JsonWriterOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            w.WriteStartArray();
            foreach (var c in cards)
            {
                w.WriteStartObject();
                w.WriteString("i", c.Key);
                w.WriteString("d", c.Subject);
                if (c.Topic.Length > 0) w.WriteString("k", c.Topic);
                if (c.ClassYears.Length > 0) w.WriteString("n", c.ClassYears);
                w.WriteString("o", c.Front);
                w.WriteString("a", c.Answer);
                w.WriteString("b", c.Info);
                w.WriteString("y", c.Detail);
                w.WritePropertyName("s");
                w.WriteRawValue(c.SourcesJson);
                if (c.ImageHash != null)
                {
                    w.WriteStartArray("r");
                    w.WriteStringValue(c.ImageHash);
                    w.WriteStringValue(c.ImageAuthor);
                    w.WriteStringValue(c.ImageLicence);
                    w.WriteStringValue(c.ImagePage);
                    w.WriteEndArray();
                    if (c.AsksImage) w.WriteNumber("t", 1);
                }
                w.WriteEndObject();
            }
            w.WriteEndArray();
        }

        json.Position = 0;
        var output = new MemoryStream();
        await using (Stream zip = brotli
            ? new BrotliStream(output, CompressionLevel.SmallestSize, leaveOpen: true)
            : new GZipStream(output, CompressionLevel.SmallestSize, leaveOpen: true))
        {
            await json.CopyToAsync(zip, ct);
        }
        return output.ToArray();
    }

    /// <summary>Sayfanın beklediği kısa biçim: [kart, güncelleme, aralık, sonraki, tekrar, unutma, ilk].</summary>
    public async Task<List<object[]>> GetProgressAsync(string userId, CancellationToken ct)
    {
        var rows = await db.MedicalCardProgresses.AsNoTracking().Where(p => p.UserId == userId).ToListAsync(ct);
        return rows.Select(p => new object[]
        {
            p.CardKey, ToMs(p.UpdatedAtUtc), Math.Round(p.IntervalDays, 3), ToMs(p.DueAtUtc), p.Reviews, p.Lapses, ToMs(p.FirstAtUtc)
        }).ToList();
    }

    /// <summary>Tarayıcıdan toplu gelen cevapları yazar. Aynı kartta daha yeni kayıt varsa eskisi yok sayılır.</summary>
    public async Task SaveProgressAsync(string userId, IReadOnlyList<ProgressItem> items, CancellationToken ct)
    {
        var latest = items.Where(i => IsKey(i.Key)).GroupBy(i => i.Key).ToDictionary(g => g.Key, g => g.MaxBy(i => i.UpdatedMs)!);
        var keys = latest.Keys.ToList();
        var known = await db.MedicalCards.Where(c => keys.Contains(c.Key)).Select(c => c.Key).ToListAsync(ct);
        var rows = await db.MedicalCardProgresses
            .Where(p => p.UserId == userId && keys.Contains(p.CardKey)).ToDictionaryAsync(p => p.CardKey, ct);

        foreach (var key in known)
        {
            // Saati ileri olan bir cihaz sonraki cevapları kilitlemesin
            var item = latest[key];
            var updated = FromMs(item.UpdatedMs, DateTime.UtcNow.AddMinutes(5));
            rows.TryGetValue(key, out var row);
            if (row != null && Utc(row.UpdatedAtUtc) > updated) continue;

            if (item.State is not { } state)
            {
                if (row != null) db.MedicalCardProgresses.Remove(row);
                continue;
            }

            if (row == null) db.MedicalCardProgresses.Add(row = new MedicalCardProgress { UserId = userId, CardKey = key });
            row.IntervalDays = double.IsFinite(state.IntervalDays) ? Math.Clamp(state.IntervalDays, 0, 3650) : 0;
            row.DueAtUtc = FromMs(state.DueMs, DateTime.UtcNow.AddDays(3650));
            row.Reviews = Math.Clamp(state.Reviews, 1, 100_000);
            row.Lapses = Math.Clamp(state.Lapses, 0, 100_000);
            row.FirstAtUtc = FromMs(state.FirstMs, updated);
            row.UpdatedAtUtc = updated;
        }
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Bir üyenin bir kartta tek açık bildirimi olur; yeniden gönderirse metni güncellenir.</summary>
    public async Task<bool> ReportAsync(string userId, string cardKey, string? text, CancellationToken ct)
    {
        if (!IsKey(cardKey) || !await db.MedicalCards.AnyAsync(c => c.Key == cardKey, ct)) return false;

        text = text?.Trim();
        if (text?.Length > 500) text = text[..500];

        var report = await db.MedicalCardReports
            .FirstOrDefaultAsync(r => r.UserId == userId && r.CardKey == cardKey && r.ResolvedAtUtc == null, ct);
        if (report == null) db.MedicalCardReports.Add(report = new MedicalCardReport { UserId = userId, CardKey = cardKey });
        report.Text = string.IsNullOrEmpty(text) ? null : text;
        report.CreatedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return true;
    }

    private static DateTime Utc(DateTime value) => DateTime.SpecifyKind(value, DateTimeKind.Utc);
    private static long ToMs(DateTime value) => new DateTimeOffset(Utc(value)).ToUnixTimeMilliseconds();

    private static DateTime FromMs(long ms, DateTime max)
    {
        var min = new DateTimeOffset(Earliest).ToUnixTimeMilliseconds();
        var top = new DateTimeOffset(max).ToUnixTimeMilliseconds();
        return DateTimeOffset.FromUnixTimeMilliseconds(Math.Clamp(ms, min, top)).UtcDateTime;
    }
}
