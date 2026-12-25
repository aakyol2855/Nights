using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Nights.Security;
using Nights.Services.Interfaces;

namespace Nights.Controllers;

[RequireModule(Permissions.DilKartlari.Show)]
public class FlashcardsController : Controller
{
    private readonly IFlashcardService _flashcardService;

    public FlashcardsController(IFlashcardService flashcardService)
    {
        _flashcardService = flashcardService;
    }

    [HttpGet("/DilKartlari")]
    [HttpGet("/Flashcards")]
    [AllowAnonymous]
    public async Task<IActionResult> Index(int? langId = null, string? lang = null, string? category = null, CancellationToken ct = default)
    {
        var languages = await _flashcardService.GetActiveLanguagesAsync(ct);

        int? selectedLangId = langId;
        if (!selectedLangId.HasValue && !string.IsNullOrWhiteSpace(lang))
        {
            selectedLangId = languages.FirstOrDefault(l => l.Code.Equals(lang.Trim(), StringComparison.OrdinalIgnoreCase))?.Id;
        }
        if (!selectedLangId.HasValue && languages.Count > 0)
        {
            selectedLangId = languages[0].Id;
        }

        var userId = User.Identity?.IsAuthenticated == true ? User.FindFirstValue(ClaimTypes.NameIdentifier) : null;
        var deck = await _flashcardService.GetStudyDeckAsync(selectedLangId, category, userId, ct);
        var categories = await _flashcardService.GetCategoriesAsync(selectedLangId, ct);

        ViewBag.Languages = languages;
        ViewBag.SelectedLanguageId = selectedLangId;
        ViewBag.Categories = categories;
        ViewBag.SelectedCategory = category;
        ViewBag.IsAuthenticated = User.Identity?.IsAuthenticated == true;

        ViewData["Title"] = "Dil Öğrenme Kartları";
        ViewData["OgTitle"] = "Dil Kartları (İngilizce & Fransızca) — DİVAN";
        ViewData["OgDescription"] = "İngilizce, Fransızca ve yeni diller için interaktif çevirmeli kelime kartları ve aralıklı tekrar sistemi.";

        return View(deck);
    }

    [HttpPost("/Flashcards/Progress")]
    [Authorize(Policy = Permissions.DilKartlari.Show)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RecordProgress([FromForm] int flashcardId, [FromForm] string status, CancellationToken ct = default)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(userId))
            return Unauthorized(new { success = false, message = "Geçersiz oturum." });

        var (success, message, normalizedStatus, nextReview) = await _flashcardService.RecordProgressAsync(userId, flashcardId, status, ct);
        if (!success)
            return BadRequest(new { success = false, message });

        return Json(new { success, message, status = normalizedStatus, nextReviewUtc = nextReview });
    }
}
