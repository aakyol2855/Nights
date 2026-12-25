using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace Nights.Infrastructure.Security;

/// <summary>
/// Oturum çerezini parolaya bağlar. SecurityStamp yetki değişince de yenilendiği için tek başına
/// "bu oturum kapatılmalı mı?" sorusunu yanıtlamaz; bu parmak izi yalnızca parola değiştiğinde
/// veya "tüm oturumları kapat" denildiğinde farklılaşır.
/// </summary>
public static class SessionCredential
{
    public const string ClaimType = "divan_cred";
    private const string TokenProvider = "Divan";
    private const string EpochName = "SessionEpoch";

    public static async Task<string> ComputeAsync(UserManager<IdentityUser> users, IdentityUser user)
    {
        var epoch = await users.GetAuthenticationTokenAsync(user, TokenProvider, EpochName) ?? "0";
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes($"{user.Id}|{user.PasswordHash}|{epoch}"));
        return Convert.ToHexStringLower(bytes)[..32];
    }

    /// <summary>Kullanıcının açık bütün oturumlarını geçersiz kılar.</summary>
    public static async Task RevokeAllAsync(UserManager<IdentityUser> users, IdentityUser user)
    {
        await users.SetAuthenticationTokenAsync(user, TokenProvider, EpochName, Guid.NewGuid().ToString("N"));
        await users.UpdateSecurityStampAsync(user);
    }
}

public sealed class DivanClaimsPrincipalFactory(
    UserManager<IdentityUser> userManager,
    RoleManager<IdentityRole> roleManager,
    IOptions<IdentityOptions> options)
    : UserClaimsPrincipalFactory<IdentityUser, IdentityRole>(userManager, roleManager, options)
{
    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(IdentityUser user)
    {
        var identity = await base.GenerateClaimsAsync(user);
        identity.AddClaim(new Claim(SessionCredential.ClaimType, await SessionCredential.ComputeAsync(UserManager, user)));
        return identity;
    }
}
