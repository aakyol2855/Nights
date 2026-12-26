using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Nights.Data;
using Nights.Models.Entities;
using Nights.Security;
using Nights.Services.Interfaces;

namespace Nights.Areas.Admin.Controllers;

/// <summary>İletişim formundan gelen mesajlar.</summary>
[Area("Admin")]
[Authorize(Policy = Permissions.Admin.Access)]
[Authorize(Policy = Permissions.Admin.Write)]
public class AdminInboxController(ApplicationDbContext db, IAuditLogService audit) : Controller
{
    private const int PageSize = 20;

    public sealed record InboxViewModel(IReadOnlyList<ContactMessage> Messages, bool Archived, int Page, int TotalPages);

    [HttpGet]
    public async Task<IActionResult> Index(bool archived = false, int page = 1, CancellationToken ct = default)
    {
        var query = db.ContactMessages.AsNoTracking().Where(m => m.IsArchived == archived);
        var pages = Math.Max(1, (int)Math.Ceiling(await query.CountAsync(ct) / (double)PageSize));
        page = Math.Clamp(page, 1, pages);
        var messages = await query
            .OrderBy(m => m.ReadAtUtc != null)
            .ThenByDescending(m => m.CreatedAtUtc)
            .Skip((page - 1) * PageSize)
            .Take(PageSize)
            .ToListAsync(ct);
        return View(new InboxViewModel(messages, archived, page, pages));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleRead(int id, CancellationToken ct)
    {
        if (await db.ContactMessages.FindAsync([id], ct) is { } message)
        {
            message.ReadAtUtc = message.ReadAtUtc == null ? DateTime.UtcNow : null;
            await db.SaveChangesAsync(ct);
        }
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleArchive(int id, CancellationToken ct)
    {
        if (await db.ContactMessages.FindAsync([id], ct) is not { } message)
            return RedirectToAction(nameof(Index));

        message.IsArchived = !message.IsArchived;
        message.ReadAtUtc ??= DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return RedirectToAction(nameof(Index), new { archived = !message.IsArchived });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        // Yalnızca arşivdekiler silinir; gelen kutusunda yanlış tıklama mesajı yok etmesin
        var deleted = await db.ContactMessages.Where(m => m.Id == id && m.IsArchived).ExecuteDeleteAsync(ct);
        if (deleted > 0)
        {
            await audit.LogAsync("ContactMessageDeleted", "Arşivdeki bir iletişim mesajı silindi.", "ContactMessage", id.ToString(),
                username: User.Identity?.Name, component: "AdminInboxController", ct: ct);
            TempData["SuccessMessage"] = "Mesaj silindi.";
        }
        return RedirectToAction(nameof(Index), new { archived = true });
    }
}
