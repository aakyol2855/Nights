using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Caching.Memory;

namespace Nights.Infrastructure.Security;

/// <summary>
/// Admin panelinden rol veya modül yetkisi güncellendiğinde kullanıcının oturumu düşmeden
/// F5 / sayfa geçişinde ClaimsPrincipal ve oturum çerezini anında yenileyen doğrulayıcı.
/// </summary>
public static class DivanPrincipalValidator
{
    private const string SecurityStampClaimType = "AspNet.Identity.SecurityStamp";
    private static readonly TimeSpan StampCacheTtl = TimeSpan.FromSeconds(15);

    public static string GetCacheKey(string userId) => $"divan_sec_stamp_{userId}";

    /// <summary>
    /// Bir kullanıcının rol veya claim bilgisi değiştiğinde önbellekteki damgasını anında geçersiz kılar.
    /// </summary>
    public static void InvalidateUserStamp(IMemoryCache cache, string userId)
    {
        if (!string.IsNullOrWhiteSpace(userId))
        {
            cache.Remove(GetCacheKey(userId));
        }
    }

    public static async Task ValidateAsync(CookieValidatePrincipalContext context)
    {
        var principal = context.Principal;
        if (principal?.Identity?.IsAuthenticated != true)
        {
            return;
        }

        var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(userId))
        {
            return;
        }

        var principalStamp = principal.FindFirstValue(SecurityStampClaimType);
        var cache = context.HttpContext.RequestServices.GetRequiredService<IMemoryCache>();
        var cacheKey = GetCacheKey(userId);

        if (cache.TryGetValue<string>(cacheKey, out var cachedStamp) &&
            !string.IsNullOrEmpty(cachedStamp) &&
            string.Equals(cachedStamp, principalStamp, StringComparison.Ordinal))
        {
            return;
        }

        var userManager = context.HttpContext.RequestServices.GetRequiredService<UserManager<IdentityUser>>();
        var signInManager = context.HttpContext.RequestServices.GetRequiredService<SignInManager<IdentityUser>>();

        var user = await userManager.FindByIdAsync(userId);
        if (user == null || await userManager.IsLockedOutAsync(user))
        {
            cache.Remove(cacheKey);
            context.RejectPrincipal();
            await context.HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
            return;
        }

        var dbStamp = await userManager.GetSecurityStampAsync(user) ?? string.Empty;
        cache.Set(cacheKey, dbStamp, StampCacheTtl);

        if (!string.Equals(principalStamp, dbStamp, StringComparison.Ordinal))
        {
            // Parola değiştiyse veya oturumlar kapatıldıysa eski çerez yenilenmez, düşürülür
            var expected = await SessionCredential.ComputeAsync(userManager, user);
            if (!string.Equals(principal.FindFirstValue(SessionCredential.ClaimType), expected, StringComparison.Ordinal))
            {
                context.RejectPrincipal();
                await context.HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
                return;
            }

            var refreshedPrincipal = await signInManager.CreateUserPrincipalAsync(user);
            context.ReplacePrincipal(refreshedPrincipal);
            context.ShouldRenew = true;
        }
    }
}
