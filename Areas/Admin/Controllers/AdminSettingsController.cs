using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Nights.Infrastructure.Security;
using Nights.Models.Entities;
using Nights.Security;
using Nights.Services.Interfaces;

namespace Nights.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Policy = Permissions.Admin.Access)]
[Authorize(Policy = Permissions.Admin.Maintenance)]
public class AdminSettingsController : Controller
{
    private readonly ISettingService _settingService;
    private readonly IWebHostEnvironment _environment;
    private readonly ILogger<AdminSettingsController> _logger;

    public AdminSettingsController(
        ISettingService settingService, 
        IWebHostEnvironment environment,
        ILogger<AdminSettingsController> logger)
    {
        _settingService = settingService;
        _environment = environment;
        _logger = logger;
    }

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var settings = await _settingService.GetSettingsAsync();
        ViewBag.AvailableLogos = GetAvailableLogos();
        ViewBag.AvailableBackgrounds = GetAvailableBackgrounds();
        return View(settings);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Index(SiteSetting model)
    {
        if (!ModelState.IsValid)
        {
            ViewBag.AvailableLogos = GetAvailableLogos();
            ViewBag.AvailableBackgrounds = GetAvailableBackgrounds();
            return View(model);
        }

        await _settingService.UpdateSettingsAsync(model);
        _logger.LogInformation("[AdminSettingsController] Site ayarları güncellendi.");
        TempData["SuccessMessage"] = "Site ayarları (arka plan, logo, sosyal linkler ve alıntı) başarıyla güncellendi.";
        return RedirectToAction(nameof(Index));
    }

    private static readonly HashSet<string> LogoExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".svg", ".webp"
    };

    private static readonly HashSet<string> BackgroundExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".webp"
    };

    private List<string> GetAvailableLogos() => GetAvailableImageFiles(LogoExtensions, excludeHeroBg: true);

    private List<string> GetAvailableBackgrounds() => GetAvailableImageFiles(BackgroundExtensions, excludeHeroBg: false);

    private List<string> GetAvailableImageFiles(HashSet<string> allowedExtensions, bool excludeHeroBg)
    {
        var list = new List<string>();
        try
        {
            // Marka görselleri artık wwwroot/images/brand/ altında; liste "brand/dosya.ext" biçiminde döner
            var brandPath = Path.Combine(_environment.WebRootPath, "images", "brand");
            if (Directory.Exists(brandPath))
            {
                foreach (var file in Directory.GetFiles(brandPath).OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
                {
                    var ext = Path.GetExtension(file);
                    var fileName = Path.GetFileName(file);
                    if (allowedExtensions.Contains(ext) &&
                        (!excludeHeroBg || !fileName.Contains("hero-bg", StringComparison.OrdinalIgnoreCase)))
                    {
                        list.Add($"brand/{fileName}");
                    }
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Mevcut görsel dosyaları taranırken hata oluştu.");
        }
        return list;
    }
}
