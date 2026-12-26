using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Nights.Infrastructure.Security;
using Nights.Security;
using Nights.Services.Interfaces;

namespace Nights.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Policy = Permissions.Admin.Access)]
[Authorize(Policy = Permissions.DilKartlari.Manage)]
public class AdminFlashcardsController : Controller
{
    private readonly IFlashcardService _flashcardService;

    public AdminFlashcardsController(IFlashcardService flashcardService)
    {
        _flashcardService = flashcardService;
    }

    [HttpGet]
    public async Task<IActionResult> Index(int? langId = null, CancellationToken ct = default)
    {
        ViewBag.Languages = await _flashcardService.GetAllLanguagesAsync(ct);
        ViewBag.SelectedLangId = langId;
        var cards = await _flashcardService.GetAllForAdminAsync(langId, ct);
        return View(cards);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateLanguage(string code, string name, string flagIcon, CancellationToken ct)
    {
        var (ok, msg) = await _flashcardService.CreateLanguageAsync(code, name, flagIcon, User.Identity?.Name ?? "Admin", ct);
        TempData[ok ? "AdminSuccess" : "AdminError"] = msg;
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleLanguage(int id, CancellationToken ct)
    {
        var (ok, msg) = await _flashcardService.ToggleLanguageAsync(id, User.Identity?.Name ?? "Admin", ct);
        TempData[ok ? "AdminSuccess" : "AdminError"] = msg;
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateCard(
        int languageId, string category, string frontWordOrPhrase, string backMeaning,
        string? exampleSentence, string? pronunciationHint, int difficultyLevel = 1, CancellationToken ct = default)
    {
        var (ok, msg) = await _flashcardService.CreateFlashcardAsync(
            languageId, category, frontWordOrPhrase, backMeaning, exampleSentence, pronunciationHint, difficultyLevel,
            User.Identity?.Name ?? "Admin", ct);
        TempData[ok ? "AdminSuccess" : "AdminError"] = msg;
        return RedirectToAction(nameof(Index), new { langId = languageId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteCard(int id, CancellationToken ct)
    {
        var (ok, msg) = await _flashcardService.DeleteFlashcardAsync(id, User.Identity?.Name ?? "Admin", ct);
        TempData[ok ? "AdminSuccess" : "AdminError"] = msg;
        return RedirectToAction(nameof(Index));
    }
}
