using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Nights.Infrastructure.Security;
using Nights.Security;
using Nights.Services.Interfaces;

namespace Nights.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Policy = Permissions.Admin.Access)]
[Authorize(Policy = Permissions.Sohbetler.Moderate)]
public class AdminArticlesController : Controller
{
    private readonly IArticleNoteService _articleService;
    private readonly INoteService _noteService;

    public AdminArticlesController(IArticleNoteService articleService, INoteService noteService)
    {
        _articleService = articleService;
        _noteService = noteService;
    }

    [HttpGet]
    public async Task<IActionResult> Index(int? editId = null, CancellationToken ct = default)
    {
        var articles = await _articleService.GetAllForAdminAsync(ct);
        if (editId.HasValue)
        {
            ViewBag.EditArticle = await _articleService.GetByIdForAdminAsync(editId.Value, ct);
        }
        ViewBag.Labels = await _articleService.GetLabelsForAdminAsync(ct);
        ViewBag.NoteComments = await _noteService.GetAllCommentsForAdminAsync(ct);
        return View(articles);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(5 * 1024 * 1024)]
    public async Task<IActionResult> Save(
        int? id, string title, List<string>? categories, string? newCategories, List<string>? tags, string? newTags, string summary,
        string contentMarkdown, string? sourceAuthorOrReference, IFormFile? scanImage,
        bool isPublished = false, CancellationToken ct = default)
    {
        var actor = User.Identity?.Name ?? "Admin";
        // Seçilenler ile kutuya yazılıp "Ekle" denmemiş olanlar birlikte kaydedilir
        var category = string.Join(',', [.. categories ?? [], newCategories]);
        var tagList = string.Join(',', [.. tags ?? [], newTags]);
        if (id.HasValue && id.Value > 0)
        {
            var (ok, msg) = await _articleService.UpdateAsync(
                id.Value, title, category, tagList, summary, contentMarkdown, sourceAuthorOrReference, scanImage, isPublished, actor, ct);
            TempData[ok ? "AdminSuccess" : "AdminError"] = msg;
        }
        else
        {
            var (ok, msg, _) = await _articleService.CreateAsync(
                title, category, tagList, summary, contentMarkdown, sourceAuthorOrReference, scanImage, isPublished, actor, ct);
            TempData[ok ? "AdminSuccess" : "AdminError"] = msg;
        }
        // Resimli kayıt ilerleme göstergesiyle gönderilir; adres yanıtla döner ki sonuç iletisi kaybolmasın
        if (Request.Headers.XRequestedWith == "XMLHttpRequest") return Json(new { redirect = Url.Action(nameof(Index)) });
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ReplaceLabel(bool isTag, string from, string? to, bool remove = false, CancellationToken ct = default)
    {
        var (ok, msg) = !remove && string.IsNullOrWhiteSpace(to)
            ? (false, "Yeni adı yaz.")
            : await _articleService.ReplaceLabelAsync(isTag, from ?? "", remove ? null : to, User.Identity?.Name ?? "Admin", ct);
        TempData[ok ? "AdminSuccess" : "AdminError"] = msg;
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        var (ok, msg) = await _articleService.DeleteAsync(id, User.Identity?.Name ?? "Admin", ct);
        TempData[ok ? "AdminSuccess" : "AdminError"] = msg;
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ApproveComment(int id, CancellationToken ct)
    {
        var (ok, msg) = await _noteService.ApproveCommentAsync(id, User.Identity?.Name ?? "Admin", ct);
        return Json(new { success = ok, message = msg });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteComment(int id, CancellationToken ct)
    {
        var (ok, msg) = await _noteService.DeleteCommentAsync(id, User.Identity?.Name ?? "Admin", ct);
        return Json(new { success = ok, message = msg });
    }
}
