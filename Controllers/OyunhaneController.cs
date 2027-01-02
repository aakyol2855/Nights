using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Nights.Models.ViewModels;
using Nights.Security;
using Nights.Services.Games;
using Nights.Services.Games.Modules;
using Nights.Services.Interfaces;
using static Nights.Infrastructure.Ui;

namespace Nights.Controllers;

[RequireModule(Permissions.Oyunhane.Play)]
public class OyunhaneController : Controller
{
    private readonly IGameRegistryService _gameRegistry;
    private readonly IGameScoreService _scoreService;
    private readonly IGameSettingService _settingService;
    private readonly ISeasonBadgeService _seasonBadgeService;
    private readonly IDailyPuzzleService _dailyPuzzleService;
    private readonly IDailySudokuService _dailySudokuService;
    private readonly ISudokuArenaService _sudokuArenaService;
    private readonly ITabooService _tabooService;
    private readonly IProfileService _profileService;
    private readonly IStringLocalizer<SharedResource> _localizer;
    private readonly ILogger<OyunhaneController> _logger;

    private static readonly string[] SudokuArenaI18nKeys =
    [
        "Games_Easy", "Games_Medium", "Games_Hard", "Games_Time", "Games_Mistakes",
        "Games_GuestPill", "Games_EmptyLeaderboard",
        "SudokuArena_BadgeConnecting", "SudokuArena_BadgeConnected", "SudokuArena_BadgeError",
        "SudokuArena_ConnFailedMsg", "SudokuArena_AcceptBtn", "SudokuArena_DeclineBtn",
        "SudokuArena_InviteIncoming", "SudokuArena_CreateRoomTitle", "SudokuArena_SelectModeLabel",
        "SudokuArena_Mode_Duel", "SudokuArena_Mode_Duel_Desc",
        "SudokuArena_Mode_BattleRoyale", "SudokuArena_Mode_BattleRoyale_Desc",
        "SudokuArena_Mode_Coop", "SudokuArena_Mode_Coop_Desc",
        "SudokuArena_DifficultyLabel", "SudokuArena_MaxPlayersLabel", "SudokuArena_PlayersCountFmt",
        "SudokuArena_AccessLabel", "SudokuArena_AccessPublic", "SudokuArena_AccessPrivate",
        "SudokuArena_DirectInviteLabel", "SudokuArena_DirectInvitePlaceholder", "SudokuArena_CreateBtn",
        "SudokuArena_JoinByCodeTitle", "SudokuArena_RoomCodeLabel", "SudokuArena_RoomCodePlaceholder",
        "SudokuArena_JoinBtn", "SudokuArena_InvalidCodeMsg", "SudokuArena_PublicLobbyTitle",
        "SudokuArena_RefreshBtn", "SudokuArena_PublicLobbyEmpty", "SudokuArena_QuickJoinBtn",
        "SudokuArena_WaitingRoomTitle", "SudokuArena_CopyCodeBtn", "SudokuArena_CodeCopied",
        "SudokuArena_WaitingPlayersHint", "SudokuArena_StartMatchBtn", "SudokuArena_LeaveRoomBtn",
        "SudokuArena_HostBadge", "SudokuArena_YouBadge", "SudokuArena_RulesTitle",
        "SudokuArena_RuleMove", "SudokuArena_RuleRegion", "SudokuArena_RuleCoop", "SudokuArena_RulePenalty",
        "SudokuArena_HudRoom", "SudokuArena_HudTime", "SudokuArena_HudScore", "SudokuArena_HudTeamScore",
        "SudokuArena_HudCombo", "SudokuArena_HudLives", "SudokuArena_HudProgress",
        "SudokuArena_NotesBtn", "SudokuArena_ClearNotesBtn", "SudokuArena_SpectatorBanner",
        "SudokuArena_FreezeTitle", "SudokuArena_FinalCountdownText",
        "SudokuArena_PopupRegion", "SudokuArena_PopupSynergy", "SudokuArena_PopupFirstFinish",
        "SudokuArena_PopupFreeze", "SudokuArena_PopupEliminated",
        "SudokuArena_ModalTitle", "SudokuArena_ColRank", "SudokuArena_ColPlayer", "SudokuArena_ColScore",
        "SudokuArena_ColCorrect", "SudokuArena_ColMaxCombo", "SudokuArena_ColMistakes",
        "SudokuArena_MvpBadge", "SudokuArena_StatusSolved", "SudokuArena_StatusEliminated",
        "SudokuArena_StatusAlive", "SudokuArena_RematchBtn", "SudokuArena_BackToLobbyBtn",
        "SudokuArena_LeaderboardTitle", "SudokuArena_SaveGuestBtn"
    ];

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
        ISudokuArenaService sudokuArenaService,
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
        _sudokuArenaService = sudokuArenaService;
        _tabooService = tabooService;
        _profileService = profileService;
        _localizer = localizer;
        _logger = logger;
    }

    // Süreyi istemci bildirir; sayfanın açılışından beri geçen süreden kısa olamaz
    // ve sayfayı yenilemek süreyi sıfırlamaz (cevabı görüp yenileyen 2 saniyelik skor yapıyordu)
    private void MarkOpened(string game)
    {
        if (SinceOpenedMs(game) is > 0 and < 600_000) return;
        HttpContext.Session.SetString($"Divan.Opened.{game}", DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString());
    }

    private int SinceOpenedMs(string game)
        => long.TryParse(HttpContext.Session.GetString($"Divan.Opened.{game}"), out var at)
            ? (int)Math.Clamp(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - at, 0, 3_600_000)
            : 0;

    [HttpGet("/oyunhane")]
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

    [HttpGet("/oyunhane/gunluk-bulmaca")]
    public async Task<IActionResult> DailyPuzzle(CancellationToken ct)
    {
        MarkOpened("puzzle");
        var puzzle = await _dailyPuzzleService.GetTodayPuzzleAsync(ct);
        ViewBag.FastestSolvers = await _dailyPuzzleService.GetFastestSolversAsync(10, ct);
        ViewData["Title"] = T("Günlük Bulmaca — Mübareze", "Daily Puzzle — Mubareze");
        ViewData["OgTitle"] = T("Mübareze Günlük Bulmaca — DİVAN Oyunhane", "Mubareze Daily Puzzle — DİVAN Arcade");
        ViewData["OgDescription"] = T("Elindeki 3 kartla tek turda rakibi yen! Her gün yenilenen 1 dakikalık strateji bulmacası.", "Beat the target in one turn with 3 cards! A one-minute strategy puzzle, new every day.");
        return View(puzzle);
    }

    [HttpPost("Oyunhane/SolveDailyPuzzle")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("game-score-policy")]
    public async Task<IActionResult> SolveDailyPuzzle([FromBody] SolveDailyPuzzleRequest request, [FromServices] GuestNickService nicks, CancellationToken ct)
    {
        if (request == null || request.PuzzleId <= 0)
            return BadRequest(new { success = false, message = T("Geçersiz bulmaca verisi.", "Invalid puzzle data.") });

        var userId = User.Identity?.IsAuthenticated == true ? User.FindFirstValue(ClaimTypes.NameIdentifier) : null;
        var sessionSolveKey = $"Divan.DailyPuzzleSolved.{DateTime.UtcNow:yyyyMMdd}";
        if (string.IsNullOrWhiteSpace(userId) && HttpContext.Session.GetString(sessionSolveKey) == "1")
        {
            return BadRequest(new
            {
                success = false,
                isSolved = false,
                message = T("Bugünün günlük bulmacasından bu oturumda zaten puan aldınız.", "You already scored today's puzzle in this session.")
            });
        }

        var playerName = User.Identity?.IsAuthenticated == true
            ? (User.Identity?.Name ?? "Üye")
            : (!string.IsNullOrWhiteSpace(request.GuestName) ? request.GuestName.Trim() : "Misafir");

        if (userId == null && await nicks.ValidateAsync(request.GuestName, ct) is { } nickError)
            return BadRequest(new { success = false, isSolved = false, nickError = true, message = nickError });

        var (success, isSolved, message, finalPower) = await _dailyPuzzleService.SubmitSolutionAsync(
            request.PuzzleId, request.PlayedCardIds ?? Array.Empty<int>(), Math.Max(request.ElapsedMs, SinceOpenedMs("puzzle")), userId, playerName, ct);

        if (success && isSolved && string.IsNullOrWhiteSpace(userId))
        {
            HttpContext.Session.SetString(sessionSolveKey, "1");
        }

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

    [HttpGet("/oyunhane/{slug}")]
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
        string? currentUserAvatarPath = null;
        if (isAuthenticated)
        {
            var currentUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!string.IsNullOrWhiteSpace(currentUserId))
            {
                var avatarKey = await _profileService.GetUserAvatarKeyAsync(currentUserId, ct);
                currentUserAvatarPath = _profileService.GetAvatarInfo(avatarKey).ImagePath;
            }
        }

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
        ViewData["OgTitle"] = $"{module.Title} — DİVAN {_localizer["Nav_Games"].Value}";
        ViewData["OgDescription"] = cleanGameDesc;
        ViewData["OgType"] = "website";
        if (module.Cover != null)
        {
            ViewData["OgImage"] = $"/images/games/covers/{module.Cover}.webp";
        }
        else if (HttpContext.RequestServices.GetRequiredService<Nights.Infrastructure.SiteImages>().Find(module.Slug) is { } picture)
        {
            ViewData["OgImage"] = picture;
        }

        var vm = new OyunhanePlayViewModel
        {
            Game = module,
            EffectiveSetting = setting,
            InitialLeaderboard = initialBoard,
            IsAuthenticated = isAuthenticated,
            SafeCurrentUserName = isAuthenticated ? GameScoreService.SanitizeRegisteredUserName(User.Identity?.Name) : string.Empty,
            PlayerKey = User.FindFirstValue(ClaimTypes.NameIdentifier) is { Length: > 0 } id
                ? Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(id)))[..20]
                : string.Empty,
            CurrentUserAvatarPath = currentUserAvatarPath,
            LocalizedStringsJson = localizedJson
        };

        return View(vm);
    }

    [HttpGet("/oyunhane/gunluk-sudoku")]
    public async Task<IActionResult> DailySudoku(int? year, int? month, CancellationToken ct)
    {
        var userId = User.Identity?.IsAuthenticated == true ? User.FindFirstValue(ClaimTypes.NameIdentifier) : null;
        var todayTr = _dailySudokuService.GetTodayTurkeyDate();
        var targetYear = Math.Clamp(year ?? todayTr.Year, 2024, 2100);
        var targetMonth = Math.Clamp(month ?? todayTr.Month, 1, 12);

        MarkOpened("sudoku");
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
        ViewData["Title"] = T("Günlük Sudoku — Oyunhane", "Daily Sudoku — Arcade");
        ViewData["OgTitle"] = T("Günlük Sudoku & Aylık Takvim — DİVAN Oyunhane", "Daily Sudoku & Monthly Calendar — DİVAN Arcade");
        ViewData["OgDescription"] = T("Her gün herkes için aynı zorlukta tek denemelik Günlük Sudoku! Serini koru, aylık takvimi yeşile boya.", "One Daily Sudoku, one attempt, the same board for everyone. Keep your streak and turn the calendar green.");
        return View(todayPuzzle);
    }

    public sealed class SubmitDailySudokuRequest
    {
        public int[]? Board { get; set; }
        public int ElapsedSeconds { get; set; }
    }

    [HttpPost("Oyunhane/SubmitDailySudoku")]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("game-score-policy")]
    public async Task<IActionResult> SubmitDailySudoku([FromBody] SubmitDailySudokuRequest request, CancellationToken ct)
    {
        if (request?.Board == null || request.Board.Length != 81)
            return BadRequest(new { success = false, message = T("Geçersiz Sudoku tahtası verisi.", "Invalid Sudoku board.") });

        var userId = User.Identity?.IsAuthenticated == true
            ? User.FindFirstValue(ClaimTypes.NameIdentifier)
            : null;

        var sessionSudokuKey = $"Divan.DailySudokuPlayed.{_dailySudokuService.GetTodayTurkeyDate():yyyyMMdd}";
        if (string.IsNullOrWhiteSpace(userId) && HttpContext.Session.GetString(sessionSudokuKey) == "1")
        {
            return BadRequest(new { success = false, message = T("Bugünün Günlük Sudoku hakkını bu oturumda zaten kullandınız.", "You already used today's attempt in this session.") });
        }

        var result = await _dailySudokuService.SubmitTodayAttemptAsync(
            userId, request.Board, Math.Max(request.ElapsedSeconds, SinceOpenedMs("sudoku") / 1000), ct);

        if (!result.Success)
        {
            return BadRequest(new { success = false, message = result.Message });
        }

        if (string.IsNullOrWhiteSpace(userId) && (result.IsCompleted || result.IsFailed))
        {
            HttpContext.Session.SetString(sessionSudokuKey, "1");
        }

        if (result.IsSavedPermanently && !string.IsNullOrWhiteSpace(userId))
        {
            await _profileService.EvaluateAndUnlockAchievementsAsync(userId, ct);
        }

        var streak = !string.IsNullOrWhiteSpace(userId)
            ? await _dailySudokuService.GetCurrentStreakAsync(userId, ct)
            : 0;
        var leaderboard = await _dailySudokuService.GetTodayLeaderboardAsync(10, userId, ct);
        return Ok(new
        {
            success = result.Success,
            message = result.Message,
            isCompleted = result.IsCompleted,
            isFailed = result.IsFailed,
            mistakeCount = result.MistakeCount,
            score = result.Score,
            isSavedPermanently = result.IsSavedPermanently,
            streak,
            leaderboard
        });
    }

    [HttpGet("/oyunhane/sudoku-arena")]
    public async Task<IActionResult> SudokuDuel(CancellationToken ct = default)
    {
        var isAuth = User.Identity?.IsAuthenticated == true;
        if (isAuth && !Permissions.HasPermission(User, Permissions.Oyunhane.Play))
        {
            return Forbid();
        }

        var userId = isAuth ? User.FindFirstValue(ClaimTypes.NameIdentifier) : null;
        string? playerAvatarPath = null;
        if (isAuth && !string.IsNullOrWhiteSpace(userId))
        {
            var avatarKey = await _profileService.GetUserAvatarKeyAsync(userId, ct);
            playerAvatarPath = _profileService.GetAvatarInfo(avatarKey).ImagePath;
        }

        var i18nDict = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var key in SudokuArenaI18nKeys)
        {
            i18nDict[key] = _localizer[key].Value;
        }

        var initialLeaderboard = await _scoreService.GetGameLeaderboardAsync("sudoku", "all", User, HttpContext.Session, ct);

        ViewBag.IsAuthenticated = isAuth;
        ViewBag.PlayerName = isAuth ? GameScoreService.SanitizeRegisteredUserName(User.Identity?.Name) : T("Misafir", "Guest");
        ViewBag.PlayerAvatarPath = playerAvatarPath;
        ViewBag.ArenaI18nJson = JsonSerializer.Serialize(i18nDict);
        ViewBag.InitialLeaderboard = initialLeaderboard;
        ViewData["Title"] = $"{_localizer["SudokuDuel_Title"].Value} — {_localizer["Nav_Games"].Value}";
        ViewData["OgTitle"] = $"{_localizer["SudokuDuel_Title"].Value} — DİVAN {_localizer["Nav_Games"].Value}";
        ViewData["OgDescription"] = _localizer["SudokuDuel_Subtitle"].Value;
        return View();
    }

    public sealed class ClaimSudokuArenaScoreRequest
    {
        public string? ClaimToken { get; set; }
        public string? DisplayName { get; set; }
    }

    [HttpPost("Oyunhane/ClaimSudokuArenaScore")]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("game-score-policy")]
    public async Task<IActionResult> ClaimSudokuArenaScore([FromBody] ClaimSudokuArenaScoreRequest request, [FromServices] GuestNickService nicks, CancellationToken ct)
    {
        if (User.Identity?.IsAuthenticated == true && !Permissions.HasPermission(User, Permissions.Oyunhane.Play))
        {
            return Forbid();
        }

        if (request == null || string.IsNullOrWhiteSpace(request.ClaimToken))
        {
            return BadRequest(new { success = false, message = T("Geçersiz skor doğrulama anahtarı.", "Invalid score token.") });
        }

        // Rumuz reddedilirse tek kullanımlık anahtar harcanmasın; oyuncu başka rumuzla yeniden deneyebilsin
        if (await nicks.ValidateAsync(request.DisplayName, ct) is { } nickError)
            return BadRequest(new { success = false, message = nickError });

        if (!_sudokuArenaService.TryConsumeGuestClaimToken(request.ClaimToken, out var claim))
        {
            return BadRequest(new { success = false, message = T("Bu maç skoru zaten işlendi veya doğrulama süresi doldu.", "This score was already recorded or the token expired.") });
        }

        var nick = string.IsNullOrWhiteSpace(request.DisplayName)
            ? claim.DefaultDisplayName
            : request.DisplayName;

        var result = await _scoreService.RecordServerVerifiedScoreAsync(
            "sudoku",
            claim.Difficulty,
            claim.VerifiedScore,
            claim.DurationSeconds,
            claim.Mistakes,
            userId: null,
            displayName: nick,
            session: HttpContext.Session,
            ct);

        if (!result.Success)
        {
            return BadRequest(new { success = false, message = result.Message });
        }

        var leaderboard = await _scoreService.GetGameLeaderboardAsync("sudoku", "all", User, HttpContext.Session, ct);
        return Ok(new
        {
            success = true,
            message = result.Message,
            finalScore = result.FinalScore,
            currentRank = result.CurrentRank,
            earnedTierPoints = result.EarnedTierPoints,
            isPersonalBest = result.IsPersonalBest,
            displayName = result.DisplayName,
            leaderboard
        });
    }

    [HttpGet("api/games/tabu/deck")]
    [EnableRateLimiting("write-policy")]
    public async Task<IActionResult> GetTabooDeck([FromQuery] int count = 60, CancellationToken ct = default)
    {
        var cards = await _tabooService.GetShuffledDeckAsync(Math.Clamp(count, 10, 120), ct);
        return Ok(cards);
    }
}
