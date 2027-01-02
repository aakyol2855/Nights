using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Nights.Services.Games;
using static Nights.Infrastructure.Ui;

namespace Nights.Controllers.Api;

[ApiController]
[Authorize]
[Route("api/games/mubareze/pvp")]
public class MubarezePvpController : ControllerBase
{
    private readonly IMubarezePvpService _pvpService;

    public MubarezePvpController(IMubarezePvpService pvpService)
    {
        _pvpService = pvpService;
    }

    private string? CurrentUserId => User.FindFirstValue(ClaimTypes.NameIdentifier);

    [HttpGet("lobby")]
    public async Task<IActionResult> GetLobby([FromServices] OpenChallengeBoard board, CancellationToken ct)
    {
        var userId = CurrentUserId;
        if (string.IsNullOrEmpty(userId)) return Unauthorized();

        var matches = await _pvpService.GetLobbyAsync(userId, ct);
        return Ok(new { success = true, matches, isOpen = board.Touch(userId), open = board.List().Where(r => r.Host != GameScoreService.SanitizeRegisteredUserName(User.Identity?.Name)) });
    }

    [HttpPost("challenge")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("pvp-move-policy")]
    public async Task<IActionResult> CreateChallenge([FromBody] CreatePvpChallengeRequest request, CancellationToken ct)
    {
        var userId = CurrentUserId;
        if (string.IsNullOrEmpty(userId)) return Unauthorized();

        if (!ModelState.IsValid)
            return BadRequest(new { success = false, message = T("Geçersiz meydan okuma isteği.", "Invalid challenge.") });

        var (success, message, match) = await _pvpService.CreateChallengeAsync(userId, User.Identity?.Name, request, ct);
        if (!success)
            return BadRequest(new { success = false, message });

        return Ok(new { success = true, message, match });
    }

    public sealed class OpenChallengeRequest
    {
        [StringLength(32)] public string? GeographyMode { get; set; }
        [StringLength(32)] public string? PreferredGeography { get; set; }
    }

    /// <summary>Oyuncu rakibini beklerken meydan okuması açık odalar listesinde görünür.</summary>
    [HttpPost("open")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("pvp-move-policy")]
    public IActionResult Open([FromBody] OpenChallengeRequest request, [FromServices] OpenChallengeBoard board)
    {
        var userId = CurrentUserId;
        if (string.IsNullOrEmpty(userId)) return Unauthorized();
        var name = GameScoreService.SanitizeRegisteredUserName(User.Identity?.Name);
        var mine = board.Open(userId, name, request.GeographyMode ?? "FixedPerMatch", request.PreferredGeography);
        return mine == null
            ? BadRequest(new { success = false, message = T("Şu an çok fazla açık meydan okuma var. Biraz sonra tekrar dene.", "There are too many open challenges right now. Please try again shortly.") })
            : Ok(new { success = true });
    }

    [HttpPost("open/close")]
    [ValidateAntiForgeryToken]
    public IActionResult CloseOpen([FromServices] OpenChallengeBoard board)
    {
        var userId = CurrentUserId;
        if (string.IsNullOrEmpty(userId)) return Unauthorized();
        board.Close(userId);
        return Ok(new { success = true });
    }

    [HttpPost("open/{id}/join")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("pvp-move-policy")]
    public async Task<IActionResult> JoinOpen(string id, [FromServices] OpenChallengeBoard board, CancellationToken ct)
    {
        var userId = CurrentUserId;
        if (string.IsNullOrEmpty(userId)) return Unauthorized();
        if (board.Take(id, userId) is not { } challenge)
            return BadRequest(new { success = false, message = T("Bu meydan okuma artık açık değil.", "This challenge is no longer open.") });

        var (success, message, state) = await _pvpService.JoinOpenChallengeAsync(challenge, userId, User.Identity?.Name, ct);
        if (!success) return BadRequest(new { success = false, message });

        board.Close(userId);
        return Ok(new { success = true, message, state });
    }

    [HttpPost("matches/{matchId:int}/accept")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("pvp-move-policy")]
    public async Task<IActionResult> Accept(int matchId, CancellationToken ct)
    {
        var userId = CurrentUserId;
        if (string.IsNullOrEmpty(userId)) return Unauthorized();

        var (success, message, state) = await _pvpService.RespondToChallengeAsync(matchId, userId, true, ct);
        if (!success)
            return BadRequest(new { success = false, message });

        return Ok(new { success = true, message, state });
    }

    [HttpPost("matches/{matchId:int}/decline")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("pvp-move-policy")]
    public async Task<IActionResult> Decline(int matchId, CancellationToken ct)
    {
        var userId = CurrentUserId;
        if (string.IsNullOrEmpty(userId)) return Unauthorized();

        var (success, message, _) = await _pvpService.RespondToChallengeAsync(matchId, userId, false, ct);
        if (!success)
            return BadRequest(new { success = false, message });

        return Ok(new { success = true, message });
    }

    [HttpPost("join-by-code")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("pvp-move-policy")]
    public async Task<IActionResult> JoinByCode([FromBody] JoinPvpByCodeRequest request, CancellationToken ct)
    {
        var userId = CurrentUserId;
        if (string.IsNullOrEmpty(userId)) return Unauthorized();

        if (!ModelState.IsValid)
            return BadRequest(new { success = false, message = T("Geçersiz davet kodu.", "Invalid invite code.") });

        var (success, message, state) = await _pvpService.JoinByCodeAsync(request.MatchCode, userId, ct);
        if (!success)
            return BadRequest(new { success = false, message });

        return Ok(new { success = true, message, state });
    }

    [HttpPost("matches/{matchId:int}/cancel")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("pvp-move-policy")]
    public async Task<IActionResult> Cancel(int matchId, CancellationToken ct)
    {
        var userId = CurrentUserId;
        if (string.IsNullOrEmpty(userId)) return Unauthorized();

        var (success, message) = await _pvpService.CancelChallengeAsync(matchId, userId, ct);
        if (!success)
            return BadRequest(new { success = false, message });

        return Ok(new { success = true, message });
    }

    [HttpGet("matches/{matchId:int}")]
    public async Task<IActionResult> GetMatchState(int matchId, CancellationToken ct)
    {
        var userId = CurrentUserId;
        if (string.IsNullOrEmpty(userId)) return Unauthorized();

        var (success, message, state) = await _pvpService.GetMatchStateAsync(matchId, userId, ct);
        if (!success)
            return NotFound(new { success = false, message });

        return Ok(new { success = true, state });
    }

    [HttpPost("matches/{matchId:int}/move")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("pvp-move-policy")]
    public async Task<IActionResult> SubmitMove(int matchId, [FromBody] SubmitPvpMoveRequest request, CancellationToken ct)
    {
        var userId = CurrentUserId;
        if (string.IsNullOrEmpty(userId)) return Unauthorized();

        if (!ModelState.IsValid)
            return BadRequest(new { success = false, message = T("Geçersiz hamle verisi.", "Invalid move.") });

        var (success, message, state) = await _pvpService.SubmitMoveAsync(matchId, userId, request, ct);
        if (!success)
            return BadRequest(new { success = false, message, state });

        return Ok(new { success = true, message, state });
    }
}
