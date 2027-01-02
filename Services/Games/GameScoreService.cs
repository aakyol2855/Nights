using System.Security.Claims;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Nights.Data;
using Nights.Models.Entities;
using static Nights.Infrastructure.Ui;

namespace Nights.Services.Games;

public interface IGameScoreService
{
    /// <summary>Skoru liderlik tablosundan kaldırır ya da geri alır.</summary>
    Task<bool> SetScoreRemovedAsync(int scoreId, bool removed, string performedBy, CancellationToken ct = default);

    Task<GameScoreSubmitResultDto> SubmitScoreAsync(
        string gameSlug,
        GameScoreSubmissionDto submission,
        ClaimsPrincipal user,
        ISession session,
        CancellationToken ct = default);

    Task<GameScoreSubmitResultDto> RecordServerVerifiedScoreAsync(
        string gameSlug,
        string difficulty,
        int verifiedScore,
        int durationSeconds,
        int mistakes,
        string? userId,
        string? displayName,
        ISession? session = null,
        CancellationToken ct = default);

    Task<IReadOnlyList<GameLeaderboardEntryDto>> GetGameLeaderboardAsync(
        string gameSlug,
        string? difficulty,
        ClaimsPrincipal user,
        ISession session,
        CancellationToken ct = default);

    Task<IReadOnlyList<GlobalTierEntryDto>> GetGlobalTopTierListAsync(
        ClaimsPrincipal user,
        ISession session,
        CancellationToken ct = default);
}

public sealed partial class GameScoreService : IGameScoreService
{
    private const string GuestSessionKey = "Divan.Oyunhane.GuestScores.v1";
    private const string CacheVersionKey = "Divan.Oyunhane.CacheVersion";

    // Orantılı Grand Prix / Tier Puan Dağıtım Oranları (1. -> 10. sıra: %100 .. %10)
    private static readonly double[] TierRankRatios = [1.00, 0.80, 0.65, 0.50, 0.40, 0.30, 0.25, 0.20, 0.15, 0.10];

    private readonly ApplicationDbContext _context;
    private readonly IGameRegistryService _registry;
    private readonly IGameSettingService _settingService;
    private readonly IMemoryCache _cache;
    private readonly GuestNickService _nicks;
    private readonly ILogger<GameScoreService> _logger;

    [GeneratedRegex(@"[^\p{L}\p{N}\s._-]")]
    private static partial Regex UnsafeDisplayNameCharsRegex();

    public GameScoreService(
        ApplicationDbContext context,
        IGameRegistryService registry,
        IGameSettingService settingService,
        IMemoryCache cache,
        GuestNickService nicks,
        ILogger<GameScoreService> logger)
    {
        _context = context;
        _registry = registry;
        _settingService = settingService;
        _cache = cache;
        _nicks = nicks;
        _logger = logger;
    }

    public async Task<GameScoreSubmitResultDto> SubmitScoreAsync(
        string gameSlug,
        GameScoreSubmissionDto submission,
        ClaimsPrincipal user,
        ISession session,
        CancellationToken ct = default)
    {
        var module = _registry.GetBySlug(gameSlug);
        if (module == null)
        {
            return new GameScoreSubmitResultDto
            {
                Success = false,
                Message = T("İstenen oyun modülü bulunamadı veya aktif değil.", "This game was not found or is not active.")
            };
        }

        var gameSetting = await _settingService.GetEffectiveSettingAsync(module.Slug, ct);
        if (gameSetting != null && !gameSetting.IsEnabled)
        {
            return new GameScoreSubmitResultDto
            {
                Success = false,
                Message = T("Bu oyun yönetici tarafından geçici olarak devre dışı bırakılmıştır.", "This game is temporarily switched off.")
            };
        }

        if (!module.ValidateSubmission(submission))
        {
            _logger.LogWarning("[GameScoreService] Geçersiz skor gönderimi reddedildi. Game={Slug}, Diff={Diff}, Time={Sec}",
                module.Slug, submission?.Difficulty, submission?.DurationSeconds);
            return new GameScoreSubmitResultDto
            {
                Success = false,
                Message = T("Skor doğrulaması başarısız oldu (geçersiz süre veya oyun verisi).", "The score could not be verified (invalid time or game data).")
            };
        }

        var normalizedDiff = module.Difficulties
            .First(d => string.Equals(d.Key, submission.Difficulty, StringComparison.OrdinalIgnoreCase));

        var verifiedScore = module.CalculateVerifiedScore(submission);
        var now = DateTime.UtcNow;

        var isAuthenticated = user.Identity?.IsAuthenticated == true;
        var userId = isAuthenticated ? user.FindFirstValue(ClaimTypes.NameIdentifier) : null;

        // 1. GİRİŞ YAPMIŞ KULLANICI: Veritabanında kalıcı sakla (En iyi skor kuralı)
        if (isAuthenticated && !string.IsNullOrWhiteSpace(userId))
        {
            var safeUserName = SanitizeRegisteredUserName(user.Identity?.Name);
            var existing = await _context.GameScores
                .FirstOrDefaultAsync(g =>
                    !g.IsDeleted &&
                    g.UserId == userId &&
                    g.GameSlug == module.Slug &&
                    g.Difficulty == normalizedDiff.Key, ct);

            bool isPersonalBest;
            if (existing == null)
            {
                isPersonalBest = true;
                var entity = new GameScore
                {
                    GameSlug = module.Slug,
                    Difficulty = normalizedDiff.Key,
                    UserId = userId,
                    PlayerDisplayName = safeUserName,
                    Score = verifiedScore,
                    DurationSeconds = submission.DurationSeconds,
                    Mistakes = submission.Mistakes,
                    AchievedAtUtc = now
                };
                _context.GameScores.Add(entity);
                await _context.SaveChangesAsync(ct);
                BumpCacheVersion();
            }
            else if (IsBetterPerformance(module.SortOrderType, verifiedScore, submission.DurationSeconds, existing.Score, existing.DurationSeconds))
            {
                isPersonalBest = true;
                existing.Score = verifiedScore;
                existing.DurationSeconds = submission.DurationSeconds;
                existing.Mistakes = submission.Mistakes;
                existing.PlayerDisplayName = safeUserName;
                existing.AchievedAtUtc = now;
                await _context.SaveChangesAsync(ct);
                BumpCacheVersion();
            }
            else
            {
                isPersonalBest = false;
            }

            var board = await GetGameLeaderboardAsync(module.Slug, normalizedDiff.Key, user, session, ct);
            var myEntry = board.FirstOrDefault(e => e.IsCurrentUser && !e.IsGuestSession);

            _logger.LogInformation("[GameScoreService] Kalıcı skor işlendi. User={User}, Game={Game}, Diff={Diff}, Score={Score}, Best={Best}",
                safeUserName, module.Slug, normalizedDiff.Key, verifiedScore, isPersonalBest);

            return new GameScoreSubmitResultDto
            {
                Success = true,
                FinalScore = verifiedScore,
                CurrentRank = myEntry?.Rank,
                EarnedTierPoints = myEntry?.TierPoints ?? 0,
                IsPersonalBest = isPersonalBest,
                IsSavedPermanently = true,
                IsGuestSession = false,
                DisplayName = safeUserName,
                Message = isPersonalBest
                    ? T("Tebrikler! Yeni kişisel rekorunuz kalıcı olarak kaydedildi.", "Congratulations! Your new personal best is saved.")
                    : T("Oyun tamamlandı! Mevcut en iyi rekorunuz korundu.", "Game complete! Your best record still stands.")
            };
        }

        // 2. ANONİM / MİSAFİR ZİYARETÇİ: Yalnızca HttpContext.Session içinde tut (DB'ye yazılmaz)
        if (await _nicks.ValidateAsync(submission.DisplayName, ct) is { } nickError)
        {
            return new GameScoreSubmitResultDto { Success = false, IsGuestSession = true, Message = nickError };
        }

        var guestName = SanitizeGuestDisplayName(submission.DisplayName);
        var guestScores = ReadGuestScores(session);

        var existingGuest = guestScores.FirstOrDefault(x =>
            string.Equals(x.GameSlug, module.Slug, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(x.Difficulty, normalizedDiff.Key, StringComparison.OrdinalIgnoreCase));

        bool guestPersonalBest;
        if (existingGuest == null)
        {
            guestPersonalBest = true;
            if (guestScores.Count >= 30)
            {
                guestScores.RemoveAt(0);
            }

            guestScores.Add(new GuestSessionScoreItem
            {
                GameSlug = module.Slug,
                Difficulty = normalizedDiff.Key,
                DisplayName = guestName,
                Score = verifiedScore,
                DurationSeconds = submission.DurationSeconds,
                Mistakes = submission.Mistakes,
                AchievedAtUtc = now
            });
        }
        else
        {
            existingGuest.DisplayName = guestName;
            if (IsBetterPerformance(module.SortOrderType, verifiedScore, submission.DurationSeconds, existingGuest.Score, existingGuest.DurationSeconds))
            {
                guestPersonalBest = true;
                existingGuest.Score = verifiedScore;
                existingGuest.DurationSeconds = submission.DurationSeconds;
                existingGuest.Mistakes = submission.Mistakes;
                existingGuest.AchievedAtUtc = now;
            }
            else
            {
                guestPersonalBest = false;
            }
        }

        // Aynı oturumdaki diğer kayıtlarda da takma adı senkronize et (tek misafir kimliği)
        foreach (var item in guestScores)
        {
            item.DisplayName = guestName;
        }

        WriteGuestScores(session, guestScores);

        var guestBoard = await GetGameLeaderboardAsync(module.Slug, normalizedDiff.Key, user, session, ct);
        var myGuestEntry = guestBoard.FirstOrDefault(e => e.IsGuestSession);

        return new GameScoreSubmitResultDto
        {
            Success = true,
            FinalScore = verifiedScore,
            CurrentRank = myGuestEntry?.Rank,
            EarnedTierPoints = myGuestEntry?.TierPoints ?? 0,
            IsPersonalBest = guestPersonalBest,
            IsSavedPermanently = false,
            IsGuestSession = true,
            DisplayName = guestName,
            Message = T("Skorunuz bu misafir oturumu için sıralamaya işlendi.", "Your score is on the board for this guest session.")
        };
    }

    public async Task<GameScoreSubmitResultDto> RecordServerVerifiedScoreAsync(
        string gameSlug,
        string difficulty,
        int verifiedScore,
        int durationSeconds,
        int mistakes,
        string? userId,
        string? displayName,
        ISession? session = null,
        CancellationToken ct = default)
    {
        var module = _registry.GetBySlug(gameSlug);
        if (module == null || verifiedScore <= 0)
        {
            return new GameScoreSubmitResultDto
            {
                Success = false,
                Message = T("Oyun modülü bulunamadı veya geçersiz puan.", "Game not found or invalid score.")
            };
        }

        var gameSetting = await _settingService.GetEffectiveSettingAsync(module.Slug, ct);
        if (gameSetting != null && !gameSetting.IsEnabled)
        {
            return new GameScoreSubmitResultDto
            {
                Success = false,
                Message = T("Bu oyun yönetici tarafından geçici olarak devre dışı bırakılmıştır.", "This game is temporarily switched off.")
            };
        }

        var normalizedDiff = module.Difficulties.FirstOrDefault(d =>
            string.Equals(d.Key, difficulty, StringComparison.OrdinalIgnoreCase))
            ?? module.Difficulties.First();

        var safeDuration = Math.Clamp(durationSeconds, 5, 14400);
        var safeMistakes = Math.Clamp(mistakes, 0, 99);
        var now = DateTime.UtcNow;

        if (!string.IsNullOrWhiteSpace(userId))
        {
            var safeUserName = SanitizeRegisteredUserName(displayName);
            var existing = await _context.GameScores
                .FirstOrDefaultAsync(g =>
                    !g.IsDeleted &&
                    g.UserId == userId &&
                    g.GameSlug == module.Slug &&
                    g.Difficulty == normalizedDiff.Key, ct);

            bool isPersonalBest;
            if (existing == null)
            {
                isPersonalBest = true;
                _context.GameScores.Add(new GameScore
                {
                    GameSlug = module.Slug,
                    Difficulty = normalizedDiff.Key,
                    UserId = userId,
                    PlayerDisplayName = safeUserName,
                    Score = verifiedScore,
                    DurationSeconds = safeDuration,
                    Mistakes = safeMistakes,
                    AchievedAtUtc = now
                });
                await _context.SaveChangesAsync(ct);
                BumpCacheVersion();
            }
            else if (IsBetterPerformance(module.SortOrderType, verifiedScore, safeDuration, existing.Score, existing.DurationSeconds))
            {
                isPersonalBest = true;
                existing.Score = verifiedScore;
                existing.DurationSeconds = safeDuration;
                existing.Mistakes = safeMistakes;
                existing.PlayerDisplayName = safeUserName;
                existing.AchievedAtUtc = now;
                await _context.SaveChangesAsync(ct);
                BumpCacheVersion();
            }
            else
            {
                isPersonalBest = false;
            }

            var permCandidates = await GetCachedPermanentGameCandidatesAsync(module, normalizedDiff.Key, ct);
            var top10 = BuildFinalGameTop10(module, gameSetting, permCandidates, Array.Empty<GuestSessionScoreItem>(), userId);
            var myEntry = top10.FirstOrDefault(e => e.IsCurrentUser && !e.IsGuestSession);

            return new GameScoreSubmitResultDto
            {
                Success = true,
                FinalScore = verifiedScore,
                CurrentRank = myEntry?.Rank,
                EarnedTierPoints = myEntry?.TierPoints ?? 0,
                IsPersonalBest = isPersonalBest,
                IsSavedPermanently = true,
                IsGuestSession = false,
                DisplayName = safeUserName,
                Message = isPersonalBest
                    ? T("Tebrikler! Yeni kişisel Arena rekorunuz kalıcı olarak kaydedildi.", "Congratulations! Your new Arena best is saved.")
                    : T("Arena maçı tamamlandı! Mevcut en iyi rekorunuz korundu.", "Arena match complete! Your best record still stands.")
            };
        }

        if (session == null)
        {
            return new GameScoreSubmitResultDto
            {
                Success = false,
                IsGuestSession = true,
                Message = T("Misafir oturumu bulunamadı.", "Guest session not found.")
            };
        }

        var guestName = SanitizeGuestDisplayName(displayName);
        var guestScores = ReadGuestScores(session);
        var existingGuest = guestScores.FirstOrDefault(x =>
            string.Equals(x.GameSlug, module.Slug, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(x.Difficulty, normalizedDiff.Key, StringComparison.OrdinalIgnoreCase));

        bool guestPersonalBest;
        if (existingGuest == null)
        {
            guestPersonalBest = true;
            if (guestScores.Count >= 30)
            {
                guestScores.RemoveAt(0);
            }

            guestScores.Add(new GuestSessionScoreItem
            {
                GameSlug = module.Slug,
                Difficulty = normalizedDiff.Key,
                DisplayName = guestName,
                Score = verifiedScore,
                DurationSeconds = safeDuration,
                Mistakes = safeMistakes,
                AchievedAtUtc = now
            });
        }
        else
        {
            existingGuest.DisplayName = guestName;
            if (IsBetterPerformance(module.SortOrderType, verifiedScore, safeDuration, existingGuest.Score, existingGuest.DurationSeconds))
            {
                guestPersonalBest = true;
                existingGuest.Score = verifiedScore;
                existingGuest.DurationSeconds = safeDuration;
                existingGuest.Mistakes = safeMistakes;
                existingGuest.AchievedAtUtc = now;
            }
            else
            {
                guestPersonalBest = false;
            }
        }

        foreach (var item in guestScores)
        {
            item.DisplayName = guestName;
        }

        WriteGuestScores(session, guestScores);

        var permForGuest = await GetCachedPermanentGameCandidatesAsync(module, normalizedDiff.Key, ct);
        var guestFiltered = guestScores
            .Where(g => string.Equals(g.GameSlug, module.Slug, StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(g.Difficulty, normalizedDiff.Key, StringComparison.OrdinalIgnoreCase))
            .ToList();
        var guestTop10 = BuildFinalGameTop10(module, gameSetting, permForGuest, guestFiltered, null);
        var myGuest = guestTop10.FirstOrDefault(e => e.IsGuestSession);

        return new GameScoreSubmitResultDto
        {
            Success = true,
            FinalScore = verifiedScore,
            CurrentRank = myGuest?.Rank,
            EarnedTierPoints = myGuest?.TierPoints ?? 0,
            IsPersonalBest = guestPersonalBest,
            IsSavedPermanently = false,
            IsGuestSession = true,
            DisplayName = guestName,
            Message = T("Arena skorunuz bu misafir oturumu için sıralamaya işlendi.", "Your Arena score is on the board for this guest session.")
        };
    }

    public async Task<IReadOnlyList<GameLeaderboardEntryDto>> GetGameLeaderboardAsync(
        string gameSlug,
        string? difficulty,
        ClaimsPrincipal user,
        ISession session,
        CancellationToken ct = default)
    {
        var module = _registry.GetBySlug(gameSlug);
        if (module == null)
            return Array.Empty<GameLeaderboardEntryDto>();

        var diffKey = string.IsNullOrWhiteSpace(difficulty) || difficulty.Equals("all", StringComparison.OrdinalIgnoreCase)
            ? "all"
            : difficulty.Trim().ToLowerInvariant();

        if (diffKey != "all" && !module.Difficulties.Any(d => string.Equals(d.Key, diffKey, StringComparison.OrdinalIgnoreCase)))
        {
            diffKey = "all";
        }

        var permanentCandidates = await GetCachedPermanentGameCandidatesAsync(module, diffKey, ct);
        var currentUserId = user.Identity?.IsAuthenticated == true
            ? user.FindFirstValue(ClaimTypes.NameIdentifier)
            : null;

        var guestScores = ReadGuestScores(session)
            .Where(g => string.Equals(g.GameSlug, module.Slug, StringComparison.OrdinalIgnoreCase) &&
                        (diffKey == "all" || string.Equals(g.Difficulty, diffKey, StringComparison.OrdinalIgnoreCase)))
            .ToList();

        var effectiveSetting = await _settingService.GetEffectiveSettingAsync(module.Slug, ct);
        return BuildFinalGameTop10(module, effectiveSetting, permanentCandidates, guestScores, currentUserId);
    }

    public async Task<IReadOnlyList<GlobalTierEntryDto>> GetGlobalTopTierListAsync(
        ClaimsPrincipal user,
        ISession session,
        CancellationToken ct = default)
    {
        var currentUserId = user.Identity?.IsAuthenticated == true
            ? user.FindFirstValue(ClaimTypes.NameIdentifier)
            : null;

        var guestScores = ReadGuestScores(session);

        // Misafir skoru yoksa doğrudan IMemoryCache üzerindeki genel sıralamayı kullan (Sıfır ekstra hesaplama)
        if (guestScores.Count == 0)
        {
            var ver = GetCacheVersion();
            var cacheKey = $"Divan.Oyunhane.GlobalTier.v{ver}";

            var cached = await _cache.GetOrCreateAsync(cacheKey, async entry =>
            {
                entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(30);
                return await ComputeGlobalTierListCoreAsync(Array.Empty<GuestSessionScoreItem>(), ct);
            }) ?? Array.Empty<GlobalTierEntryDto>();

            // IsCurrentUser bayrağını mevcut kullanıcıya göre işaretle
            var currentKey = !string.IsNullOrWhiteSpace(currentUserId) ? $"user:{currentUserId}" : string.Empty;
            return cached.Select(c => new GlobalTierEntryDto
            {
                Rank = c.Rank,
                PlayerKey = c.PlayerKey,
                PlayerDisplayName = c.PlayerDisplayName,
                TotalTierPoints = c.TotalTierPoints,
                GamesRankedCount = c.GamesRankedCount,
                BestRank = c.BestRank,
                TierTitle = Pick(c.TierTitle),
                IsGuestSession = c.IsGuestSession,
                IsCurrentUser = !string.IsNullOrEmpty(currentKey) && c.PlayerKey == currentKey
            }).ToList();
        }

        // Misafir oturumunda skor varsa, önbellekteki kalıcı oyun adaylarıyla oturum skorlarını bellekte birleştir
        var withGuest = await ComputeGlobalTierListCoreAsync(guestScores, ct);
        return withGuest.Select(c => new GlobalTierEntryDto
        {
            Rank = c.Rank,
            PlayerKey = c.PlayerKey,
            PlayerDisplayName = c.PlayerDisplayName,
            TotalTierPoints = c.TotalTierPoints,
            GamesRankedCount = c.GamesRankedCount,
            BestRank = c.BestRank,
            TierTitle = Pick(c.TierTitle),
            IsGuestSession = c.IsGuestSession,
            IsCurrentUser = c.IsGuestSession || (!string.IsNullOrWhiteSpace(currentUserId) && c.PlayerKey == $"user:{currentUserId}")
        }).ToList();
    }

    private async Task<IReadOnlyList<GlobalTierEntryDto>> ComputeGlobalTierListCoreAsync(
        IReadOnlyList<GuestSessionScoreItem> guestScores,
        CancellationToken ct)
    {
        var activeModules = _registry.GetActiveGames();
        var allSettings = await _settingService.GetAllEffectiveSettingsAsync(ct);
        var aggregates = new Dictionary<string, (string DisplayName, int TotalPoints, int GamesCount, int BestRank, bool IsGuest)>(StringComparer.Ordinal);

        foreach (var module in activeModules)
        {
            var effectiveSetting = allSettings.GetValueOrDefault(module.Slug);
            if (effectiveSetting != null && !effectiveSetting.IsEnabled)
            {
                continue;
            }

            var permCandidates = await GetCachedPermanentGameCandidatesAsync(module, "all", ct);
            var moduleGuestScores = guestScores
                .Where(g => string.Equals(g.GameSlug, module.Slug, StringComparison.OrdinalIgnoreCase))
                .ToList();

            var top10 = BuildFinalGameTop10(module, effectiveSetting, permCandidates, moduleGuestScores, null);

            foreach (var entry in top10)
            {
                if (!aggregates.TryGetValue(entry.PlayerKey, out var agg))
                {
                    aggregates[entry.PlayerKey] = (entry.PlayerDisplayName, entry.TierPoints, 1, entry.Rank, entry.IsGuestSession);
                }
                else
                {
                    aggregates[entry.PlayerKey] = (
                        entry.PlayerDisplayName,
                        agg.TotalPoints + entry.TierPoints,
                        agg.GamesCount + 1,
                        Math.Min(agg.BestRank, entry.Rank),
                        agg.IsGuest
                    );
                }
            }
        }

        var ordered = aggregates
            .OrderByDescending(kv => kv.Value.TotalPoints)
            .ThenBy(kv => kv.Value.BestRank)
            .ThenByDescending(kv => kv.Value.GamesCount)
            .Take(10)
            .ToList();

        var result = new List<GlobalTierEntryDto>(ordered.Count);
        for (var i = 0; i < ordered.Count; i++)
        {
            var rank = i + 1;
            var val = ordered[i].Value;
            result.Add(new GlobalTierEntryDto
            {
                Rank = rank,
                PlayerKey = ordered[i].Key,
                PlayerDisplayName = val.DisplayName,
                TotalTierPoints = val.TotalPoints,
                GamesRankedCount = val.GamesCount,
                BestRank = val.BestRank,
                TierTitle = GetOttomanTierTitle(rank),
                IsGuestSession = val.IsGuest
            });
        }

        return result;
    }

    private sealed record PermanentScoreProjection(
        string UserId,
        string PlayerDisplayName,
        string Difficulty,
        int Score,
        int DurationSeconds,
        int Mistakes,
        DateTime AchievedAtUtc);

    private async Task<IReadOnlyList<PermanentScoreProjection>> GetCachedPermanentGameCandidatesAsync(
        IGameModule module,
        string diffKey,
        CancellationToken ct)
    {
        var ver = GetCacheVersion();
        var cacheKey = $"Divan.Oyunhane.PermBoard.{module.Slug}.{diffKey}.v{ver}";

        return await _cache.GetOrCreateAsync(cacheKey, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(30);

            IQueryable<GameScore> query = _context.GameScores
                .AsNoTracking()
                .Where(g => !g.IsDeleted && g.GameSlug == module.Slug);

            if (diffKey != "all")
            {
                query = query.Where(g => g.Difficulty == diffKey);
            }

            query = module.SortOrderType == ScoreSortOrder.DescendingByScore
                ? query.OrderByDescending(g => g.Score).ThenBy(g => g.DurationSeconds).ThenBy(g => g.AchievedAtUtc)
                : query.OrderBy(g => g.DurationSeconds).ThenByDescending(g => g.Score).ThenBy(g => g.AchievedAtUtc);

            // DTO Projeksiyonu & SQL Limit (Kullanıcı başına en iyi kaydı seçebilmek için ilk 60 aday)
            var rawRows = await query
                .Take(60)
                .Select(g => new PermanentScoreProjection(
                    g.UserId,
                    g.PlayerDisplayName,
                    g.Difficulty,
                    g.Score,
                    g.DurationSeconds,
                    g.Mistakes,
                    g.AchievedAtUtc))
                .ToListAsync(ct);

            // "all" modunda aynı kullanıcının birden fazla zorlukta skoru varsa yalnızca en iyi tek derecesini al
            return rawRows
                .GroupBy(r => r.UserId, StringComparer.Ordinal)
                .Select(grp => grp.First())
                .Take(20)
                .ToList();
        }) ?? new List<PermanentScoreProjection>();
    }

    private static IReadOnlyList<GameLeaderboardEntryDto> BuildFinalGameTop10(
        IGameModule module,
        EffectiveGameSettingDto? effectiveSetting,
        IReadOnlyList<PermanentScoreProjection> permanentCandidates,
        IReadOnlyList<GuestSessionScoreItem> guestCandidates,
        string? currentUserId)
    {
        var diffLookup = module.Difficulties.ToDictionary(d => d.Key, d => d, StringComparer.OrdinalIgnoreCase);

        var combined = new List<GameLeaderboardEntryDto>(permanentCandidates.Count + 1);

        foreach (var p in permanentCandidates)
        {
            var diffOpt = diffLookup.GetValueOrDefault(p.Difficulty);
            combined.Add(new GameLeaderboardEntryDto
            {
                PlayerKey = $"user:{p.UserId}",
                PlayerDisplayName = SanitizeRegisteredUserName(p.PlayerDisplayName),
                Difficulty = p.Difficulty,
                DifficultyLabel = diffOpt?.Label ?? p.Difficulty,
                Score = p.Score,
                DurationSeconds = p.DurationSeconds,
                Mistakes = p.Mistakes,
                IsGuestSession = false,
                IsCurrentUser = !string.IsNullOrWhiteSpace(currentUserId) && p.UserId == currentUserId,
                AchievedAtUtc = p.AchievedAtUtc
            });
        }

        if (guestCandidates.Count > 0)
        {
            var bestGuest = module.SortOrderType == ScoreSortOrder.DescendingByScore
                ? guestCandidates.OrderByDescending(g => g.Score).ThenBy(g => g.DurationSeconds).First()
                : guestCandidates.OrderBy(g => g.DurationSeconds).ThenByDescending(g => g.Score).First();

            var diffOpt = diffLookup.GetValueOrDefault(bestGuest.Difficulty);
            combined.Add(new GameLeaderboardEntryDto
            {
                PlayerKey = "guest:current-session",
                PlayerDisplayName = SanitizeGuestDisplayName(bestGuest.DisplayName),
                Difficulty = bestGuest.Difficulty,
                DifficultyLabel = diffOpt?.Label ?? bestGuest.Difficulty,
                Score = bestGuest.Score,
                DurationSeconds = bestGuest.DurationSeconds,
                Mistakes = bestGuest.Mistakes,
                IsGuestSession = true,
                IsCurrentUser = true,
                AchievedAtUtc = bestGuest.AchievedAtUtc
            });
        }

        var sorted = (module.SortOrderType == ScoreSortOrder.DescendingByScore
                ? combined.OrderByDescending(x => x.Score).ThenBy(x => x.DurationSeconds).ThenBy(x => x.AchievedAtUtc)
                : combined.OrderBy(x => x.DurationSeconds).ThenByDescending(x => x.Score).ThenBy(x => x.AchievedAtUtc))
            .Take(10)
            .ToList();

        var baseTop1Points = effectiveSetting?.BaseTop1Points ?? module.DefaultTop1Points;

        for (var i = 0; i < sorted.Count; i++)
        {
            var item = sorted[i];
            item.Rank = i + 1;

            var rankRatio = TierRankRatios[i];
            var diffOpt = diffLookup.GetValueOrDefault(item.Difficulty);
            var multiplier = diffOpt != null
                ? (effectiveSetting?.GetMultiplier(diffOpt) ?? diffOpt.Multiplier)
                : 1.0;

            item.TierPoints = (int)Math.Round(baseTop1Points * rankRatio * multiplier);
        }

        return sorted;
    }

    private static bool IsBetterPerformance(
        ScoreSortOrder sortOrder,
        int candidateScore,
        int candidateDuration,
        int existingScore,
        int existingDuration)
    {
        if (sortOrder == ScoreSortOrder.DescendingByScore)
        {
            if (candidateScore != existingScore)
                return candidateScore > existingScore;
            return candidateDuration < existingDuration;
        }

        if (candidateDuration != existingDuration)
            return candidateDuration < existingDuration;
        return candidateScore > existingScore;
    }

    private static string GetOttomanTierTitle(int rank) => rank switch
    {
        1 => Both("Başmimar", "Chief Architect"),
        2 or 3 => Both("Üstad", "Master"),
        <= 6 => Both("Kalfa", "Journeyman"),
        _ => Both("Ehliyetli", "Licensed")
    };

    /// <summary>
    /// E-posta adreslerinin liderlik tablosunda görünmesini kesin olarak engeller.
    /// </summary>
    public static string SanitizeRegisteredUserName(string? rawName)
    {
        if (string.IsNullOrWhiteSpace(rawName))
            return "Divan Oyuncusu";

        var trimmed = rawName.Trim();
        var atIdx = trimmed.IndexOf('@');
        if (atIdx > 0)
        {
            trimmed = trimmed[..atIdx];
        }

        var clean = UnsafeDisplayNameCharsRegex().Replace(trimmed, string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(clean))
            return "Divan Oyuncusu";

        return clean.Length > 28 ? clean[..28] : clean;
    }

    public static string SanitizeGuestDisplayName(string? rawName)
    {
        if (string.IsNullOrWhiteSpace(rawName))
            return "Misafir Oyuncu";

        var trimmed = rawName.Trim();
        var atIdx = trimmed.IndexOf('@');
        if (atIdx > 0)
        {
            trimmed = trimmed[..atIdx];
        }

        var clean = UnsafeDisplayNameCharsRegex().Replace(trimmed, string.Empty).Trim();
        if (clean.Length < 2)
            return "Misafir Oyuncu";

        return clean.Length > 24 ? clean[..24] : clean;
    }

    private static List<GuestSessionScoreItem> ReadGuestScores(ISession session)
    {
        try
        {
            var json = session.GetString(GuestSessionKey);
            if (string.IsNullOrWhiteSpace(json))
                return new List<GuestSessionScoreItem>();

            return JsonSerializer.Deserialize<List<GuestSessionScoreItem>>(json) ?? new List<GuestSessionScoreItem>();
        }
        catch
        {
            return new List<GuestSessionScoreItem>();
        }
    }

    private static void WriteGuestScores(ISession session, List<GuestSessionScoreItem> items)
    {
        var json = JsonSerializer.Serialize(items);
        session.SetString(GuestSessionKey, json);
    }

    public async Task<bool> SetScoreRemovedAsync(int scoreId, bool removed, string performedBy, CancellationToken ct = default)
    {
        var score = await _context.GameScores.IgnoreQueryFilters().FirstOrDefaultAsync(s => s.Id == scoreId, ct);
        if (score == null) return false;

        score.IsDeleted = removed;
        score.DeletedAtUtc = removed ? DateTime.UtcNow : null;
        score.DeletedBy = removed ? performedBy : null;
        await _context.SaveChangesAsync(ct);
        BumpCacheVersion();
        return true;
    }

    private int GetCacheVersion()
    {
        return _cache.GetOrCreate(CacheVersionKey, entry =>
        {
            entry.Priority = CacheItemPriority.NeverRemove;
            return 1;
        });
    }

    private void BumpCacheVersion()
    {
        var next = GetCacheVersion() + 1;
        _cache.Set(CacheVersionKey, next, new MemoryCacheEntryOptions
        {
            Priority = CacheItemPriority.NeverRemove
        });
    }
}
