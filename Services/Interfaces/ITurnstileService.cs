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
    /// Mevcut HTTP isteğinin alan adı (aakyol.com.tr / www.aakyol.com.tr) için Turnstile'ın aktif olup olmadığını döner.
    /// IP adresi (Tailscale vb.), localhost veya .ts.net üzerinden erişimde 110200 hatasını önlemek için false döner.
    /// </summary>
    bool IsActiveForCurrentRequest();

    /// <summary>
    /// Ziyaretçinin gönderdiği Turnstile token'ını Cloudflare sunucularında doğrular.
    /// Anahtarlar tanımlı değilse geliştirme ortamını kilitlememek için sessizce true döner.
    /// </summary>
    Task<bool> VerifyTokenAsync(string? token, string? remoteIp);
}
