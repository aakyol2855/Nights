using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Nights.Infrastructure.Security;
using Nights.Models.ViewModels;
using Nights.Security;
using Nights.Services.Interfaces;

namespace Nights.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Policy = Permissions.Admin.Access)]
[Authorize(Policy = Permissions.Hatiralar.Moderate)]
public class AdminMemoriesController : Controller
{
    private readonly IMemoryService _memoryService;
    private readonly IImageService _imageService;
    private readonly IAuditLogService _auditLogService;
    private readonly ILogger<AdminMemoriesController> _logger;

    public AdminMemoriesController(
        IMemoryService memoryService,
        IImageService imageService,
        IAuditLogService auditLogService,
        ILogger<AdminMemoriesController> logger)
    {
        _memoryService = memoryService;
        _imageService = imageService;
        _auditLogService = auditLogService;
        _logger = logger;
    }

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        _logger.LogInformation("[AdminMemoriesController] Anı yönetim paneli talep edildi.");
        var pending = await _memoryService.GetPendingMemoriesAsync();
        var approved = await _memoryService.GetAllApprovedForAdminAsync();
        var allIds = pending.Select(m => m.Id).Concat(approved.Select(m => m.Id));
        var comments = await _memoryService.GetCommentsByMemoryIdsAsync(allIds);

        var vm = new AdminMemoriesOverviewViewModel
        {
            PendingMemories = pending,
            ApprovedMemories = approved,
            CommentsByMemoryId = comments
        };

        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Approve(int id)
    {
        _logger.LogInformation("[AdminMemoriesController] Anı onaylama isteği. MemoryId={Id}", id);
        var success = await _memoryService.ApproveAsync(id);
        if (success)
        {
            await _auditLogService.LogAsync(
                category: "MemoryApproved",
                summary: $"Anı #{id} onaylandı ve yayına alındı.",
                targetEntityType: "Memory",
                targetEntityId: id.ToString(),
                logLevel: "Information",
                username: User.Identity?.Name,
                component: "AdminMemoriesController");
        }
        return Json(new { success, message = success ? "Anı onaylandı ve yayına alındı." : "İşlem başarısız oldu." });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Reject(int id)
    {
        _logger.LogInformation("[AdminMemoriesController] Anı reddetme ve çöp kutusuna taşıma isteği. MemoryId={Id}", id);
        var success = await _memoryService.DeleteAsync(id, User.Identity?.Name);
        if (success)
        {
            await _auditLogService.LogAsync(
                category: "MemoryRejected",
                summary: $"Anı #{id} reddedildi ve Çöp Kutusu'na taşındı (30 gün saklama).",
                targetEntityType: "Memory",
                targetEntityId: id.ToString(),
                logLevel: "Warning",
                username: User.Identity?.Name,
                component: "AdminMemoriesController");
        }
        return Json(new { success, message = success ? "Anı reddedildi ve Çöp Kutusu'na taşındı." : "İşlem başarısız oldu." });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(5 * 1024 * 1024)]
    public async Task<IActionResult> Edit([FromForm] MemoryAdminEditInputModel model)
    {
        if (!ModelState.IsValid)
        {
            var firstError = ModelState.Values
                .SelectMany(v => v.Errors)
                .Select(e => e.ErrorMessage)
                .FirstOrDefault() ?? "Geçersiz form verisi.";
            return Json(new { success = false, message = firstError });
        }

        try
        {
            var performedBy = User.Identity?.Name ?? "Admin";
            var (success, message) = await _memoryService.AdminUpdateAsync(
                model.Id,
                model.Title,
                model.Description,
                model.Location,
                model.MemoryDate,
                model.IsApproved,
                model.File,
                performedBy);

            return Json(new { success, message });
        }
        catch (InvalidOperationException ex)
        {
            return Json(new { success = false, message = ex.Message });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[AdminMemoriesController] Anı güncelleme hatası. MemoryId={Id}", model.Id);
            return Json(new { success = false, message = "Anı güncellenirken sunucu hatası oluştu." });
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> HardDelete(int id)
    {
        var performedBy = User.Identity?.Name ?? "Admin";
        var (success, message) = await _memoryService.AdminHardDeleteAsync(id, performedBy);
        return Json(new { success, message });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteComment(int id)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
        var userName = User.Identity?.Name ?? "Admin";
        var (success, message) = await _memoryService.DeleteCommentAsync(id, userId, userName, isAdmin: true);
        return Json(new { success, message });
    }

    [HttpGet]
    public IActionResult PreviewPendingImage(string f)
    {
        if (string.IsNullOrWhiteSpace(f)) return NotFound();

        var image = _imageService.GetImageFile(f, isPending: true);
        if (image == null) return NotFound();

        return PhysicalFile(image.Value.fullPath, image.Value.contentType);
    }
}
