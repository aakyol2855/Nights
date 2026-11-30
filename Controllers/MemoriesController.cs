using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Logging;
using Nights.Models.ViewModels;
using Nights.Services.Interfaces;

namespace Nights.Controllers;

public class MemoriesController : Controller
{
    private readonly IMemoryService _memoryService;
    private readonly IImageService _imageService;
    private readonly ITurnstileService _turnstileService;
    private readonly IAuditLogService _auditLogService;
    private readonly ILogger<MemoriesController> _logger;

    public MemoriesController(
        IMemoryService memoryService,
        IImageService imageService,
        ITurnstileService turnstileService,
        IAuditLogService auditLogService,
        ILogger<MemoriesController> logger)
    {
        _memoryService = memoryService;
        _imageService = imageService;
        _turnstileService = turnstileService;
        _auditLogService = auditLogService;
        _logger = logger;
    }

    [HttpGet]
    public async Task<IActionResult> Index(int? year = null, string? location = null, string? q = null)
    {
        _logger.LogInformation("[MemoriesController] Anılar sayfası görüntülendi.");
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
                (!string.IsNullOrWhiteSpace(m.Location) && m.Location.Contains(cleanQ, StringComparison.OrdinalIgnoreCase)));
        }

        var vm = new MemoryListViewModel
        {
            Memories = filtered.OrderByDescending(m => m.MemoryDate ?? m.CreatedAt).ToList(),
            AvailableYears = availableYears,
            AvailableLocations = availableLocations,
            SelectedYear = year,
            SelectedLocation = cleanLoc,
            SearchQuery = cleanQ
        };

        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("upload-policy")]
    [RequestSizeLimit(5 * 1024 * 1024)]
    public async Task<IActionResult> Submit([FromForm] MemorySubmitInputModel model)
    {
        if (!ModelState.IsValid)
        {
            var firstError = ModelState.Values
                .SelectMany(v => v.Errors)
                .Select(e => e.ErrorMessage)
                .FirstOrDefault() ?? "Geçersiz form verisi.";
            return Json(new { success = false, message = firstError });
        }

        var ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";

        // Cloudflare Turnstile Bot Doğrulaması
        var isTurnstileValid = await _turnstileService.VerifyTokenAsync(model.TurnstileToken, ip);
        if (!isTurnstileValid)
        {
            _logger.LogWarning("[MemoriesController] Turnstile bot doğrulaması başarısız oldu. IP: {Ip}", ip);
            await _auditLogService.LogAsync(
                category: "SecurityWarning",
                summary: "Hatıra gönderiminde bot koruması (Turnstile) başarısız oldu veya token geçersiz.",
                targetEntityType: "Memory",
                logLevel: "Warning",
                ipAddress: ip,
                component: "MemoriesController");
            return Json(new { success = false, message = "Güvenlik doğrulaması (Turnstile) başarısız oldu veya süresi doldu." });
        }

        if (model.File == null || model.File.Length == 0)
        {
            return Json(new { success = false, message = "Lütfen bir resim dosyası seçiniz." });
        }

        try
        {
            await _memoryService.AddPendingMemoryAsync(model.Description, model.File, ip, model.Location, model.MemoryDate);

            _logger.LogInformation("[MemoriesController] Yeni anı gönderimi başarılı. IP: {Ip}", ip);
            return Json(new
            {
                success = true,
                message = "Anınız başarıyla alındı. Yönetici onayının ardından burada yayınlanacaktır."
            });
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogWarning(ex, "[MemoriesController] Doğrulama hatası oluştu.");
            return Json(new { success = false, message = ex.Message });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[MemoriesController] Anı yüklenirken beklenmeyen sunucu hatası oluştu.");
            return Json(new { success = false, message = "Dosya işlenirken bir sunucu hatası oluştu." });
        }
    }

    [HttpGet]
    [ResponseCache(Duration = 604800, Location = ResponseCacheLocation.Client)]
    public IActionResult Image(string f)
    {
        if (string.IsNullOrWhiteSpace(f)) return NotFound();

        var image = _imageService.GetImageStream(f, isPending: false);
        if (image == null) return NotFound();

        return File(image.Value.fileBytes, image.Value.contentType);
    }
}
