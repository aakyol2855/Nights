using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Nights.Hubs;
using Nights.Services.Games;
using static Nights.Infrastructure.Ui;

namespace Nights.Controllers.Api;

[ApiController]
[Route("api/games")]
public class GamesApiController : ControllerBase
{
    private readonly IGameScoreService _scoreService;
    private readonly IGameRegistryService _registry;

    public GamesApiController(IGameScoreService scoreService, IGameRegistryService registry)
    {
        _scoreService = scoreService;
        _registry = registry;
    }

    [HttpGet]
    public IActionResult GetGames()
    {
        var games = _registry.GetActiveGames().Select(g => new
        {
            g.Slug,
            g.Title,
            g.Category,
            g.DefaultTop1Points
        });

        return Ok(new { success = true, games });
    }

    [HttpGet("{slug}/leaderboard")]
    public async Task<IActionResult> GetLeaderboard(
        string slug,
        [FromQuery] string? difficulty,
        CancellationToken ct)
    {
        var module = _registry.GetBySlug(slug);
        if (module == null)
        {
            return NotFound(new { success = false, message = T("Oyun bulunamadı.", "Game not found.") });
        }

        var entries = await _scoreService.GetGameLeaderboardAsync(module.Slug, difficulty, User, HttpContext.Session, ct);
        return Ok(new
        {
            success = true,
            gameSlug = module.Slug,
            difficulty = string.IsNullOrWhiteSpace(difficulty) ? "all" : difficulty,
            entries
        });
    }

    [HttpGet("{slug}/rooms")]
    public IActionResult GetRooms(string slug, [FromServices] GameRoomHub hub)
    {
        Response.Headers.CacheControl = "no-store";
        return Ok(new { rooms = hub.List(slug) });
    }

    /// <summary>Oyunhane'de gösterilen, katılınabilir herkese açık odalar. Oda kodu içermez.</summary>
    [HttpGet("open-rooms")]
    public IActionResult GetOpenRooms([FromServices] OpenChallengeBoard challenges, [FromServices] ISudokuArenaService arena)
    {
        Response.Headers.CacheControl = "no-store";
        return Ok(new
        {
            tabu = TabooHub.ListOpenRooms(),
            vampirKoylu = VampireHub.ListOpenRooms(),
            mubareze = challenges.List(),
            sudokuArena = arena.GetPublicLobbyRooms().Select(r => new OpenRoom(r.Id, r.HostName, r.PlayerCount, r.MaxPlayers))
        });
    }

    public sealed record NickDto(string? Nick);

    /// <summary>Misafir rumuzunu, skor gönderilmeden önce denetler.</summary>
    [HttpPost("guest-nick")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("write-policy")]
    public async Task<IActionResult> CheckGuestNick([FromBody] NickDto body, [FromServices] GuestNickService nicks, CancellationToken ct)
    {
        var error = await nicks.ValidateAsync(body.Nick, ct);
        return Ok(new { ok = error == null, message = error });
    }

    public sealed record ProgressDto(int Rev, JsonElement Data);

    /// <summary>Giriş yapmış oyuncunun bu oyundaki ilerlemesi; henüz yoksa data null.</summary>
    [HttpGet("{slug}/progress")]
    [EnableRateLimiting("game-progress-policy")]
    public async Task<IActionResult> GetProgress(string slug, [FromServices] GameProgressService progress, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        if (_registry.GetBySlug(slug) is not { } module) return NotFound();
        if (User.FindFirstValue(ClaimTypes.NameIdentifier) is not { Length: > 0 } userId)
            return StatusCode(StatusCodes.Status401Unauthorized, new { success = false });

        var row = await progress.GetAsync(userId, module.Slug, ct);
        return Ok(new { rev = row?.Revision ?? 0, data = row == null ? (JsonElement?)null : JsonElement.Parse(row.Data) });
    }

    [HttpPut("{slug}/progress")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("game-progress-policy")]
    [RequestSizeLimit(GameProgressService.MaxLength)]
    public async Task<IActionResult> SaveProgress(
        string slug, [FromBody] ProgressDto body, [FromServices] GameProgressService progress, CancellationToken ct)
    {
        if (_registry.GetBySlug(slug) is not { } module) return NotFound();
        if (User.FindFirstValue(ClaimTypes.NameIdentifier) is not { Length: > 0 } userId)
            return StatusCode(StatusCodes.Status401Unauthorized, new { success = false });
        if (body.Data.ValueKind != JsonValueKind.Object) return BadRequest(new { success = false });

        var rev = await progress.SaveAsync(userId, module.Slug, body.Rev, body.Data.GetRawText(), ct);
        return rev == null ? Conflict(new { success = false }) : Ok(new { rev });
    }

    [HttpGet("top-tier")]
    public async Task<IActionResult> GetGlobalTopTier(CancellationToken ct)
    {
        var rawEntries = await _scoreService.GetGlobalTopTierListAsync(User, HttpContext.Session, ct);
        var entries = rawEntries.Select(e => new
        {
            rank = e.Rank,
            displayName = e.PlayerDisplayName,
            level = e.TierTitle,
            score = e.TotalTierPoints,
            gamesPlayed = e.GamesRankedCount,
            isGuest = e.IsGuestSession
        });

        return Ok(new
        {
            success = true,
            entries
        });
    }

    [HttpPost("{slug}/score")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("game-score-policy")]
    public async Task<IActionResult> SubmitScore(
        string slug,
        [FromBody] GameScoreSubmissionDto submission,
        CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            return BadRequest(new { success = false, message = T("Geçersiz skor verisi.", "Invalid score data.") });
        }

        var result = await _scoreService.SubmitScoreAsync(slug, submission, User, HttpContext.Session, ct);
        if (!result.Success)
        {
            return BadRequest(result);
        }

        var updatedBoard = await _scoreService.GetGameLeaderboardAsync(slug, submission.Difficulty, User, HttpContext.Session, ct);
        return Ok(new
        {
            result.Success,
            result.Message,
            result.FinalScore,
            result.CurrentRank,
            result.EarnedTierPoints,
            result.IsPersonalBest,
            result.IsSavedPermanently,
            result.IsGuestSession,
            result.DisplayName,
            leaderboard = updatedBoard
        });
    }
}
