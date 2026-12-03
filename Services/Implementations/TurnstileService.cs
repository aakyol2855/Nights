using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Nights.Services.Interfaces;

namespace Nights.Services.Implementations;

/// <summary>
/// Cloudflare Turnstile API doğrulama servisi.
/// Anahtarlar yalnızca IConfiguration (Turnstile:SiteKey / Turnstile:SecretKey) üzerinden okunur;
/// tanımlı değilse geliştirme ortamında sessizce atlanır.
/// </summary>
public class TurnstileService : ITurnstileService
{
    private readonly HttpClient _httpClient;
    private readonly string? _siteKey;
    private readonly string? _secretKey;
    private readonly bool _isEnabled;
    private readonly ILogger<TurnstileService> _logger;

    public TurnstileService(HttpClient httpClient, IConfiguration configuration, ILogger<TurnstileService> logger)
    {
        _httpClient = httpClient;
        _logger = logger;

        _siteKey = FirstNonEmpty(
            configuration["Turnstile:SiteKey"],
            configuration["CloudflareTurnstile:SiteKey"]);

        _secretKey = FirstNonEmpty(
            configuration["Turnstile:SecretKey"],
            configuration["CloudflareTurnstile:SecretKey"]);

        var enabledPrimary = configuration.GetValue<bool?>("Turnstile:Enabled");
        var enabledLegacy = configuration.GetValue<bool?>("CloudflareTurnstile:Enabled");
        _isEnabled = enabledPrimary ?? enabledLegacy ?? true;
    }

    public string? SiteKey => IsConfigured ? _siteKey : null;

    public bool IsConfigured =>
        _isEnabled &&
        !string.IsNullOrWhiteSpace(_siteKey) &&
        !string.IsNullOrWhiteSpace(_secretKey);

    public async Task<bool> VerifyTokenAsync(string? token, string? remoteIp)
    {
        // Anahtarlar ortam değişkeninde tanımlı değilse yerel geliştirmeyi kilitlemeden sessizce atla
        if (!IsConfigured)
        {
            return true;
        }

        if (string.IsNullOrWhiteSpace(token))
        {
            _logger.LogWarning("[Turnstile] Boş token ile doğrulama yapılmaya çalışıldı.");
            return false;
        }

        try
        {
            var payload = new Dictionary<string, string>
            {
                ["secret"] = _secretKey!,
                ["response"] = token.Trim()
            };

            if (!string.IsNullOrWhiteSpace(remoteIp))
            {
                payload["remoteip"] = remoteIp.Trim();
            }

            using var content = new FormUrlEncodedContent(payload);
            using var response = await _httpClient.PostAsync("https://challenges.cloudflare.com/turnstile/v0/siteverify", content);
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("[Turnstile] Cloudflare API HTTP {StatusCode} döndü.", response.StatusCode);
                return false;
            }

            var json = await response.Content.ReadAsStringAsync();
            var result = JsonSerializer.Deserialize<TurnstileVerificationResult>(json);

            if (result?.Success == true)
            {
                return true;
            }

            _logger.LogWarning("[Turnstile] Doğrulama başarısız. Hata kodları: {Errors}",
                result?.ErrorCodes != null ? string.Join(", ", result.ErrorCodes) : "Yok");

            return false;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[Turnstile] Cloudflare Turnstile servisine erişilirken beklenmeyen hata oluştu.");
            return false;
        }
    }

    private static string? FirstNonEmpty(params string?[] values)
    {
        foreach (var v in values)
        {
            if (!string.IsNullOrWhiteSpace(v))
            {
                return v.Trim();
            }
        }
        return null;
    }

    private sealed class TurnstileVerificationResult
    {
        [JsonPropertyName("success")]
        public bool Success { get; set; }

        [JsonPropertyName("error-codes")]
        public string[]? ErrorCodes { get; set; }
    }
}
