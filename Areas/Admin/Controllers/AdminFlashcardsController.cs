using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Nights.Data;
using Nights.Infrastructure.Security;
using Nights.Security;
using Nights.Services.Implementations;
using Nights.Services.Interfaces;

namespace Nights.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Policy = Permissions.Admin.Access)]
[Authorize(Policy = Permissions.DilKartlari.Manage)]
public class AdminFlashcardsController(IFlashcardService flashcards, LanguageCardPackageService packages, CardPackageUploads uploads, ApplicationDbContext db)
    : CardPackageController(uploads)
{
    private readonly IFlashcardService _flashcardService = flashcards;

    public sealed record PackRow(int Id, string Title, bool IsActive, DateTime? CompletedAtUtc, DateTime CreatedAtUtc, int Cards);

    [HttpGet]
    public async Task<IActionResult> Index(int? langId = null, int? level = null, string? q = null, CancellationToken ct = default)
    {
        ViewBag.Languages = await _flashcardService.GetAllLanguagesAsync(ct);
        ViewBag.Counts = await db.Flashcards.GroupBy(f => f.LanguageId).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count, ct);
        ViewBag.Packs = await db.FlashcardPacks.AsNoTracking().OrderByDescending(p => p.Id)
            .Select(p => new PackRow(p.Id, p.Title, p.IsActive, p.CompletedAtUtc, p.CreatedAtUtc, p.Cards.Count)).ToListAsync(ct);
        ViewBag.SelectedLangId = langId;
        ViewBag.Level = level;
        ViewBag.Search = q;
        var (cards, total) = await _flashcardService.GetForAdminAsync(langId, level, q, ct);
        ViewBag.Total = total;
        return View(cards);
    }

    [HttpPost]
    public Task<IActionResult> Preview(string id, CancellationToken ct) => RunAsync(async () => Json(await packages.PreviewAsync(id, ct)));

    [HttpPost]
    public Task<IActionResult> Apply(string id) => RunAsync(async () => Json(await packages.ApplyAsync(id, User.Identity?.Name ?? "Admin")));

    [HttpPost]
    public async Task<IActionResult> TogglePack(int id, CancellationToken ct)
    {
        await packages.TogglePackAsync(id, ct);
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> DeletePack(int id)
    {
        if (await packages.DeletePackAsync(id, User.Identity?.Name ?? "Admin") is { } title)
            TempData["AdminSuccess"] = $"\"{title}\" paketi silindi.";
        return RedirectToAction(nameof(Index));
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
        string? exampleSentence, string? pronunciationHint, int difficultyLevel = 1, bool isPhrase = false, CancellationToken ct = default)
    {
        var (ok, msg) = await _flashcardService.CreateFlashcardAsync(
            languageId, category, frontWordOrPhrase, backMeaning, exampleSentence, pronunciationHint, difficultyLevel, isPhrase,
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
