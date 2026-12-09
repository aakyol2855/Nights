using Nights.Infrastructure.Security;

namespace Nights.Infrastructure.Middleware;

/// <summary>
/// Zero-Trust Admin Paneli IP Filtreleme Middleware.
/// Admin alanına gelen isteklerin yalnızca Tailscale özel ağı (100.64.0.0/10)
/// veya Localhost üzerinden yapılmasına izin verir.
/// Dış internetten gelen tüm istekleri doğrudan 404 Not Found olarak düşürür.
/// </summary>
public class TailscaleAdminIpFilterMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<TailscaleAdminIpFilterMiddleware> _logger;
    private readonly string _allowedLanCidr;

    public const string SecretAdminPrefix = "/yonetim-x9k2m";

    public TailscaleAdminIpFilterMiddleware(
        RequestDelegate next,
        IConfiguration configuration,
        ILogger<TailscaleAdminIpFilterMiddleware> logger)
    {
        _next = next;
        _logger = logger;
        _allowedLanCidr = configuration["Security:AllowedLanCidr"] ?? "192.168.1.0/24";
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var path = context.Request.Path.Value ?? string.Empty;

        // Gizli admin prefix'i, standart Admin rotası ve yöneticiye özel hassas API uç noktaları filtrelenir
        if (path.StartsWith(SecretAdminPrefix, StringComparison.OrdinalIgnoreCase) ||
            path.StartsWith("/Admin", StringComparison.OrdinalIgnoreCase) ||
            path.StartsWith("/api/health-stats", StringComparison.OrdinalIgnoreCase) ||
            path.StartsWith("/api/demos/stop", StringComparison.OrdinalIgnoreCase))
        {
            // SEC-03: İstek Cloudflare Tunnel (dış internet) üzerinden geliyorsa IP'ye bakılmaksızın kesinlikle reddet
            if (context.Request.Headers.ContainsKey("CF-Connecting-IP") ||
                context.Request.Headers.ContainsKey("Cf-Ray"))
            {
                var cfIp = context.Request.Headers["CF-Connecting-IP"].ToString();
                _logger.LogWarning(
                    "[Zero-Trust Engeli] Cloudflare Tunnel üzerinden dış dünya Admin erişim teşebbüsü reddedildi! CF-IP: {CfIp}, Yol: {Path}",
                    string.IsNullOrWhiteSpace(cfIp) ? "bilinmiyor" : cfIp,
                    path);
                context.Response.StatusCode = StatusCodes.Status404NotFound;
                return;
            }

            var remoteIp = context.Connection.RemoteIpAddress;

            if (!remoteIp.IsTailscaleOrLocalhost(_allowedLanCidr))
            {
                _logger.LogWarning("[Zero-Trust Engeli] Yetkisiz Admin erişim teşebbüsü reddedildi! IP: {Ip}, Yol: {Path}", remoteIp, path);
                context.Response.StatusCode = StatusCodes.Status404NotFound;
                return;
            }
        }

        await _next(context);
    }
}
