using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Nights.Infrastructure.Security;
using Nights.Security;
using Nights.Services.Interfaces;

namespace Nights.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Policy = Permissions.Admin.Access)]
[Authorize(Policy = Permissions.Oyunhane.Manage)]
public class AdminPuzzlesController : Controller
{
    private readonly IDailyPuzzleService _puzzleService;

    public AdminPuzzlesController(IDailyPuzzleService puzzleService)
    {
        _puzzleService = puzzleService;
    }

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct = default)
    {
        ViewBag.CardCatalog = _puzzleService.GetCardCatalog();
        var puzzles = await _puzzleService.GetAllForAdminAsync(ct);
        return View(puzzles);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(
        string title, string description, DateTime? puzzleDate, int? enemyPower,
        string card1, string card2, string card3, string card4, string? hint, CancellationToken ct = default)
    {
        var keys = new[] { card1, card2, card3, card4 };
        var (ok, msg) = await _puzzleService.CreatePuzzleFromCardKeysAsync(
            title, description, puzzleDate, enemyPower, keys, hint, User.Identity?.Name ?? "Admin", ct);
        TempData[ok ? "AdminSuccess" : "AdminError"] = msg;
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Toggle(int id, CancellationToken ct)
    {
        var (ok, msg) = await _puzzleService.ToggleActiveAsync(id, User.Identity?.Name ?? "Admin", ct);
        TempData[ok ? "AdminSuccess" : "AdminError"] = msg;
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        var (ok, msg) = await _puzzleService.DeletePuzzleAsync(id, User.Identity?.Name ?? "Admin", ct);
        TempData[ok ? "AdminSuccess" : "AdminError"] = msg;
        return RedirectToAction(nameof(Index));
    }
}
