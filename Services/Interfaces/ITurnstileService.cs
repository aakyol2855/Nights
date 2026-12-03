namespace Nights.Services.Interfaces;

/// <summary>
/// Cloudflare Turnstile CAPTCHA doğrulama servisi arayüzü.
/// </summary>
public interface ITurnstileService
{
    /// <summary>
    /// Yapılandırılmış Turnstile SiteKey değeri (yoksa boş/null).
    /// </summary>
    string? SiteKey { get; }

    /// <summary>
    /// Hem SiteKey hem SecretKey ortam değişkeni/yapılandırmada tanımlıysa true döner.
    /// </summary>
    bool IsConfigured { get; }

    /// <summary>
    /// Ziyaretçinin gönderdiği Turnstile token'ını Cloudflare sunucularında doğrular.
    /// Anahtarlar tanımlı değilse geliştirme ortamını kilitlememek için sessizce true döner.
    /// </summary>
    Task<bool> VerifyTokenAsync(string? token, string? remoteIp);
}
