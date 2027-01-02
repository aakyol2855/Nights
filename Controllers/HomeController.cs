using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Nights.Models;
using Nights.Services.Interfaces;

namespace Nights.Controllers;

public class HomeController : Controller
{
    private readonly INoteService _noteService;
    private readonly IFlashcardService _flashcardService;
    private readonly IArticleNoteService _articleNoteService;
    private readonly IDailyPuzzleService _dailyPuzzleService;
    private readonly ILogger<HomeController> _logger;

    public HomeController(
        INoteService noteService,
        IFlashcardService flashcardService,
        IArticleNoteService articleNoteService,
        IDailyPuzzleService dailyPuzzleService,
        ILogger<HomeController> logger)
    {
        _noteService = noteService;
        _flashcardService = flashcardService;
        _articleNoteService = articleNoteService;
        _dailyPuzzleService = dailyPuzzleService;
        _logger = logger;
    }

    public sealed record RecentPost(string Title, string Summary, string Url, DateTime DateUtc, bool IsArticle);

    private static string Shorten(string text) => text.Length > 140 ? text[..137].TrimEnd() + "…" : text;

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var (notes, _, _) = await _noteService.GetNotesPagedAsync(1, 3, includeHalfPrivate: false);

        var articles = await _articleNoteService.GetLatestAsync(4, ct);
        ViewBag.RecentPosts = notes
            .Select(n => new RecentPost(n.Title, Shorten(n.Content), $"/Notes/Detail/{n.Id}", n.CreatedAt, false))
            .Concat(articles.Select(a => new RecentPost(a.Title, Shorten(a.Summary), $"/yazilar/{a.Slug}", a.CreatedAtUtc, true)))
            .OrderByDescending(p => p.DateUtc)
            .Take(4)
            .ToList();
        ViewBag.DailyPhrases = await _flashcardService.GetDailyPhrasesAsync(ct);
        ViewBag.DailyArticle = await _articleNoteService.GetDailyFeaturedAsync(ct);
        ViewBag.DailyPuzzle = await _dailyPuzzleService.GetTodayPuzzleAsync(ct);

        return View();
    }

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        _logger.LogError("[HomeController] Hata sayfası gösteriliyor. TraceId: {TraceId}", Activity.Current?.Id ?? HttpContext.TraceIdentifier);
        return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }
}
