using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Nights.Security;
using Nights.Services.Interfaces;

namespace Nights.Areas.Admin.Controllers;

/// <summary>
/// Sohbet ve Not Moderasyonu yönlendirme/aksiyon denetleyicisi.
/// Hem /Admin/AdminNotes hem de /Admin/AdminArticles rotaları aynı granüler izinle korunur.
/// </summary>
[Area("Admin")]
[Authorize(Policy = Permissions.Admin.Access)]
[Authorize(Policy = Permissions.Sohbetler.Moderate)]
public class AdminNotesController : Controller
{
    private readonly INoteService _noteService;

    public AdminNotesController(INoteService noteService)
    {
        _noteService = noteService;
    }

    [HttpGet]
    public IActionResult Index(int? editId = null)
        => RedirectToAction("Index", "AdminArticles", new { area = "Admin", editId });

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
