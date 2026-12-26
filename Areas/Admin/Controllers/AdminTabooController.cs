using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Nights.Infrastructure.Security;
using Nights.Security;
using Nights.Services.Interfaces;

namespace Nights.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Policy = Permissions.Admin.Access)]
[Authorize(Policy = Permissions.Oyunhane.Manage)]
public class AdminTabooController : Controller
{
    private readonly ITabooService _tabooService;

    public AdminTabooController(ITabooService tabooService)
    {
        _tabooService = tabooService;
    }

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var cards = await _tabooService.GetAllForAdminAsync(ct);
        ViewData["Title"] = "Tabu Kart Yönetimi";
        return View(cards);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(
        [FromForm] string word,
        [FromForm] string f1,
        [FromForm] string f2,
        [FromForm] string f3,
        [FromForm] string f4,
        [FromForm] string f5,
        [FromForm] string category,
        CancellationToken ct)
    {
        var actor = User.Identity?.Name ?? "Admin";
        var (success, message) = await _tabooService.CreateCardAsync(word, f1, f2, f3, f4, f5, category, actor, ct);
        TempData[success ? "SuccessMessage" : "ErrorMessage"] = message;
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete([FromForm] int id, CancellationToken ct)
    {
        var actor = User.Identity?.Name ?? "Admin";
        var (success, message) = await _tabooService.DeleteCardAsync(id, actor, ct);
        TempData[success ? "SuccessMessage" : "ErrorMessage"] = message;
        return RedirectToAction(nameof(Index));
    }
}
