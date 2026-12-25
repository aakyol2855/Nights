using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Nights.Data;
using Nights.Models.Entities;
using Nights.Services.Interfaces;

namespace Nights.Services.Implementations;

public class SettingService : ISettingService
{
    private readonly ApplicationDbContext _context;
    private readonly IMemoryCache _cache;
    private readonly ILogger<SettingService> _logger;
    private const string SettingsCacheKey = "divan_site_settings_cache";

    public SettingService(
        ApplicationDbContext context,
        IMemoryCache cache,
        ILogger<SettingService> logger)
    {
        _context = context;
        _cache = cache;
        _logger = logger;
    }

    public async Task<SiteSetting> GetSettingsAsync()
    {
        return await _cache.GetOrCreateAsync(SettingsCacheKey, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(2);

            var setting = await _context.SiteSettings.AsNoTracking().OrderBy(s => s.Id).FirstOrDefaultAsync();
            if (setting == null)
            {
                setting = new SiteSetting();
                _context.SiteSettings.Add(setting);
                await _context.SaveChangesAsync();
            }
            return setting;
        }) ?? new SiteSetting();
    }

    public async Task UpdateSettingsAsync(SiteSetting setting)
    {
        Sanitize(setting);
        var existing = await _context.SiteSettings.OrderBy(s => s.Id).FirstOrDefaultAsync();
        if (existing == null)
        {
            setting.UpdatedAt = DateTime.UtcNow;
            _context.SiteSettings.Add(setting);
        }
        else
        {
            existing.GithubUrl = setting.GithubUrl?.Trim() ?? string.Empty;
            existing.LinkedinUrl = setting.LinkedinUrl?.Trim() ?? string.Empty;
            existing.ContactEmail = setting.ContactEmail?.Trim() ?? string.Empty;
            existing.QuoteText = setting.QuoteText?.Trim() ?? string.Empty;
            existing.QuoteAuthor = setting.QuoteAuthor?.Trim() ?? string.Empty;
            existing.LogoText = string.IsNullOrWhiteSpace(setting.LogoText) ? "DİVAN" : setting.LogoText.Trim();
            existing.LogoSubText = string.IsNullOrWhiteSpace(setting.LogoSubText) ? "PERSONAL DIGITAL ARCHIVE" : setting.LogoSubText.Trim();
            existing.CustomLogoUrl = setting.CustomLogoUrl?.Trim();
            existing.BackgroundMode = string.Equals(setting.BackgroundMode, "color", StringComparison.OrdinalIgnoreCase) ? "color" : "image";
            existing.DarkBackgroundImageUrl = setting.DarkBackgroundImageUrl?.Trim();
            existing.LightBackgroundImageUrl = setting.LightBackgroundImageUrl?.Trim();
            existing.DarkBackgroundColor = string.IsNullOrWhiteSpace(setting.DarkBackgroundColor) ? "#080D14" : setting.DarkBackgroundColor.Trim();
            existing.LightBackgroundColor = string.IsNullOrWhiteSpace(setting.LightBackgroundColor) ? "#F8F5EE" : setting.LightBackgroundColor.Trim();
            existing.BackgroundBlur = Math.Clamp(setting.BackgroundBlur, 0, 30);
            existing.BackgroundOpacity = Math.Clamp(setting.BackgroundOpacity, 10, 100);
            existing.RegistrationEnabled = setting.RegistrationEnabled;
            existing.CommentsEnabled = setting.CommentsEnabled;
            existing.MemorySubmissionsEnabled = setting.MemorySubmissionsEnabled;
            existing.ContactFormEnabled = setting.ContactFormEnabled;
            existing.MaintenanceMode = setting.MaintenanceMode;
            existing.MaintenanceMessage = setting.MaintenanceMessage;
            existing.AnnouncementText = setting.AnnouncementText;
            existing.AnnouncementUrl = setting.AnnouncementUrl;
            existing.AnnouncementEndsAtUtc = setting.AnnouncementEndsAtUtc;
            existing.UpdatedAt = DateTime.UtcNow;
        }

        await _context.SaveChangesAsync();
        _cache.Remove(SettingsCacheKey);
        _logger.LogInformation("[SettingService] Site ayarları güncellendi ve önbellek temizlendi.");
    }

    /// <summary>
    /// Bu değerler her sayfanın bağlantılarına ve stil bloğuna yazılır; geçersiz olan boşa düşer.
    /// </summary>
    private static void Sanitize(SiteSetting setting)
    {
        setting.GithubUrl = WebUrl(setting.GithubUrl) ?? string.Empty;
        setting.LinkedinUrl = WebUrl(setting.LinkedinUrl) ?? string.Empty;
        setting.CustomLogoUrl = ImageUrl(setting.CustomLogoUrl);
        setting.DarkBackgroundImageUrl = ImageUrl(setting.DarkBackgroundImageUrl);
        setting.LightBackgroundImageUrl = ImageUrl(setting.LightBackgroundImageUrl);
        setting.DarkBackgroundColor = HexColor(setting.DarkBackgroundColor);
        setting.LightBackgroundColor = HexColor(setting.LightBackgroundColor);
        setting.MaintenanceMessage = Text(setting.MaintenanceMessage, 500);
        setting.AnnouncementText = Text(setting.AnnouncementText, 240);
        setting.AnnouncementUrl = LocalPath(setting.AnnouncementUrl) ?? WebUrl(setting.AnnouncementUrl);
    }

    private static string? Text(string? value, int max)
    {
        var clean = value?.Trim();
        if (string.IsNullOrEmpty(clean)) return null;
        return clean.Length > max ? clean[..max] : clean;
    }

    private static string? WebUrl(string? value)
        => Uri.TryCreate(value?.Trim(), UriKind.Absolute, out var uri) &&
           (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp)
            ? uri.AbsoluteUri
            : null;

    private static string? LocalPath(string? value)
    {
        var clean = value?.Trim();
        return clean is { Length: > 1 } && clean[0] == '/' && clean[1] is not ('/' or '\\') ? clean : null;
    }

    private static string? ImageUrl(string? value)
    {
        var url = LocalPath(value) ?? WebUrl(value);
        return url != null && url.IndexOfAny(['\'', '"', '(', ')', '<', '>', '\\', ' ', ';']) < 0 ? url : null;
    }

    private static string? HexColor(string? value)
    {
        var clean = value?.Trim();
        return clean is { Length: 4 or 7 } && clean[0] == '#' && clean.AsSpan(1).IndexOfAnyExcept("0123456789abcdefABCDEF") < 0
            ? clean
            : null;
    }
}
