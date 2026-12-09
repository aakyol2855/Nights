using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Nights.Data;
using Nights.Models.Entities;
using Nights.Services.Interfaces;

namespace Nights.Services.Implementations;

public sealed class ProfileService : IProfileService
{
    private readonly ApplicationDbContext _context;
    private readonly IDailySudokuService _dailySudokuService;
    private readonly IMemoryCache _cache;

    private static readonly AvatarCatalogItemDto[] Catalog =
    [
        new() { Key = "seyyah", Label = "Seyyah", Icon = "🧭", BgGradient = "linear-gradient(135deg,#1e3a5f,#0f172a)" },
        new() { Key = "muneccim", Label = "Müneccim", Icon = "🌙", BgGradient = "linear-gradient(135deg,#312e81,#0f172a)" },
        new() { Key = "hattat", Label = "Hattat", Icon = "✒", BgGradient = "linear-gradient(135deg,#78350f,#1c1917)" },
        new() { Key = "akinci", Label = "Akıncı", Icon = "⚔", BgGradient = "linear-gradient(135deg,#7f1d1d,#111827)" },
        new() { Key = "mimar", Label = "Mimar", Icon = "🏛", BgGradient = "linear-gradient(135deg,#065f46,#0f172a)" },
        new() { Key = "levent", Label = "Levent", Icon = "⚓", BgGradient = "linear-gradient(135deg,#0e7490,#0f172a)" },
        new() { Key = "simyaci", Label = "Simyacı", Icon = "⚗", BgGradient = "linear-gradient(135deg,#581c87,#0f172a)" },
        new() { Key = "muhafiz", Label = "Muhafız", Icon = "🛡", BgGradient = "linear-gradient(135deg,#854d0e,#1e293b)" }
    ];

    public ProfileService(
        ApplicationDbContext context,
        IDailySudokuService dailySudokuService,
        IMemoryCache cache)
    {
        _context = context;
        _dailySudokuService = dailySudokuService;
        _cache = cache;
    }

    /// <summary>
    /// Eski "avatar-xxx" anahtarlarını yeni /images/avatars/xxx.webp dosya adlarına çevirir.
    /// </summary>
    public static string NormalizeAvatarKey(string? avatarKey)
    {
        var key = (avatarKey ?? string.Empty).Trim();
        if (key.StartsWith("avatar-", StringComparison.OrdinalIgnoreCase)) key = key["avatar-".Length..];
        return key.Equals("korsan", StringComparison.OrdinalIgnoreCase) ? "levent" : key;
    }

    public static AvatarCatalogItemDto ResolveAvatarInfo(string? avatarKey)
    {
        if (string.IsNullOrWhiteSpace(avatarKey)) return Catalog[0];
        avatarKey = NormalizeAvatarKey(avatarKey);
        return Catalog.FirstOrDefault(a => string.Equals(a.Key, avatarKey, StringComparison.OrdinalIgnoreCase)) ?? Catalog[0];
    }

    public IReadOnlyList<AvatarCatalogItemDto> GetAvatarCatalog() => Catalog;

    public AvatarCatalogItemDto GetAvatarInfo(string? avatarKey)
        => Catalog.FirstOrDefault(a => a.Key.Equals(NormalizeAvatarKey(avatarKey), StringComparison.OrdinalIgnoreCase)) ?? Catalog[0];

    public async Task<string> GetUserAvatarKeyAsync(string userId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(userId)) return Catalog[0].Key;
        var cacheKey = $"divan_avatar_{userId}";
        if (_cache.TryGetValue<string>(cacheKey, out var cached) && !string.IsNullOrWhiteSpace(cached))
            return cached;

        var key = await _context.UserProfiles
            .AsNoTracking()
            .Where(p => p.UserId == userId)
            .Select(p => p.AvatarKey)
            .FirstOrDefaultAsync(ct) ?? Catalog[0].Key;

        _cache.Set(cacheKey, key, TimeSpan.FromMinutes(10));
        return key;
    }

    public async Task<(bool Success, string Message)> UpdateProfileAsync(string userId, string avatarKey, string? bio, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(userId))
            return (false, "Oturum bulunamadı.");

        var validAvatar = GetAvatarInfo(avatarKey).Key;
        var cleanBio = string.IsNullOrWhiteSpace(bio) ? null : bio.Trim();
        if (cleanBio != null && cleanBio.Length > 300) cleanBio = cleanBio[..300];

        var profile = await _context.UserProfiles.FirstOrDefaultAsync(p => p.UserId == userId, ct);
        if (profile == null)
        {
            profile = new UserProfile
            {
                UserId = userId,
                AvatarKey = validAvatar,
                Bio = cleanBio,
                UpdatedAtUtc = DateTime.UtcNow
            };
            _context.UserProfiles.Add(profile);
        }
        else
        {
            profile.AvatarKey = validAvatar;
            profile.Bio = cleanBio;
            profile.UpdatedAtUtc = DateTime.UtcNow;
        }

        await _context.SaveChangesAsync(ct);
        _cache.Set($"divan_avatar_{userId}", validAvatar, TimeSpan.FromMinutes(10));
        return (true, "Profil ve avatar tercihiniz güncellendi.");
    }

    public async Task RecordRoomStatAsync(string userId, string gameSlug, bool isWin, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(userId)) return;

        _context.GameRoomStats.Add(new GameRoomStat
        {
            UserId = userId,
            GameSlug = gameSlug,
            IsWin = isWin,
            PlayedAtUtc = DateTime.UtcNow
        });
        await _context.SaveChangesAsync(ct);
        await EvaluateAndUnlockAchievementsAsync(userId, ct);
    }

    public async Task<ProfileDashboardViewModel> GetDashboardAsync(
        string userId, string userName, string email, int? year = null, int? month = null, CancellationToken ct = default)
    {
        await EvaluateAndUnlockAchievementsAsync(userId, ct);

        var profile = await _context.UserProfiles.AsNoTracking().FirstOrDefaultAsync(p => p.UserId == userId, ct);
        var scores = await _context.GameScores.AsNoTracking().Where(s => s.UserId == userId).ToListAsync(ct);
        var roomStats = await _context.GameRoomStats.AsNoTracking().Where(r => r.UserId == userId).ToListAsync(ct);
        var achievements = await _context.UserAchievements.AsNoTracking()
            .Where(a => a.UserId == userId).OrderByDescending(a => a.UnlockedAtUtc).ToListAsync(ct);

        var sudokuScores = scores.Where(s => s.GameSlug == "sudoku").ToList();
        var mubarezeScores = scores.Where(s => s.GameSlug == "mubareze").ToList();
        var kuleScores = scores.Where(s => s.GameSlug == "kule-mimar").ToList();
        var bestPuzzleMs = await _context.DailyPuzzleAttempts.AsNoTracking()
            .Where(a => a.UserId == userId)
            .OrderBy(a => a.ElapsedMilliseconds)
            .Select(a => (int?)a.ElapsedMilliseconds)
            .FirstOrDefaultAsync(ct);

        var todayTrt = _dailySudokuService.GetTodayTurkeyDate();
        var calYear = Math.Clamp(year ?? todayTrt.Year, 2024, 2100);
        var calMonth = Math.Clamp(month ?? todayTrt.Month, 1, 12);
        var calendar = await _dailySudokuService.GetMonthlyCalendarAsync(userId, calYear, calMonth, ct);
        var streak = await _dailySudokuService.GetCurrentStreakAsync(userId, ct);

        var duelStats = roomStats.Where(r => r.GameSlug == "sudoku-duel").ToList();
        var vampStats = roomStats.Where(r => r.GameSlug == "vampir-koylu").ToList();
        var tabuStats = roomStats.Where(r => r.GameSlug == "tabu").ToList();

        return new ProfileDashboardViewModel
        {
            UserId = userId,
            UserName = userName,
            Email = email,
            AvatarKey = profile != null ? ResolveAvatarInfo(profile.AvatarKey).Key : Catalog[0].Key,
            Bio = profile?.Bio,
            AvatarCatalog = Catalog,

            SudokuEasyCount = sudokuScores.Count(s => s.Difficulty == "easy"),
            SudokuMediumCount = sudokuScores.Count(s => s.Difficulty == "medium"),
            SudokuHardCount = sudokuScores.Count(s => s.Difficulty == "hard"),
            SudokuImpossibleCount = sudokuScores.Count(s => s.Difficulty == "impossible"),
            SudokuTotalMistakes = sudokuScores.Sum(s => s.Mistakes),
            SudokuFlawlessCount = sudokuScores.Count(s => s.Mistakes == 0),
            SudokuDuelWins = duelStats.Count(r => r.IsWin),
            SudokuDuelLosses = duelStats.Count(r => !r.IsWin),
            DailySudokuStreak = streak,

            MubarezeWins = mubarezeScores.Count,
            DailyPuzzleBestMs = bestPuzzleMs,

            VampirePlayed = vampStats.Count,
            VampireWins = vampStats.Count(r => r.IsWin),
            TabooPlayed = tabuStats.Count,
            TabooWins = tabuStats.Count(r => r.IsWin),

            KuleMimarBestScore = kuleScores.Any() ? kuleScores.Max(s => s.Score) : 0,
            KuleMimarPlayed = kuleScores.Count,
            TotalGameScore = scores.Sum(s => s.Score),

            Achievements = achievements,
            MonthlyCalendar = calendar,
            CalendarYear = calYear,
            CalendarMonth = calMonth
        };
    }

    public async Task EvaluateAndUnlockAchievementsAsync(string userId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(userId)) return;

        var existingKeys = (await _context.UserAchievements
            .AsNoTracking()
            .Where(a => a.UserId == userId)
            .Select(a => a.BadgeKey)
            .ToListAsync(ct)).ToHashSet(StringComparer.OrdinalIgnoreCase);

        var toAdd = new List<UserAchievement>();
        void TryUnlock(string key, string title, string desc, string icon, bool condition)
        {
            if (condition && !existingKeys.Contains(key))
            {
                existingKeys.Add(key);
                toAdd.Add(new UserAchievement
                {
                    UserId = userId,
                    BadgeKey = key,
                    Title = title,
                    Description = desc,
                    Icon = icon,
                    UnlockedAtUtc = DateTime.UtcNow
                });
            }
        }

        var hasFlawlessSudoku = await _context.GameScores.AsNoTracking()
            .AnyAsync(s => s.UserId == userId && s.GameSlug == "sudoku" && s.Mistakes == 0, ct);
        TryUnlock("flawless_mind", "Kusursuz Zihin", "Bir Sudoku oyununu 0 hata ile tamamladın.", "🧠", hasFlawlessSudoku);

        var duelWins = await _context.GameRoomStats.AsNoTracking()
            .CountAsync(r => r.UserId == userId && r.GameSlug == "sudoku-duel" && r.IsWin, ct);
        TryUnlock("duel_master", "Düello Ustası", "1v1 Sudoku yarışında galibiyet kazandın.", "⚡", duelWins >= 1);

        var vampWins = await _context.GameRoomStats.AsNoTracking()
            .CountAsync(r => r.UserId == userId && r.GameSlug == "vampir-koylu" && r.IsWin, ct);
        TryUnlock("night_hunter", "Gece Avcısı", "Vampir Köylü oyununda zafer elde ettin.", "🦇", vampWins >= 1);

        var tabuWins = await _context.GameRoomStats.AsNoTracking()
            .CountAsync(r => r.UserId == userId && r.GameSlug == "tabu" && r.IsWin, ct);
        TryUnlock("word_wizard", "Kelime Büyücüsü", "Tabu oyununda takımına zafer kazandırdın.", "🎭", tabuWins >= 1);

        var streak = await _dailySudokuService.GetCurrentStreakAsync(userId, ct);
        TryUnlock("streak_7", "7 Günlük Seri", "7 gün üst üste Günlük Sudoku bulmacasını çözdün!", "🔥", streak >= 7);

        if (toAdd.Count > 0)
        {
            _context.UserAchievements.AddRange(toAdd);
            await _context.SaveChangesAsync(ct);
        }
    }
}
