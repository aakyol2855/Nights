using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Logging;
using Nights.Infrastructure.Security;
using Nights.Models.ViewModels;
using Nights.Security;
using Nights.Services.Implementations;
using Nights.Services.Interfaces;
using static Nights.Infrastructure.Ui;

namespace Nights.Controllers;

public class MemoriesController : Controller
{
    private readonly IMemoryService _memoryService;
    private readonly IImageService _imageService;
    private readonly ISettingService _settings;
    private readonly ILogger<MemoriesController> _logger;

    public MemoriesController(
        IMemoryService memoryService,
        IImageService imageService,
        ISettingService settings,
        ILogger<MemoriesController> logger)
    {
        _memoryService = memoryService;
        _imageService = imageService;
        _settings = settings;
        _logger = logger;
    }

    [HttpGet("/hatiralar")]
    [RequireModule(Permissions.Hatiralar.Show)]
    public async Task<IActionResult> Index(int? year = null, string? location = null, string? q = null, int page = 1)
    {
        var allApproved = await _memoryService.GetApprovedMemoriesAsync();

        var availableYears = allApproved
            .Select(m => (m.MemoryDate ?? m.CreatedAt).Year)
            .Distinct()
            .OrderByDescending(y => y)
            .ToList();

        var availableLocations = allApproved
            .Where(m => !string.IsNullOrWhiteSpace(m.Location))
            .Select(m => m.Location!.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(l => l, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var filtered = allApproved.AsEnumerable();
        if (year.HasValue)
        {
            filtered = filtered.Where(m => (m.MemoryDate ?? m.CreatedAt).Year == year.Value);
        }

        var cleanLoc = location?.Trim();
        if (!string.IsNullOrWhiteSpace(cleanLoc))
        {
            filtered = filtered.Where(m =>
                !string.IsNullOrWhiteSpace(m.Location) &&
                m.Location.Equals(cleanLoc, StringComparison.OrdinalIgnoreCase));
        }

        var cleanQ = q?.Trim();
        if (!string.IsNullOrWhiteSpace(cleanQ))
        {
            filtered = filtered.Where(m =>
                m.Description.Contains(cleanQ, StringComparison.OrdinalIgnoreCase) ||
                (!string.IsNullOrWhiteSpace(m.Title) && m.Title.Contains(cleanQ, StringComparison.OrdinalIgnoreCase)) ||
                (!string.IsNullOrWhiteSpace(m.Location) && m.Location.Contains(cleanQ, StringComparison.OrdinalIgnoreCase)));
        }

        const int pageSize = 24;
        var matching = filtered.OrderByDescending(m => m.MemoryDate ?? m.CreatedAt).ToList();
        var totalPages = Math.Max(1, (int)Math.Ceiling(matching.Count / (double)pageSize));
        page = Math.Clamp(page, 1, totalPages);
        var orderedMemories = matching.Skip((page - 1) * pageSize).Take(pageSize).ToList();
        var commentsMap = await _memoryService.GetCommentsByMemoryIdsAsync(orderedMemories.Select(m => m.Id));
        var commentUserIds = commentsMap.Values
            .SelectMany(list => list)
            .Where(c => !string.IsNullOrWhiteSpace(c.UserId))
            .Select(c => c.UserId!);
        var userAvatarPaths = await _memoryService.GetAvatarPathsByUserIdsAsync(commentUserIds);

        ViewData["OgTitle"] = T("Hatıralar — DİVAN", "Memories — DİVAN");
        ViewData["OgDescription"] = T("Ziyaretçilerin bıraktığı hatıralar, fotoğraflar ve zaman çizelgesi.", "Memories and photos left by visitors, with a timeline.");
        ViewData["OgType"] = "website";

        var vm = new MemoryListViewModel
        {
            Memories = orderedMemories,
            TotalCount = matching.Count,
            Page = page,
            TotalPages = totalPages,
            CommentsByMemoryId = commentsMap,
            UserAvatarPaths = userAvatarPaths,
            AvailableYears = availableYears,
            AvailableLocations = availableLocations,
            SelectedYear = year,
            SelectedLocation = cleanLoc,
            SearchQuery = cleanQ,
            CurrentUserId = User.FindFirstValue(ClaimTypes.NameIdentifier),
            IsAdmin = DivanPermissions.IsAnyAdmin(User)
        };

        return View(vm);
    }

    [HttpPost]
    [Authorize(Policy = Permissions.Hatiralar.Submit)]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("upload-policy")]
    [RequestSizeLimit(5 * 1024 * 1024)]
    public async Task<IActionResult> Submit([FromForm] MemorySubmitInputModel model, [FromServices] IAuditLogService audit)
    {
        if (!ModelState.IsValid)
        {
            var firstError = ModelState.Values
                .SelectMany(v => v.Errors)
                .Select(e => e.ErrorMessage)
                .FirstOrDefault() ?? T("Geçersiz form verisi.", "Invalid form data.");
            return Json(new { success = false, message = firstError });
        }

        if (!DivanPermissions.IsAnyAdmin(User) && !(await _settings.GetSettingsAsync()).MemorySubmissionsEnabled)
            return Json(new { success = false, message = T("Anı gönderimi şu an kapalı.", "Sharing memories is closed right now.") });

        var ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";

        if (model.File == null || model.File.Length == 0)
        {
            return Json(new { success = false, message = T("Lütfen bir resim dosyası seçiniz.", "Please choose a picture.") });
        }

        try
        {
            var userId = User.Identity?.IsAuthenticated == true ? User.FindFirstValue(ClaimTypes.NameIdentifier) : null;
            var authorName = User.Identity?.IsAuthenticated == true ? PublicName.Of(User.Identity.Name) : null;

            await _memoryService.AddPendingMemoryAsync(
                model.Description,
                model.File,
                ip,
                model.Location,
                model.MemoryDate,
                userId,
                authorName,
                model.Title);

            _logger.LogInformation("[MemoriesController] Yeni anı gönderimi başarılı. IP: {Ip}", ip);
            return Json(new
            {
                success = true,
                message = T("Anınız başarıyla alındı. Yönetici onayının ardından burada yayınlanacaktır.", "Your memory was received. It will appear here after review.")
            });
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogWarning(ex, "[MemoriesController] Doğrulama hatası oluştu.");
            await audit.LogAsync("SecurityWarning", $"Anı görseli reddedildi: {ex.Message}", "Memory", logLevel: "Warning",
                username: User.Identity?.Name, ipAddress: ip, component: "MemoriesController");
            return Json(new { success = false, message = ex.Message });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[MemoriesController] Anı yüklenirken beklenmeyen sunucu hatası oluştu.");
            return Json(new { success = false, message = T("Dosya işlenirken bir sunucu hatası oluştu.", "A server error occurred while processing the file.") });
        }
    }

    [HttpPost]
    [Authorize(Policy = Permissions.Hatiralar.Submit)]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("upload-policy")]
    [RequestSizeLimit(5 * 1024 * 1024)]
    public async Task<IActionResult> EditOwn([FromForm] MemoryUserEditInputModel model)
    {
        if (!ModelState.IsValid)
        {
            var firstError = ModelState.Values
                .SelectMany(v => v.Errors)
                .Select(e => e.ErrorMessage)
                .FirstOrDefault() ?? T("Geçersiz form verisi.", "Invalid form data.");
            return Json(new { success = false, message = firstError });
        }

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
        var userName = User.Identity?.Name ?? "Üye";

        try
        {
            var (success, message) = await _memoryService.UserUpdateOwnAsync(
                model.Id,
                model.Title,
                model.Description,
                model.Location,
                model.MemoryDate,
                model.File,
                userId,
                userName);

            return Json(new { success, message });
        }
        catch (InvalidOperationException ex)
        {
            return Json(new { success = false, message = ex.Message });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[MemoriesController] Kullanıcı anı güncelleme hatası. MemoryId={Id}", model.Id);
            return Json(new { success = false, message = T("Anı güncellenirken sunucu hatası oluştu.", "A server error occurred while updating the memory.") });
        }
    }

    [HttpPost]
    [Authorize(Policy = Permissions.Hatiralar.Submit)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteOwn(int id)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
        var userName = User.Identity?.Name ?? "Üye";

        var (success, message) = await _memoryService.UserDeleteOwnAsync(id, userId, userName);
        return Json(new { success, message });
    }

    [HttpPost]
    [Authorize(Policy = Permissions.Hatiralar.Comment)]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("comment-policy")]
    public async Task<IActionResult> AddComment([FromForm] MemoryCommentInputModel model)
    {
        if (!DivanPermissions.IsAnyAdmin(User) && !(await _settings.GetSettingsAsync()).CommentsEnabled)
            return Json(new { success = false, message = T("Yorumlar şu an kapalı.", "Comments are closed right now.") });

        if (!ModelState.IsValid)
        {
            var firstError = ModelState.Values
                .SelectMany(v => v.Errors)
                .Select(e => e.ErrorMessage)
                .FirstOrDefault() ?? T("Geçersiz yorum verisi.", "Invalid comment.");
            return Json(new { success = false, message = firstError });
        }

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
        var userName = PublicName.Of(User.Identity?.Name);

        var (success, message, comment) = await _memoryService.AddCommentAsync(model.MemoryId, model.Content, userId, userName);
        string? avatarImagePath = null;
        if (comment != null && !string.IsNullOrWhiteSpace(comment.UserId))
        {
            var avatarMap = await _memoryService.GetAvatarPathsByUserIdsAsync([comment.UserId]);
            avatarMap.TryGetValue(comment.UserId, out avatarImagePath);
        }

        return Json(new
        {
            success,
            message,
            comment = comment == null ? null : new
            {
                id = comment.Id,
                memoryId = comment.MemoryId,
                authorName = comment.AuthorName,
                avatarImagePath,
                initialLetter = string.IsNullOrWhiteSpace(comment.AuthorName) ? "?" : comment.AuthorName.Trim()[..1].ToUpperInvariant(),
                content = comment.Content,
                createdAt = AuditLogService.ToTurkeyTime(comment.CreatedAtUtc).ToString("dd.MM.yyyy HH:mm")
            }
        });
    }

    [HttpPost]
    [Authorize(Policy = Permissions.Hatiralar.Comment)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteComment(int id)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
        var userName = User.Identity?.Name ?? "Üye";
        var isAdmin = DivanPermissions.IsAnyAdmin(User);

        var (success, message) = await _memoryService.DeleteCommentAsync(id, userId, userName, isAdmin);
        return Json(new { success, message });
    }

    [HttpGet]
    [ResponseCache(Duration = 604800, Location = ResponseCacheLocation.Client)]
    public async Task<IActionResult> Image(string f, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(f)) return NotFound();

        if (User.Identity?.IsAuthenticated == true && !Permissions.HasPermission(User, Permissions.Hatiralar.Show))
            return Forbid();

        var canModerate = User.Identity?.IsAuthenticated == true &&
                          Permissions.HasPermission(User, Permissions.Hatiralar.Moderate);
        if (!canModerate && !await _memoryService.IsApprovedImageAccessibleAsync(f, ct))
            return NotFound();

        var image = _imageService.GetImageFile(f, isPending: false);
        if (image == null) return NotFound();

        return PhysicalFile(image.Value.fullPath, image.Value.contentType);
    }
}
