using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Nights.Data;
using Nights.Infrastructure;
using Nights.Models.Entities;
using Nights.Services.Interfaces;
using Nights.Services.Stats;

namespace Nights.Services.Implementations;

public sealed class AdminOverviewService(
    ApplicationDbContext db,
    IMemoryService memories,
    IMemoryCache cache,
    IWebHostEnvironment env) : IAdminOverviewService
{
    private const int VisitDays = 30;

    public async Task<AdminBadges> GetBadgesAsync(CancellationToken ct = default)
        => new(
            await db.Memories.CountAsync(m => !m.IsApproved, ct),
            await db.NoteComments.CountAsync(c => !c.IsApproved, ct),
            await db.ContactMessages.CountAsync(m => m.ReadAtUtc == null && !m.IsArchived, ct));

    public async Task<AdminOverview> GetOverviewAsync(CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        var dayAgo = now.AddDays(-1);
        var weekAgo = now.AddDays(-7);
        var today = VisitCounter.Today;
        var firstDay = today.AddDays(1 - VisitDays);

        var totals = await db.DailyPageViews.AsNoTracking()
            .Where(v => v.Path == DailyPageView.AllPaths && v.Day >= firstDay)
            .ToDictionaryAsync(v => v.Day, ct);

        var topPages = await db.DailyPageViews.AsNoTracking()
            .Where(v => v.Path != DailyPageView.AllPaths && v.Day >= firstDay)
            .GroupBy(v => v.Path)
            .Select(g => new { Path = g.Key, Views = g.Sum(v => v.Views) })
            .OrderByDescending(g => g.Views)
            .Take(8)
            .ToListAsync(ct);

        var games = await db.GameScores.AsNoTracking()
            .Where(s => s.AchievedAtUtc >= weekAgo)
            .GroupBy(s => s.GameSlug)
            .Select(g => new { g.Key, Count = g.Count() })
            .OrderByDescending(g => g.Count)
            .Take(6)
            .ToListAsync(ct);

        return new AdminOverview
        {
            Badges = await GetBadgesAsync(ct),
            RecentPendingMemories = await memories.GetRecentPendingAsync(5),
            UserCount = await db.Users.CountAsync(ct),
            LockedUserCount = await db.Users.CountAsync(u => u.LockoutEnd > DateTimeOffset.UtcNow, ct),
            TwoFactorUserCount = await db.Users.CountAsync(u => u.TwoFactorEnabled, ct),
            FailedLogins24h = await db.SystemAuditLogs.CountAsync(
                l => l.TimestampUtc >= dayAgo && (l.Category == "AdminLoginFailed" || l.Category == "UserLoginFailed"), ct),
            SecurityEvents = await db.SystemAuditLogs.AsNoTracking()
                .Where(l => l.LogLevel == "Security" || l.LogLevel == "Warning" || l.LogLevel == "Error")
                .OrderByDescending(l => l.TimestampUtc)
                .Take(8)
                .ToListAsync(ct),
            Visits = Enumerable.Range(0, VisitDays)
                .Select(i => firstDay.AddDays(i))
                .Select(d => totals.TryGetValue(d, out var v) ? new DayCount(d, v.Views, v.Visitors) : new DayCount(d, 0, 0))
                .ToList(),
            TopPages = topPages.Select(p => new PathCount(p.Path, p.Views)).ToList(),
            Content =
            [
                new("Yayındaki yazı", await db.ArticleNotes.CountAsync(a => a.IsPublished, ct)),
                new("Taslak yazı", await db.ArticleNotes.CountAsync(a => !a.IsPublished, ct)),
                new("Not", await db.Notes.CountAsync(ct)),
                new("Onaylı anı", await db.Memories.CountAsync(m => m.IsApproved, ct)),
                new("Proje", await db.Projects.CountAsync(ct)),
                new("Dil kartı", await db.Flashcards.CountAsync(ct)),
                new("Tıp kartı", await db.MedicalCards.CountAsync(ct)),
                new("Bulmaca", await db.DailyPuzzles.CountAsync(ct)),
            ],
            GamesThisWeek = games.Select(g => new NamedCount(g.Key, g.Count)).ToList(),
            UploadBytes = cache.GetOrCreate("divan_upload_bytes", e =>
            {
                e.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(10);
                var dir = new DirectoryInfo(Path.Combine(env.ContentRootPath, "Storage"));
                return dir.Exists ? dir.EnumerateFiles("*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true }).Sum(f => f.Length) : 0;
            }),
            DiskFreeBytes = new DriveInfo(env.ContentRootPath).AvailableFreeSpace,
            MemoryBytes = Environment.WorkingSet,
            StartedAtUtc = Process.GetCurrentProcess().StartTime.ToUniversalTime(),
            Version = Ui.AppVersion
        };
    }
}
