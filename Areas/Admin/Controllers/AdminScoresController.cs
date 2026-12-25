using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Nights.Data;
using Nights.Models.Entities;
using Nights.Security;
using Nights.Services.Games;

namespace Nights.Areas.Admin.Controllers;

/// <summary>Şüpheli ya da hatalı skorların liderlik tablosundan kaldırılması.</summary>
[Area("Admin")]
[Authorize(Policy = Permissions.Admin.Access)]
[Authorize(Policy = Permissions.Oyunhane.Manage)]
public class AdminScoresController(ApplicationDbContext db, IGameScoreService scores) : Controller
{
    private const int PageSize = 40;

    public sealed record ScoresViewModel(
        IReadOnlyList<GameScore> Scores, IReadOnlyList<string> Games, string? Game, string? Player, bool Removed, int Page, int TotalPages);

    [HttpGet]
    public async Task<IActionResult> Index(string? game, string? player, bool removed = false, int page = 1, CancellationToken ct = default)
    {
        var all = db.GameScores.IgnoreQueryFilters().AsNoTracking();
        var query = all.Where(s => s.IsDeleted == removed);
        if (!string.IsNullOrWhiteSpace(game)) query = query.Where(s => s.GameSlug == game);
        if (!string.IsNullOrWhiteSpace(player)) query = query.Where(s => s.PlayerDisplayName.Contains(player.Trim()));

        var pages = Math.Max(1, (int)Math.Ceiling(await query.CountAsync(ct) / (double)PageSize));
        page = Math.Clamp(page, 1, pages);
        var list = await query.OrderByDescending(s => s.AchievedAtUtc).ThenByDescending(s => s.Id)
            .Skip((page - 1) * PageSize).Take(PageSize).ToListAsync(ct);
        var games = await all.Select(s => s.GameSlug).Distinct().OrderBy(s => s).ToListAsync(ct);
        return View(new ScoresViewModel(list, games, game, player, removed, page, pages));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SetRemoved(int id, bool removed, CancellationToken ct)
    {
        var ok = await scores.SetScoreRemovedAsync(id, removed, User.Identity?.Name ?? "Admin", ct);
        TempData[ok ? "SuccessMessage" : "ErrorMessage"] =
            !ok ? "Skor bulunamadı." : removed ? "Skor liderlik tablosundan kaldırıldı." : "Skor geri alındı.";
        return RedirectToAction(nameof(Index), new { removed = !removed });
    }
}
