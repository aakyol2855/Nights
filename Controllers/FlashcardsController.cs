using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Nights.Models.Entities;
using Nights.Security;
using Nights.Services.Implementations;
using Nights.Services.Interfaces;
using static Nights.Infrastructure.Ui;

namespace Nights.Controllers;

[RequireModule(Permissions.DilKartlari.Show)]
public class FlashcardsController(IFlashcardService flashcards, LanguageLevelService levels, LanguageTestService tests) : Controller
{
    private readonly IFlashcardService _flashcardService = flashcards;

    /// <param name="Level">Üyenin seviyesi; 0 ise henüz seçmedi ya da misafir</param>
    /// <param name="Viewing">Kartları gösterilen seviye; 0 ise önce seviye seçilecek</param>
    /// <param name="Reach">Sınavsız bakabildiği en yüksek seviye</param>
    public sealed record PageModel(IReadOnlyList<Language> Languages, Language? Selected, bool IsMember, int Level, int Viewing, int Reach,
        IReadOnlyDictionary<int, int> Counts, bool HasExam, IReadOnlyList<FlashcardStudyItemDto> Deck, IReadOnlyList<string> Categories, string? Category, string? Kind);
    public sealed record TestPage(Language Language, int Level, IReadOnlyList<UserLanguageTest> History, LanguageTestService.Test? Test, LanguageTestService.Result? Result);
    public sealed record ExamPage(Language Language, int From, LanguageLevelService.Exam? Exam, LanguageLevelService.Result? Result);

    private string? UserId => User.Identity?.IsAuthenticated == true ? User.FindFirstValue(ClaimTypes.NameIdentifier) : null;

    [HttpGet("/dil-kartlari")]
    [AllowAnonymous]
    public async Task<IActionResult> Index(int? langId = null, string? lang = null, int level = 0, string? category = null, string? kind = null, CancellationToken ct = default)
    {
        var languages = await _flashcardService.GetActiveLanguagesAsync(ct);
        var mine = UserId == null ? [] : await levels.GetLevelsAsync(UserId, ct);

        // Dil seçilmediyse üyenin en son çalıştığı dil açılır
        var selected = languages.FirstOrDefault(l => l.Id == langId)
            ?? languages.FirstOrDefault(l => l.Code.Equals(lang?.Trim(), StringComparison.OrdinalIgnoreCase))
            ?? mine.Select(m => languages.FirstOrDefault(l => l.Id == m.LanguageId)).FirstOrDefault(l => l != null)
            ?? languages.FirstOrDefault();

        ViewData["OgTitle"] = T("Dil Kartları (İngilizce & Fransızca) — DİVAN", "Flashcards (English & French) — DİVAN");
        ViewData["OgDescription"] = T("Seviyene göre İngilizce ve Fransızca kelime ve kalıp kartları, aralıklı tekrar ve seviye sınavı.", "English and French word and phrase cards for your level, with spaced repetition and level exams.");
        if (selected == null) return View(new PageModel(languages, null, UserId != null, 0, 0, 0, new Dictionary<int, int>(), false, [], [], null, null));

        var counts = await levels.GetCountsAsync(selected.Id, ct);
        var row = mine.FirstOrDefault(m => m.LanguageId == selected.Id);
        // Misafirin seviyesi saklanmaz, her seviyeye bakabilir
        var reach = UserId == null ? LanguageLevelService.Highest : row == null ? 0 : Math.Max(row.Level, row.ProvenLevel);
        var viewing = level >= 1 && level <= reach ? level : row?.Level ?? 0;
        if (kind == "zor") category = null;
        if (kind is not ("kelime" or "kalip") && (kind != "zor" || UserId == null)) kind = null;
        var deck = viewing == 0 ? [] : await _flashcardService.GetStudyDeckAsync(selected.Id, viewing, category, kind is "kelime" or "kalip" ? kind == "kalip" : null, UserId, kind == "zor", ct);

        return View(new PageModel(languages, selected, UserId != null, row?.Level ?? 0, viewing, reach, counts,
            row != null && row.ProvenLevel <= row.Level && LanguageLevelService.HasExam(counts, row.Level),
            deck,
            viewing == 0 ? [] : await _flashcardService.GetCategoriesAsync(selected.Id, viewing, ct), category, kind));
    }

    [HttpPost("/dil-kartlari/seviye")]
    [Authorize(Policy = Permissions.DilKartlari.Show)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SetLevel(int langId, int level, CancellationToken ct)
    {
        if (await levels.SetLevelAsync(UserId!, langId, level, ct))
            TempData["SuccessMessage"] = T($"Seviyen {LanguageLevelService.Name(level)} olarak kaydedildi.", $"Your level is saved as {LanguageLevelService.Name(level)}.");
        else
            TempData["ErrorMessage"] = T("Üst seviyeye geçmek için önce sınavı geçmelisin.", "You need to pass the exam to move up.");
        return RedirectToAction(nameof(Index), new { langId });
    }

    [HttpGet("/dil-kartlari/sinav")]
    [Authorize(Policy = Permissions.DilKartlari.Show)]
    public async Task<IActionResult> Exam(int langId, CancellationToken ct)
    {
        var (language, level) = await GetExamLanguageAsync(langId, ct);
        return language == null ? RedirectToAction(nameof(Index), new { langId }) : View(new ExamPage(language, level, null, null));
    }

    [HttpPost("/dil-kartlari/sinav")]
    [Authorize(Policy = Permissions.DilKartlari.Show)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> StartExam(int langId, CancellationToken ct)
    {
        var (language, level) = await GetExamLanguageAsync(langId, ct);
        var exam = language == null ? null : await levels.StartExamAsync(UserId!, langId, ct);
        return exam == null ? RedirectToAction(nameof(Index), new { langId }) : View("Exam", new ExamPage(language!, level, exam, null));
    }

    // Sonuç sayfasında dil değiştirilirse ya da adres yeniden açılırsa
    [HttpGet("/dil-kartlari/sinav/sonuc")]
    public IActionResult ExamResult() => RedirectToAction(nameof(Index));

    [HttpPost("/dil-kartlari/sinav/sonuc")]
    [Authorize(Policy = Permissions.DilKartlari.Show)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> FinishExam(int langId, string examId, Dictionary<int, int>? answers, CancellationToken ct)
    {
        var language = (await _flashcardService.GetActiveLanguagesAsync(ct)).FirstOrDefault(l => l.Id == langId);
        var given = Enumerable.Range(0, LanguageLevelService.QuestionCount).Select(i => answers != null && answers.TryGetValue(i, out var a) ? a : -1).ToList();
        var result = language == null ? null : await levels.FinishExamAsync(UserId!, examId ?? "", given, ct);
        if (result != null) return View("Exam", new ExamPage(language!, result.Level - 1, null, result));
        TempData["ErrorMessage"] = T("Bu sınavın süresi dolmuş ya da zaten değerlendirilmiş. Yeniden başlayabilirsin.", "This exam has expired or was already graded. You can start again.");
        return RedirectToAction(nameof(Index), new { langId });
    }

    private async Task<(Language? Language, int Level)> GetExamLanguageAsync(int langId, CancellationToken ct)
    {
        var language = (await _flashcardService.GetActiveLanguagesAsync(ct)).FirstOrDefault(l => l.Id == langId);
        var level = (await levels.GetLevelsAsync(UserId!, ct)).FirstOrDefault(m => m.LanguageId == langId)?.Level ?? 0;
        return language != null && level > 0 && LanguageLevelService.HasExam(await levels.GetCountsAsync(langId, ct), level) ? (language, level) : (null, 0);
    }

    // ---------------------------------------------------------------- kendimi dene

    [HttpGet("/dil-kartlari/test")]
    [Authorize(Policy = Permissions.DilKartlari.Show)]
    public async Task<IActionResult> Test(int langId, CancellationToken ct)
    {
        var (language, level) = await GetTestLanguageAsync(langId, ct);
        return language == null ? NoTest(langId) : View(new TestPage(language, level, await tests.GetHistoryAsync(UserId!, langId, ct), null, null));
    }

    [HttpPost("/dil-kartlari/test")]
    [Authorize(Policy = Permissions.DilKartlari.Show)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> StartTest(int langId, CancellationToken ct)
    {
        var (language, level) = await GetTestLanguageAsync(langId, ct);
        return language == null ? NoTest(langId) : View("Test", new TestPage(language, level, [], await tests.StartAsync(UserId!, langId, level, ct), null));
    }

    [HttpGet("/dil-kartlari/test/sonuc")]
    public IActionResult TestResult() => RedirectToAction(nameof(Index));

    [HttpPost("/dil-kartlari/test/sonuc")]
    [Authorize(Policy = Permissions.DilKartlari.Show)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> FinishTest(int langId, string testId, Dictionary<int, string?>? answers, CancellationToken ct)
    {
        var language = (await _flashcardService.GetActiveLanguagesAsync(ct)).FirstOrDefault(l => l.Id == langId);
        var result = language == null ? null : await tests.FinishAsync(UserId!, langId, testId ?? "", answers ?? [], ct);
        if (result != null) return View("Test", new TestPage(language!, result.Level, [], null, result));
        TempData["ErrorMessage"] = T("Test değerlendirilemedi: hiç cevap vermemiş olabilirsin ya da süresi dolmuş. Yeniden başlayabilirsin.", "The test could not be graded: you may not have answered anything, or it has expired. You can start again.");
        return RedirectToAction(nameof(Test), new { langId });
    }

    [HttpPost("/dil-kartlari/test/dogru-say")]
    [Authorize(Policy = Permissions.DilKartlari.Show)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AcceptAnswer([FromForm] int flashcardId, CancellationToken ct) =>
        Json(new { success = await tests.AcceptAsync(UserId!, flashcardId, ct) });

    /// <summary>Kartın altına yazılan cevabı kontrol eder; kaydetmez, misafir de kullanabilir.</summary>
    [HttpPost("/dil-kartlari/cevap")]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CheckAnswer([FromForm] int flashcardId, [FromForm] string? answer, [FromForm] bool reverse, CancellationToken ct) =>
        await tests.CheckAsync(flashcardId, answer, reverse, ct) is { } verdict
            ? Json(new { verdict = verdict.ToString() })
            : NotFound();

    private RedirectToActionResult NoTest(int langId)
    {
        TempData["ErrorMessage"] = T("Test için önce bu dilde seviyeni seç.", "Choose your level in this language first.");
        return RedirectToAction(nameof(Index), new { langId });
    }

    private async Task<(Language? Language, int Level)> GetTestLanguageAsync(int langId, CancellationToken ct)
    {
        var language = (await _flashcardService.GetActiveLanguagesAsync(ct)).FirstOrDefault(l => l.Id == langId);
        var level = (await levels.GetLevelsAsync(UserId!, ct)).FirstOrDefault(m => m.LanguageId == langId)?.Level ?? 0;
        return language != null && level > 0 && LanguageTestService.CanTest(await levels.GetCountsAsync(langId, ct), level) ? (language, level) : (null, 0);
    }

    [HttpPost("/Flashcards/Progress")]
    [Authorize(Policy = Permissions.DilKartlari.Show)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RecordProgress([FromForm] int flashcardId, [FromForm] string status, CancellationToken ct = default)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(userId))
            return Unauthorized(new { success = false, message = T("Geçersiz oturum.", "Invalid session.") });

        var (success, message, normalizedStatus, nextReview) = await _flashcardService.RecordProgressAsync(userId, flashcardId, status, ct);
        if (!success)
            return BadRequest(new { success = false, message });

        return Json(new { success, message, status = normalizedStatus, nextReviewUtc = nextReview });
    }
}
