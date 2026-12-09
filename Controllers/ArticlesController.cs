using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Nights.Security;
using Nights.Services.Interfaces;

namespace Nights.Controllers;

[AllowAnonymous]
public class ArticlesController : Controller
{
    private readonly IArticleNoteService _articleService;
    private readonly INoteService _noteService;
    private readonly IImageService _imageService;

    public ArticlesController(IArticleNoteService articleService, INoteService noteService, IImageService imageService)
    {
        _articleService = articleService;
        _noteService = noteService;
        _imageService = imageService;
    }

    [HttpGet("/yazilar")]
    [HttpGet("/Articles")]
    public async Task<IActionResult> Index(string? category = null, string? tag = null, string? q = null, CancellationToken ct = default)
    {
        var articles = await _articleService.GetPublishedArticlesAsync(category, tag, q, ct);
        var categories = await _articleService.GetPublishedCategoriesAsync(ct);
        var tags = await _articleService.GetPublishedTagsAsync(ct);

        ViewBag.Categories = categories;
        ViewBag.Tags = tags;
        ViewBag.ActiveCategory = category;
        ViewBag.ActiveTag = tag;
        ViewBag.SearchQuery = q;

        ViewData["Title"] = "Notlar & Yazılar";
        ViewData["OgTitle"] = "Notlar & Yazılar (Okuma Köşesi) — DİVAN";
        ViewData["OgDescription"] = "Dini, ahlaki ve hikmetli notlar, derlemeler ve sade okuma köşesi.";

        return View(articles);
    }

    [HttpGet("/yazilar/{slug}")]
    public async Task<IActionResult> Detail(string slug, CancellationToken ct = default)
    {
        var article = await _articleService.GetPublishedBySlugAsync(slug, ct);
        if (article == null) return NotFound();

        ViewBag.RenderedHtml = _articleService.RenderSafeMarkdownHtml(article.ContentMarkdown);
        ViewBag.ReadingMinutes = _articleService.EstimateReadingMinutes(article.ContentMarkdown);
        ViewBag.ParsedTags = string.IsNullOrWhiteSpace(article.Tags)
            ? Array.Empty<string>()
            : article.Tags.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        ViewBag.NoteComments = await _noteService.GetApprovedCommentsForArticleAsync(article.Id, ct);

        // Aynı kategoriden veya en güncel 3 diğer herkese açık yazı (iç linkleme)
        var allPublished = await _articleService.GetPublishedArticlesAsync(ct: ct);
        ViewBag.RelatedArticles = allPublished
            .Where(a => a.Id != article.Id)
            .OrderByDescending(a => string.Equals(a.Category, article.Category, StringComparison.OrdinalIgnoreCase))
            .ThenByDescending(a => a.CreatedAtUtc)
            .Take(3)
            .ToList();

        var rawSummary = !string.IsNullOrWhiteSpace(article.Summary) ? article.Summary : article.ContentMarkdown;
        var cleanDesc = string.Join(" ", (rawSummary ?? string.Empty)
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (cleanDesc.Length > 155)
            cleanDesc = cleanDesc[..152].TrimEnd() + "...";

        ViewData["Title"] = article.Title;
        ViewData["MetaDescription"] = cleanDesc;
        ViewData["OgTitle"] = $"{article.Title} — DİVAN Sohbetler";
        ViewData["OgDescription"] = cleanDesc;
        ViewData["OgType"] = "article";
        if (!string.IsNullOrWhiteSpace(article.OptionalScanImagePath))
        {
            ViewData["OgImage"] = Url.Action("ScanImage", "Articles", new { f = article.OptionalScanImagePath });
        }

        return View(article);
    }

    [HttpGet("/yazilar/gorsel")]
    [ResponseCache(Duration = 604800, Location = ResponseCacheLocation.Client)]
    public async Task<IActionResult> ScanImage(string f, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(f)) return NotFound();

        if (User.Identity?.IsAuthenticated == true && !Permissions.HasPermission(User, Permissions.Sohbetler.Show))
            return Forbid();

        var canManage = User.Identity?.IsAuthenticated == true &&
                        Permissions.HasPermission(User, Permissions.Sohbetler.Moderate);
        if (!canManage && !await _articleService.IsPublishedScanImageAccessibleAsync(f, ct))
            return NotFound();

        var image = _imageService.GetImageStream(f, isPending: false);
        if (image == null) return NotFound();
        return File(image.Value.fileBytes, image.Value.contentType);
    }
}
