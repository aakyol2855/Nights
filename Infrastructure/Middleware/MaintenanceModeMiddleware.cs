using Nights.Security;
using Nights.Services.Interfaces;

namespace Nights.Infrastructure.Middleware;

/// <summary>
/// Yönetim panelinden "Bakım modu" açıldığında ziyaretçilere bakım sayfası gösterir.
/// Yönetim paneline girebilen hesaplar siteyi normal kullanmaya devam eder.
/// </summary>
public sealed class MaintenanceModeMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, ISettingService settings)
    {
        var path = context.Request.Path;
        var alwaysOpen =
            path.StartsWithSegments("/Identity/Account") ||
            path.StartsWithSegments("/set-language") ||
            path.StartsWithSegments("/hata") ||
            path.StartsWithSegments("/Admin") ||
            path.StartsWithSegments(TailscaleAdminIpFilterMiddleware.SecretAdminPrefix);

        if (alwaysOpen ||
            !(await settings.GetSettingsAsync()).MaintenanceMode ||
            Permissions.HasPermission(context.User, Permissions.Admin.Access))
        {
            await next(context);
            return;
        }

        // Gövdeyi durum kodu sayfası (/hata/503) yazar
        context.Response.Headers.RetryAfter = "1800";
        context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
    }
}
