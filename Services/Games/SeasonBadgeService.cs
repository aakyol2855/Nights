using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Nights.Data;
using Nights.Models.Entities;
using Nights.Services.Interfaces;

namespace Nights.Services.Games;

public interface ISeasonBadgeService
{
    Task<List<SeasonBadge>> GetRecentBadgesAsync(int count = 12, CancellationToken ct = default);
    Task<Dictionary<string, List<SeasonBadge>>> GetBadgesByPlayerAsync(CancellationToken ct = default);
    Task<(bool Success, string Message, SeasonBadge? Badge)> CloseSeasonAndAwardChampionAsync(
        string seasonKey,
        string periodType,
        string gameSlug,
        string badgeTitle,
        string? awardedBy,
        CancellationToken ct = default);
    Task<(bool Success, string Message)> SoftDeleteBadgeAsync(int badgeId, string? deletedBy, CancellationToken ct = default);
}

public sealed partial class SeasonBadgeService : ISeasonBadgeService
{
    private const string BadgesCacheKey = "Divan.Oyunhane.SeasonBadges.All";
    private const string ScoreCacheVersionKey = "Divan.Oyunhane.CacheVersion";

    private readonly ApplicationDbContext _context;
    private readonly IMemoryCache _cache;
    private readonly IAuditLogService _auditLogService;

    [GeneratedRegex(@"^\d{4}-(0[1-9]|1[0-2])$")]
    private static partial Regex MonthlyKeyRegex();

    [GeneratedRegex(@"^\d{4}-W(0[1-9]|[1-4]\d|5[0-3])$")]
    private static partial Regex WeeklyKeyRegex();

    public SeasonBadgeService(
        ApplicationDbContext context,
        IMemoryCache cache,
        IAuditLogService auditLogService)
    {
        _context = context;
        _cache = cache;
        _auditLogService = auditLogService;
    }

    public async Task<List<SeasonBadge>> GetRecentBadgesAsync(int count = 12, CancellationToken ct = default)
    {
        var all = await GetAllCachedAsync(ct);
        return all.Take(Math.Clamp(count, 1, 50)).ToList();
    }

    public async Task<Dictionary<string, List<SeasonBadge>>> GetBadgesByPlayerAsync(CancellationToken ct = default)
    {
        var all = await GetAllCachedAsync(ct);
        return all
            .GroupBy(b => b.PlayerDisplayName, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);
    }

    public async Task<(bool Success, string Message, SeasonBadge? Badge)> CloseSeasonAndAwardChampionAsync(
        string seasonKey,
        string periodType,
        string gameSlug,
        string badgeTitle,
        string? awardedBy,
        CancellationToken ct = default)
    {
        var normPeriod = string.Equals(periodType, "Weekly", StringComparison.OrdinalIgnoreCase) ? "Weekly" : "Monthly";
        var normKey = (seasonKey ?? string.Empty).Trim().ToUpperInvariant();
        var normSlug = string.IsNullOrWhiteSpace(gameSlug) ? "mubareze" : gameSlug.Trim().ToLowerInvariant();
        var cleanTitle = string.IsNullOrWhiteSpace(badgeTitle)
            ? (normSlug == "mubareze" ? "MÜBAREZE Şampiyonu" : "Ayın Serdarı")
            : badgeTitle.Trim();
        if (cleanTitle.Length > 80) cleanTitle = cleanTitle[..80];

        if (!TryResolvePeriodRangeUtc(normKey, normPeriod, out var startUtc, out var endUtc))
        {
            return (false, normPeriod == "Weekly"
                ? "Geçersiz haftalık dönem formatı (örn. 2026-W48)."
                : "Geçersiz aylık dönem formatı (örn. 2026-11).", null);
        }

        // Aynı dönem + oyun için daha önce aktif rozet verilmiş mi?
        var alreadyExists = await _context.SeasonBadges
            .AsNoTracking()
            .AnyAsync(b => b.SeasonKey == normKey && b.GameSlug == normSlug, ct);

        if (alreadyExists)
        {
            return (false, $"'{normKey}' ({normSlug}) dönemi için şampiyon rozeti zaten atanmış.", null);
        }

        // Mevcut skorları silmeden yalnızca ilgili tarih aralığındaki kayıtlı oyuncu skorlarından lideri belirle
        var scoresQuery = _context.GameScores
            .AsNoTracking()
            .Where(s => s.AchievedAtUtc >= startUtc && s.AchievedAtUtc < endUtc);

        if (normSlug != "global")
        {
            scoresQuery = scoresQuery.Where(s => s.GameSlug == normSlug);
        }

        var periodScores = await scoresQuery.ToListAsync(ct);
        if (periodScores.Count == 0)
        {
            return (false, $"'{normKey}' döneminde '{normSlug}' için skor kaydı bulunamadı.", null);
        }

        var leader = periodScores
            .GroupBy(s => new { s.UserId, s.PlayerDisplayName })
            .Select(g => new
            {
                g.Key.UserId,
                g.Key.PlayerDisplayName,
                TotalOrBestScore = normSlug == "global" ? g.Sum(x => x.Score) : g.Max(x => x.Score)
            })
            .OrderByDescending(x => x.TotalOrBestScore)
            .First();

        var badge = new SeasonBadge
        {
            SeasonKey = normKey,
            PeriodType = normPeriod,
            GameSlug = normSlug,
            BadgeTitle = cleanTitle,
            BadgeIcon = normSlug == "mubareze" ? "⚔" : "♛",
            UserId = leader.UserId,
            PlayerDisplayName = leader.PlayerDisplayName,
            WinningScore = leader.TotalOrBestScore,
            AwardedAtUtc = DateTime.UtcNow,
            AwardedBy = string.IsNullOrWhiteSpace(awardedBy) ? "Admin" : awardedBy
        };

        _context.SeasonBadges.Add(badge);
        await _context.SaveChangesAsync(ct);

        InvalidateCaches();

        await _auditLogService.LogAsync(
            category: "SeasonChampionAwarded",
            summary: $"Sezon kapatıldı ({normKey} / {normSlug}): '{badge.PlayerDisplayName}' oyuncusuna '{badge.BadgeTitle}' rozeti verildi (Skor: {badge.WinningScore}).",
            targetEntityType: "SeasonBadge",
            targetEntityId: badge.Id.ToString(),
            logLevel: "Information",
            username: awardedBy,
            component: "SeasonBadgeService",
            ct: ct);

        return (true, $"'{normKey}' sezonu kapatıldı! '{badge.PlayerDisplayName}' oyuncusuna '{badge.BadgeTitle}' rozeti verildi.", badge);
    }

    public async Task<(bool Success, string Message)> SoftDeleteBadgeAsync(int badgeId, string? deletedBy, CancellationToken ct = default)
    {
        var badge = await _context.SeasonBadges.FirstOrDefaultAsync(b => b.Id == badgeId, ct);
        if (badge == null)
            return (false, "Rozet bulunamadı.");

        badge.IsDeleted = true;
        badge.DeletedAtUtc = DateTime.UtcNow;
        badge.DeletedBy = string.IsNullOrWhiteSpace(deletedBy) ? "Admin" : deletedBy;
        await _context.SaveChangesAsync(ct);

        InvalidateCaches();

        await _auditLogService.LogAsync(
            category: "SeasonBadgeRevoked",
            summary: $"Sezon rozeti çöp kutusuna alındı: {badge.SeasonKey} / {badge.PlayerDisplayName} ({badge.BadgeTitle}).",
            targetEntityType: "SeasonBadge",
            targetEntityId: badge.Id.ToString(),
            logLevel: "Warning",
            username: deletedBy,
            component: "SeasonBadgeService",
            ct: ct);

        return (true, "Sezon rozeti kaldırıldı (Soft-Delete).");
    }

    private async Task<List<SeasonBadge>> GetAllCachedAsync(CancellationToken ct)
    {
        return await _cache.GetOrCreateAsync(BadgesCacheKey, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(15);
            return await _context.SeasonBadges
                .AsNoTracking()
                .OrderByDescending(b => b.AwardedAtUtc)
                .ToListAsync(ct);
        }) ?? new List<SeasonBadge>();
    }

    private void InvalidateCaches()
    {
        _cache.Remove(BadgesCacheKey);
        var cur = _cache.TryGetValue(ScoreCacheVersionKey, out int ver) ? ver : 1;
        _cache.Set(ScoreCacheVersionKey, cur + 1, new MemoryCacheEntryOptions { Priority = CacheItemPriority.NeverRemove });
    }

    private static bool TryResolvePeriodRangeUtc(string key, string periodType, out DateTime startUtc, out DateTime endUtc)
    {
        startUtc = default;
        endUtc = default;

        if (periodType == "Monthly")
        {
            if (!MonthlyKeyRegex().IsMatch(key)) return false;
            var year = int.Parse(key[..4], CultureInfo.InvariantCulture);
            var month = int.Parse(key[5..7], CultureInfo.InvariantCulture);
            startUtc = new DateTime(year, month, 1, 0, 0, 0, DateTimeKind.Utc);
            endUtc = startUtc.AddMonths(1);
            return true;
        }

        if (!WeeklyKeyRegex().IsMatch(key)) return false;
        var isoYear = int.Parse(key[..4], CultureInfo.InvariantCulture);
        var isoWeek = int.Parse(key[6..8], CultureInfo.InvariantCulture);
        startUtc = ISOWeek.ToDateTime(isoYear, isoWeek, DayOfWeek.Monday);
        startUtc = DateTime.SpecifyKind(startUtc, DateTimeKind.Utc);
        endUtc = startUtc.AddDays(7);
        return true;
    }
}
