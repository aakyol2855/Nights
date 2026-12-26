using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Nights.Data;
using Nights.Models.Entities;
using Nights.Services.Games;
using Nights.Services.Games.Modules;
using Nights.Services.Interfaces;

namespace Nights.Services.Implementations;

public sealed class ProfileService : IProfileService
{
    private readonly ApplicationDbContext _context;
    private readonly IDailySudokuService _dailySudokuService;
    private readonly IGameRegistryService _registry;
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
        IGameRegistryService registry,
        IMemoryCache cache)
    {
        _context = context;
        _dailySudokuService = dailySudokuService;
        _registry = registry;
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

    /// <summary>Etkinlik haritasının gösterdiği hafta sayısı.</summary>
    public const int ActivityWeeks = 26;

    public async Task<ProfileDashboardViewModel> GetDashboardAsync(
        string userId, string userName, string email, int? year = null, int? month = null, CancellationToken ct = default)
    {
        await EvaluateAndUnlockAchievementsAsync(userId, ct);

        var en = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "en";
        string T(string tr, string enText) => en ? enText : tr;

        var profile = await _context.UserProfiles.AsNoTracking().FirstOrDefaultAsync(p => p.UserId == userId, ct);
        var scores = await _context.GameScores.AsNoTracking().Where(s => s.UserId == userId).ToListAsync(ct);
        var roomStats = await _context.GameRoomStats.AsNoTracking().Where(r => r.UserId == userId).ToListAsync(ct);
        var badges = await _context.UserAchievements.AsNoTracking().Where(a => a.UserId == userId).ToListAsync(ct);
        var seasonBadges = await _context.SeasonBadges.AsNoTracking()
            .Where(x => x.UserId == userId).OrderByDescending(x => x.AwardedAtUtc).ToListAsync(ct);
        var daily = await _context.DailySudokuAttempts.AsNoTracking()
            .Where(a => a.UserId == userId)
            .Select(a => new { a.PuzzleDate, a.IsCompleted, a.ElapsedSeconds, a.PlayedAtUtc })
            .ToListAsync(ct);
        var puzzles = await _context.DailyPuzzleAttempts.AsNoTracking()
            .Where(a => a.UserId == userId)
            .Select(a => new { a.ElapsedMilliseconds, a.SolvedAtUtc })
            .ToListAsync(ct);
        // StateJson büyük olduğu için yalnızca gereken sütunlar okunur
        var duels = await _context.MubarezeMatches.AsNoTracking()
            .Where(m => m.Status == "Completed" && (m.ChallengerUserId == userId || m.OpponentUserId == userId))
            .Select(m => new
            {
                m.WinnerUserId,
                Rival = m.ChallengerUserId == userId ? m.OpponentUserName : m.ChallengerUserName,
                At = m.CompletedAtUtc ?? m.UpdatedAtUtc
            })
            .ToListAsync(ct);
        // Kullanıcı adları e-posta olduğu için rakibin yalnızca görünen adı gösterilir
        static string Safe(string? name) => GameScoreService.SanitizeRegisteredUserName(name);
        var cards = await _context.UserFlashcardProgresses.AsNoTracking()
            .Where(x => x.UserId == userId)
            .Select(x => new { x.Status, x.NextReviewDateUtc, x.LastReviewedAtUtc })
            .ToListAsync(ct);
        var tasks = await _context.TasniflowTasks.AsNoTracking()
            .Where(t => t.UserId == userId)
            .GroupBy(t => t.IsCompleted)
            .Select(g => new { Done = g.Key, Count = g.Count() })
            .ToListAsync(ct);
        var memories = await _context.Memories.AsNoTracking()
            .Where(m => m.UserId == userId).Select(m => m.CreatedAt).ToListAsync(ct);
        var memoryComments = await _context.MemoryComments.AsNoTracking()
            .Where(x => x.UserId == userId).Select(x => x.CreatedAtUtc).ToListAsync(ct);
        var noteComments = await _context.NoteComments.AsNoTracking()
            .Where(x => x.UserId == userId).Select(x => new { x.CreatedAtUtc, IsArticle = x.ArticleNoteId != null }).ToListAsync(ct);
        var towerProgress = await _context.GameProgresses.AsNoTracking()
            .Where(p => p.UserId == userId && p.GameSlug == MinareMysticaGameModule.GameSlug)
            .Select(p => p.Data)
            .FirstOrDefaultAsync(ct);
        var tower = MinareMysticaStats.Read(towerProgress, en);

        var todayTrt = _dailySudokuService.GetTodayTurkeyDate();
        var calYear = Math.Clamp(year ?? todayTrt.Year, 2024, 2100);
        var calMonth = Math.Clamp(month ?? todayTrt.Month, 1, 12);
        var calendar = await _dailySudokuService.GetMonthlyCalendarAsync(userId, calYear, calMonth, ct);

        WinLossDto Room(string slug) =>
            new(roomStats.Count(r => r.GameSlug == slug && r.IsWin), roomStats.Count(r => r.GameSlug == slug));
        var duelWins = duels.Count(d => d.WinnerUserId == userId);

        // ---- Rekorlar: listede olmayan (kaldırılmış) oyunların eski skorları gösterilmez
        var records = new List<ProfileRecordDto>();
        foreach (var module in _registry.GetActiveGames())
        {
            foreach (var score in scores.Where(s => s.GameSlug == module.Slug).OrderByDescending(s => s.Score))
            {
                records.Add(new ProfileRecordDto(module.Slug, module.Title, DifficultyLabel(module, score.Difficulty, en),
                    score.Score, score.DurationSeconds, score.AchievedAtUtc));
            }
        }

        // ---- Etkinlik
        var log = new List<ProfileActivityDto>();
        log.AddRange(records.Select(r => new ProfileActivityDto(r.AchievedAtUtc, "trophy",
            T($"{r.GameTitle}, {r.DifficultyLabel}: {r.Score} puanla en iyi skorunu yaptın",
              $"{r.GameTitle}, {r.DifficultyLabel}: new personal best with {r.Score} points"),
            $"/Oyunhane/Play/{r.GameSlug}")));
        log.AddRange(daily.Select(d => new ProfileActivityDto(d.PlayedAtUtc, d.IsCompleted ? "check" : "grid",
            d.IsCompleted ? T("Günlük Sudoku'yu çözdün", "Solved the Daily Sudoku") : T("Günlük Sudoku'yu denedin", "Tried the Daily Sudoku"),
            "/Oyunhane/GunlukSudoku")));
        log.AddRange(puzzles.Select(p => new ProfileActivityDto(p.SolvedAtUtc, "check",
            T($"Mübareze günlük bulmacasını {p.ElapsedMilliseconds / 1000.0:0.0} saniyede çözdün",
              $"Solved the daily Mübareze puzzle in {p.ElapsedMilliseconds / 1000.0:0.0} seconds"),
            "/Oyunhane")));
        log.AddRange(duels.Select(d => new ProfileActivityDto(d.At, "swords",
            d.WinnerUserId == userId ? T($"Mübareze'de {Safe(d.Rival)} karşısında kazandın", $"Beat {Safe(d.Rival)} in Mübareze")
            : d.WinnerUserId == null ? T($"Mübareze'de {Safe(d.Rival)} ile berabere kaldın", $"Drew with {Safe(d.Rival)} in Mübareze")
            : T($"Mübareze'de {Safe(d.Rival)} karşısında kaybettin", $"Lost to {Safe(d.Rival)} in Mübareze"),
            "/Oyunhane/Play/mubareze")));
        log.AddRange(roomStats.Select(r =>
        {
            var (name, url) = r.GameSlug switch
            {
                "sudoku-duel" => ("Sudoku Arena", "/Oyunhane/SudokuArena"),
                "vampir-koylu" => (T("Vampir Köylü", "Vampire Village"), "/Oyunhane/Play/vampir-koylu"),
                "tabu" => (T("Tabu", "Taboo"), "/Oyunhane/Play/tabu"),
                _ => (r.GameSlug, "/Oyunhane")
            };
            return new ProfileActivityDto(r.PlayedAtUtc, "users",
                r.IsWin ? T($"{name} maçı kazandın", $"Won a {name} match") : T($"{name} oynadın", $"Played {name}"), url);
        }));
        log.AddRange(badges.Select(a => new ProfileActivityDto(a.UnlockedAtUtc, "medal",
            T($"“{a.Title}” rozetini kazandın", $"Earned the “{BadgeTitleEn(a)}” badge"), "#rozetler")));
        log.AddRange(tower.Achievements.Where(a => a.EarnedAtUtc != null).Select(a => new ProfileActivityDto(a.EarnedAtUtc!.Value, "medal",
            T($"Minare-Mystica: “{a.Title}” başarımını kazandın", $"Minare-Mystica: earned “{a.Title}”"), "#rozetler")));
        log.AddRange(memories.Select(m => new ProfileActivityDto(m, "image", T("Bir hatıra paylaştın", "Shared a memory"), "/Memories")));
        log.AddRange(memoryComments.Select(m => new ProfileActivityDto(m, "comment", T("Bir hatıraya yorum yazdın", "Commented on a memory"), "/Memories")));
        log.AddRange(noteComments.Select(n => new ProfileActivityDto(n.CreatedAtUtc, "comment",
            n.IsArticle ? T("Bir yazıya yorum yazdın", "Commented on an article") : T("Bir nota yorum yazdın", "Commented on a note"),
            n.IsArticle ? "/yazilar" : "/Notes")));

        var today = DateOnly.FromDateTime(todayTrt);
        var since = today.AddDays(-7 * ActivityWeeks);
        var byDay = log.Select(l => l.AtUtc)
            .Concat(cards.Select(x => x.LastReviewedAtUtc))
            .Select(at => DateOnly.FromDateTime(AuditLogService.ToTurkeyTime(at)))
            .Where(d => d > since && d <= today)
            .GroupBy(d => d)
            .ToDictionary(g => g.Key, g => g.Count());

        // ---- Günlük Sudoku serileri
        var solvedDays = daily.Where(d => d.IsCompleted).Select(d => d.PuzzleDate.Date).Distinct().Order().ToList();
        int bestStreak = 0, run = 0;
        for (var i = 0; i < solvedDays.Count; i++)
        {
            run = i > 0 && solvedDays[i] == solvedDays[i - 1].AddDays(1) ? run + 1 : 1;
            bestStreak = Math.Max(bestStreak, run);
        }

        return new ProfileDashboardViewModel
        {
            UserId = userId,
            UserName = Safe(userName),
            Email = email,
            AvatarKey = profile != null ? ResolveAvatarInfo(profile.AvatarKey).Key : Catalog[0].Key,
            Bio = profile?.Bio,
            AvatarCatalog = Catalog,

            FirstSeenUtc = log.Count > 0 ? log.Min(l => l.AtUtc) : null,
            MatchesPlayed = daily.Count + puzzles.Count + duels.Count + roomStats.Count + tower.Matches,
            MatchesWon = solvedDays.Count + puzzles.Count + duelWins + roomStats.Count(r => r.IsWin) + tower.Wins,

            Records = records,
            SudokuDuel = Room("sudoku-duel"),
            Taboo = Room("tabu"),
            Vampire = Room("vampir-koylu"),
            MubarezePvp = new WinLossDto(duelWins, duels.Count),
            DailyPuzzleBestMs = puzzles.Count > 0 ? puzzles.Min(p => p.ElapsedMilliseconds) : null,
            MinareMystica = tower,
            HasTowerScore = scores.Any(s => s.GameSlug is MinareMysticaGameModule.GameSlug or MinareMysticaGameModule.OldSlug),
            HasFlawlessSudoku = scores.Any(s => s.GameSlug == "sudoku" && s.Mistakes == 0),

            DailySolved = solvedDays.Count,
            DailyBestSeconds = daily.Where(d => d.IsCompleted && d.ElapsedSeconds > 0).Select(d => (int?)d.ElapsedSeconds).Min(),
            DailyStreak = await _dailySudokuService.GetCurrentStreakAsync(userId, ct),
            DailyBestStreak = bestStreak,
            MonthlyCalendar = calendar,
            CalendarYear = calYear,
            CalendarMonth = calMonth,

            CardsStudied = cards.Count,
            CardsMastered = cards.Count(x => x.Status == "Mastered"),
            CardsDue = cards.Count(x => x.NextReviewDateUtc <= DateTime.UtcNow),
            TasksOpen = tasks.Where(t => !t.Done).Sum(t => t.Count),
            TasksDone = tasks.Where(t => t.Done).Sum(t => t.Count),
            MemoriesShared = memories.Count,
            CommentsWritten = memoryComments.Count + noteComments.Count,

            Badges = badges.GroupBy(a => a.BadgeKey, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.Min(a => a.UnlockedAtUtc), StringComparer.OrdinalIgnoreCase),
            SeasonBadges = seasonBadges,

            TodayTr = today,
            ActivityByDay = byDay,
            RecentActivity = log.OrderByDescending(l => l.AtUtc).Take(8).ToList()
        };
    }

    private static string BadgeTitleEn(UserAchievement a) => a.BadgeKey switch
    {
        "flawless_mind" => "Flawless Mind", "duel_master" => "Duel Master", "night_hunter" => "Night Hunter",
        "word_wizard" => "Word Wizard", "streak_7" => "7 Day Streak", "mimar-ustasi" => "Tower Architect",
        _ => a.Title
    };

    private static string DifficultyLabel(IGameModule module, string key, bool en)
    {
        var english = key switch
        {
            "easy" => "Easy", "medium" => "Medium", "hard" => "Hard", "impossible" => "Impossible",
            "apprentice" => "Apprentice", "tactician" => "Tactician", "grandmaster" => "Grandmaster",
            "race" => "Race", "survival" => "Survival", "puzzle" => "Puzzle", "endless" => "Endless tower", "scales" => "Crystal scales",
            _ => null
        };
        if (en && english != null) return english;
        return module.Difficulties.FirstOrDefault(d => string.Equals(d.Key, key, StringComparison.OrdinalIgnoreCase))?.Label ?? key;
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
