using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Nights.Models.ViewModels;
using Nights.Services.Games;
using Nights.Services.Interfaces;

namespace Nights.Controllers;

public class OyunhaneController : Controller
{
    private readonly IGameRegistryService _gameRegistry;
    private readonly IGameScoreService _scoreService;
    private readonly IGameSettingService _settingService;
    private readonly ISeasonBadgeService _seasonBadgeService;
    private readonly IDailyPuzzleService _dailyPuzzleService;
    private readonly IDailySudokuService _dailySudokuService;
    private readonly ITabooService _tabooService;
    private readonly IProfileService _profileService;
    private readonly IStringLocalizer<SharedResource> _localizer;
    private readonly ILogger<OyunhaneController> _logger;

    private static readonly string[] MubarezeI18nKeys =
    [
        "Mubareze_Title", "Mubareze_Subtitle",
        "Mubareze_Diff_Apprentice", "Mubareze_Diff_Tactician", "Mubareze_Diff_Grandmaster",
        "Mubareze_Row_Melee", "Mubareze_Row_Ranged", "Mubareze_Row_Siege",
        "Mubareze_YourTurn", "Mubareze_AiTurn", "Mubareze_Passed", "Mubareze_PassBtn",
        "Mubareze_NewMatch", "Mubareze_Round", "Mubareze_Deck", "Mubareze_Graveyard",
        "Mubareze_Hand", "Mubareze_Weather",
        "Mubareze_MulliganTitle", "Mubareze_MulliganDesc", "Mubareze_MulliganStart", "Mubareze_MulliganLeft",
        "Mubareze_ChooseRowForHorn", "Mubareze_ChooseMedicTitle",
        "Mubareze_RoundWon", "Mubareze_RoundLost", "Mubareze_RoundDraw",
        "Mubareze_MatchWon", "Mubareze_MatchLost",
        "Mubareze_Ability_Hero", "Mubareze_Ability_Spy", "Mubareze_Ability_Medic", "Mubareze_Ability_Horn",
        "Mubareze_Ability_WeatherMelee", "Mubareze_Ability_WeatherRanged", "Mubareze_Ability_WeatherSiege",
        "Mubareze_Ability_ClearWeather", "Mubareze_Ability_Unit",
        "Mubareze_Card_azap_neferi", "Mubareze_Card_sekban_bolugu", "Mubareze_Card_yeniceri_ortasi", "Mubareze_Card_has_oda_muhafizi",
        "Mubareze_Card_yaya_kemankes", "Mubareze_Card_timarli_sipahi", "Mubareze_Card_solak_muhafizlari", "Mubareze_Card_delibasi_suvarisi",
        "Mubareze_Card_lagimci_ocagi", "Mubareze_Card_humbaraci_birligi", "Mubareze_Card_balyemez_topu", "Mubareze_Card_sahi_topu",
        "Mubareze_Card_akinci_beyi", "Mubareze_Card_ulak", "Mubareze_Card_ordu_cerrahi", "Mubareze_Card_mehter_takimi",
        "Mubareze_Card_balkan_ayazi", "Mubareze_Card_bogaz_sisi", "Mubareze_Card_saganak_yagmur", "Mubareze_Card_gunesli_sancak",
        "Mubareze_Geo_Mode_FixedPerMatch", "Mubareze_Geo_Mode_DynamicPerRound",
        "Mubareze_Geo_MountainPass", "Mubareze_Geo_MountainPass_Desc",
        "Mubareze_Geo_SwampMarsh", "Mubareze_Geo_SwampMarsh_Desc",
        "Mubareze_Geo_MistyValley", "Mubareze_Geo_MistyValley_Desc",
        "Mubareze_Geo_OpenSteppe", "Mubareze_Geo_OpenSteppe_Desc",
        "Mubareze_Role_infantry", "Mubareze_Role_cavalry", "Mubareze_Role_ranged", "Mubareze_Role_siege", "Mubareze_Role_support",
        "Mubareze_NizamBtn", "Mubareze_NizamActive", "Mubareze_NizamUsed",
        "Mubareze_CooldownLabel", "Mubareze_ArtilleryReady", "Mubareze_TurnTimer", "Mubareze_TimeoutNotice",
        "Mubareze_Mode_AI", "Mubareze_Mode_PvP", "Mubareze_PvP_LoginRequired",
        "Mubareze_PvP_UsernamePlaceholder", "Mubareze_PvP_ChallengeBtn",
        "Mubareze_PvP_Accept", "Mubareze_PvP_Decline", "Mubareze_PvP_OpenMatch",
        "Mubareze_PvP_LobbyTitle", "Mubareze_PvP_NoMatches", "Mubareze_BattleLog",
        "Mubareze_Setup_Title", "Mubareze_Setup_Subtitle", "Mubareze_Setup_StartAI",
        "Mubareze_Setup_Difficulty", "Mubareze_Setup_Geography", "Mubareze_Setup_GeoRandom",
        "Mubareze_Setup_GeoMode", "Mubareze_Setup_RulesBtn", "Mubareze_Setup_BackToSetup",
        "Mubareze_PvP_InviteCodePlaceholder", "Mubareze_PvP_JoinByCodeBtn",
        "Mubareze_PvP_WaitingApproval", "Mubareze_PvP_CancelInvite",
        "Mubareze_PvP_CopyCode", "Mubareze_PvP_CodeCopied", "Mubareze_PvP_ShareCodeHint",
        "Mubareze_PlayCardBtn", "Mubareze_MatchEnded",
        "Mubareze_Mode_Scenarios", "Mubareze_Scenario_StartBtn",
        "Mubareze_Scenario_Plevne_Title", "Mubareze_Scenario_Plevne_Desc",
        "Mubareze_Scenario_Vienna_Title", "Mubareze_Scenario_Vienna_Desc",
        "Mubareze_Scenario_Mohacs_Title", "Mubareze_Scenario_Mohacs_Desc"
    ];

    public OyunhaneController(
        IGameRegistryService gameRegistry,
        IGameScoreService scoreService,
        IGameSettingService settingService,
        ISeasonBadgeService seasonBadgeService,
        IDailyPuzzleService dailyPuzzleService,
        IDailySudokuService dailySudokuService,
        ITabooService tabooService,
        IProfileService profileService,
        IStringLocalizer<SharedResource> localizer,
        ILogger<OyunhaneController> logger)
    {
        _gameRegistry = gameRegistry;
        _scoreService = scoreService;
        _settingService = settingService;
        _seasonBadgeService = seasonBadgeService;
        _dailyPuzzleService = dailyPuzzleService;
        _dailySudokuService = dailySudokuService;
        _tabooService = tabooService;
        _profileService = profileService;
        _localizer = localizer;
        _logger = logger;
    }

    [HttpGet("Oyunhane")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var allGames = _gameRegistry.GetActiveGames();
        var settingsMap = await _settingService.GetAllEffectiveSettingsAsync(ct);

        var enabledGames = allGames
            .Where(g => !settingsMap.TryGetValue(g.Slug, out var st) || st.IsEnabled)
            .ToList();

        var topTier = await _scoreService.GetGlobalTopTierListAsync(User, HttpContext.Session, ct);
        var recentBadges = await _seasonBadgeService.GetRecentBadgesAsync(8, ct);
        var playerBadges = await _seasonBadgeService.GetBadgesByPlayerAsync(ct);

        var currentUserId = User.Identity?.IsAuthenticated == true ? User.FindFirstValue(ClaimTypes.NameIdentifier) : null;
        ViewBag.TodayPuzzle = await _dailyPuzzleService.GetTodayPuzzleAsync(ct);
        ViewBag.FastestPuzzleSolvers = await _dailyPuzzleService.GetFastestSolversAsync(10, ct);
        ViewBag.MubarezeTopWinners = await _dailyPuzzleService.GetMubarezeTopWinnersAsync(10, ct);
        ViewBag.DailySudokuLeaderboard = await _dailySudokuService.GetTodayLeaderboardAsync(10, currentUserId, ct);

        var vm = new OyunhaneIndexViewModel
        {
            Games = enabledGames,
            GameSettings = settingsMap,
            GlobalTopTier = topTier,
            RecentSeasonBadges = recentBadges,
            PlayerBadges = playerBadges,
            IsAuthenticated = User.Identity?.IsAuthenticated == true
        };

        return View(vm);
    }

    [HttpGet("Oyunhane/GunlukBulmaca")]
    public async Task<IActionResult> DailyPuzzle(CancellationToken ct)
    {
        var puzzle = await _dailyPuzzleService.GetTodayPuzzleAsync(ct);
        ViewBag.FastestSolvers = await _dailyPuzzleService.GetFastestSolversAsync(10, ct);
        ViewData["Title"] = "Günlük Bulmaca — Mübareze";
        ViewData["OgTitle"] = "Mübareze Günlük Bulmaca — DİVAN Oyunhane";
        ViewData["OgDescription"] = "Elindeki 3 kartla tek turda rakibi yen! Her gün yenilenen 1 dakikalık strateji bulmacası.";
        return View(puzzle);
    }

    [HttpPost("Oyunhane/SolveDailyPuzzle")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SolveDailyPuzzle([FromBody] SolveDailyPuzzleRequest request, CancellationToken ct)
    {
        if (request == null || request.PuzzleId <= 0)
            return BadRequest(new { success = false, message = "Geçersiz bulmaca verisi." });

        var userId = User.Identity?.IsAuthenticated == true ? User.FindFirstValue(ClaimTypes.NameIdentifier) : null;
        var playerName = User.Identity?.IsAuthenticated == true
            ? (User.Identity?.Name ?? "Üye")
            : (!string.IsNullOrWhiteSpace(request.GuestName) ? request.GuestName.Trim() : "Misafir");

        var (success, isSolved, message, finalPower) = await _dailyPuzzleService.SubmitSolutionAsync(
            request.PuzzleId, request.PlayedCardIds ?? Array.Empty<int>(), request.ElapsedMs, userId, playerName, ct);

        var leaderboard = isSolved ? await _dailyPuzzleService.GetFastestSolversAsync(10, ct) : null;
        return Ok(new { success, isSolved, message, finalPower, leaderboard });
    }

    public sealed class SolveDailyPuzzleRequest
    {
        public int PuzzleId { get; set; }
        public int[]? PlayedCardIds { get; set; }
        public int ElapsedMs { get; set; }
        public string? GuestName { get; set; }
    }

    [HttpGet("Oyunhane/Play/{slug}")]
    public async Task<IActionResult> Play(string slug, CancellationToken ct)
    {
        var module = _gameRegistry.GetBySlug(slug);
        if (module == null)
        {
            _logger.LogWarning("[OyunhaneController] İstenen oyun bulunamadı: {Slug}", slug);
            return NotFound();
        }

        var setting = await _settingService.GetEffectiveSettingAsync(module.Slug, ct);
        if (setting != null && !setting.IsEnabled)
        {
            _logger.LogWarning("[OyunhaneController] Devre dışı bırakılmış oyuna erişim denemesi: {Slug}", slug);
            return NotFound();
        }

        var defaultDiff = module.Difficulties.FirstOrDefault()?.Key ?? "all";
        var initialBoard = await _scoreService.GetGameLeaderboardAsync(module.Slug, defaultDiff, User, HttpContext.Session, ct);
        var isAuthenticated = User.Identity?.IsAuthenticated == true;

        var localizedJson = "{}";
        if (string.Equals(module.Slug, "mubareze", StringComparison.OrdinalIgnoreCase))
        {
            var dict = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var key in MubarezeI18nKeys)
            {
                dict[key] = _localizer[key].Value;
            }
            localizedJson = JsonSerializer.Serialize(dict);
        }

        var cleanGameDesc = string.Join(" ", (module.Description ?? string.Empty)
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (cleanGameDesc.Length > 155)
            cleanGameDesc = cleanGameDesc[..152].TrimEnd() + "...";

        ViewData["Title"] = module.Title;
        ViewData["MetaDescription"] = cleanGameDesc;
        ViewData["OgTitle"] = $"{module.Title} — DİVAN Oyunhane";
        ViewData["OgDescription"] = cleanGameDesc;
        ViewData["OgType"] = "website";
        if (string.Equals(module.Slug, "kule-mimar", StringComparison.OrdinalIgnoreCase))
        {
            ViewData["OgImage"] = "/images/games/covers/kule-mimar.webp";
        }

        var vm = new OyunhanePlayViewModel
        {
            Game = module,
            EffectiveSetting = setting,
            InitialLeaderboard = initialBoard,
            IsAuthenticated = isAuthenticated,
            SafeCurrentUserName = isAuthenticated ? GameScoreService.SanitizeRegisteredUserName(User.Identity?.Name) : string.Empty,
            LocalizedStringsJson = localizedJson
        };

        return View(vm);
    }

    [HttpGet("Oyunhane/GunlukSudoku")]
    public async Task<IActionResult> DailySudoku(int? year, int? month, CancellationToken ct)
    {
        var userId = User.Identity?.IsAuthenticated == true ? User.FindFirstValue(ClaimTypes.NameIdentifier) : null;
        var todayTr = _dailySudokuService.GetTodayTurkeyDate();
        var targetYear = year ?? todayTr.Year;
        var targetMonth = month ?? todayTr.Month;

        var todayPuzzle = await _dailySudokuService.GetTodayPuzzleAsync(userId, ct);
        var calendar = !string.IsNullOrWhiteSpace(userId)
            ? await _dailySudokuService.GetMonthlyCalendarAsync(userId, targetYear, targetMonth, ct)
            : new List<DailySudokuCalendarDayDto>();
        var streak = !string.IsNullOrWhiteSpace(userId)
            ? await _dailySudokuService.GetCurrentStreakAsync(userId, ct)
            : 0;
        var todayLeaderboard = await _dailySudokuService.GetTodayLeaderboardAsync(10, userId, ct);

        ViewBag.Calendar = calendar;
        ViewBag.CalendarYear = targetYear;
        ViewBag.CalendarMonth = targetMonth;
        ViewBag.Streak = streak;
        ViewBag.TodayLeaderboard = todayLeaderboard;
        ViewBag.IsAuthenticated = !string.IsNullOrWhiteSpace(userId);
        ViewData["Title"] = "Günlük Sudoku — Oyunhane";
        ViewData["OgTitle"] = "Günlük Sudoku & Aylık Takvim — DİVAN Oyunhane";
        ViewData["OgDescription"] = "Her gün herkes için aynı zorlukta tek denemelik Günlük Sudoku! Serini koru, aylık takvimi yeşile boya.";
        return View(todayPuzzle);
    }

    public sealed class SubmitDailySudokuRequest
    {
        public bool IsCompleted { get; set; }
        public bool IsFailed { get; set; }
        public int ElapsedSeconds { get; set; }
        public int MistakeCount { get; set; }
        public int Score { get; set; }
    }

    [HttpPost("Oyunhane/SubmitDailySudoku")]
    [Authorize]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SubmitDailySudoku([FromBody] SubmitDailySudokuRequest request, CancellationToken ct)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(userId) || request == null)
            return BadRequest(new { success = false, message = "Geçersiz istek." });

        var (success, message) = await _dailySudokuService.SubmitTodayAttemptAsync(
            userId, request.IsCompleted, request.IsFailed, request.ElapsedSeconds, request.MistakeCount, request.Score, ct);

        if (success)
        {
            await _profileService.EvaluateAndUnlockAchievementsAsync(userId, ct);
        }

        var streak = await _dailySudokuService.GetCurrentStreakAsync(userId, ct);
        var leaderboard = await _dailySudokuService.GetTodayLeaderboardAsync(10, userId, ct);
        return Ok(new { success, message, streak, leaderboard });
    }

    [HttpGet("Oyunhane/Sudoku1v1")]
    public IActionResult SudokuDuel()
    {
        var isAuth = User.Identity?.IsAuthenticated == true;
        ViewBag.IsAuthenticated = isAuth;
        ViewBag.PlayerName = isAuth ? GameScoreService.SanitizeRegisteredUserName(User.Identity?.Name) : "Misafir";
        ViewData["Title"] = "Sudoku 1v1 Canlı Yarış — Oyunhane";
        ViewData["OgTitle"] = "Sudoku 1v1 Canlı Düello — DİVAN Oyunhane";
        ViewData["OgDescription"] = "Arkadaşını davet kodu veya kullanıcı adıyla davet et, aynı Sudoku tahtasında canlı yarış!";
        return View();
    }

    [HttpGet("api/games/tabu/deck")]
    public async Task<IActionResult> GetTabooDeck([FromQuery] int count = 60, CancellationToken ct = default)
    {
        var cards = await _tabooService.GetShuffledDeckAsync(Math.Clamp(count, 10, 120), ct);
        return Ok(cards);
    }
}
