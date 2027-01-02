using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Nights.Security;
using Nights.Services.Implementations;
using Nights.Services.Interfaces;
using static Nights.Infrastructure.Ui;

namespace Nights.Controllers;

[AllowAnonymous]
[RequireModule(Permissions.Sohbetler.Show)]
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

        ViewData["Title"] = T("Yazılar", "Articles");
        ViewData["OgTitle"] = T("Yazılar — DİVAN", "Articles — DİVAN");
        ViewData["OgDescription"] = T("Dini, ahlaki ve hikmetli yazılar, derlemeler ve sade okuma köşesi.", "Religious, moral and reflective writing and a quiet reading corner.");

        return View(articles);
    }

    [HttpGet("/yazilar/{slug}")]
    public async Task<IActionResult> Detail(string slug, [FromServices] HelpfulVoteService votes, CancellationToken ct = default)
    {
        var article = await _articleService.GetPublishedBySlugAsync(
            slug, includeDrafts: Permissions.HasPermission(User, Permissions.Sohbetler.Moderate), ct);
        if (article == null) return NotFound();

        var (helpfulCount, helpfulMine) = await votes.GetAsync(article.Id, HttpContext, ct);
        ViewBag.HelpfulCount = helpfulCount;
        ViewBag.HelpfulMine = helpfulMine;
        ViewBag.RenderedHtml = _articleService.RenderSafeMarkdownHtml(article.ContentMarkdown);
        ViewBag.ReadingMinutes = _articleService.EstimateReadingMinutes(article.ContentMarkdown);
        ViewBag.ParsedTags = string.IsNullOrWhiteSpace(article.Tags)
            ? Array.Empty<string>()
            : article.Tags.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        ViewBag.NoteComments = await _noteService.GetApprovedCommentsForArticleAsync(article.Id, ct);

        // Aynı kategoriden veya en güncel 3 diğer herkese açık yazı (iç linkleme)
        ViewBag.RelatedArticles = await _articleService.GetRelatedAsync(article, 3, ct);

        var rawSummary = !string.IsNullOrWhiteSpace(article.Summary) ? article.Summary : article.ContentMarkdown;
        var cleanDesc = string.Join(" ", (rawSummary ?? string.Empty)
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (cleanDesc.Length > 155)
            cleanDesc = cleanDesc[..152].TrimEnd() + "...";

        ViewData["Title"] = article.Title;
        ViewData["MetaDescription"] = cleanDesc;
        ViewData["OgTitle"] = $"{article.Title} — DİVAN";
        ViewData["OgDescription"] = cleanDesc;
        ViewData["OgType"] = "article";
        if (!string.IsNullOrWhiteSpace(article.OptionalScanImagePath))
        {
            ViewData["OgImage"] = Url.Action("ScanImage", "Articles", new { f = article.OptionalScanImagePath });
        }

        return View(article);
    }

    [HttpPost("/yazilar/{id:int}/faydali")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("write-policy")]
    public async Task<IActionResult> Helpful(int id, [FromServices] HelpfulVoteService votes, CancellationToken ct = default)
    {
        if (await votes.ToggleAsync(id, HttpContext, ct) is not { } result)
            return BadRequest(new { success = false, message = T("Oyun şu an kaydedilemedi.", "Your vote could not be saved right now.") });
        return Json(new { success = true, count = result.Count, mine = result.Mine });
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

        var image = _imageService.GetImageFile(f, isPending: false);
        if (image == null) return NotFound();
        return PhysicalFile(image.Value.fullPath, image.Value.contentType);
    }
}
