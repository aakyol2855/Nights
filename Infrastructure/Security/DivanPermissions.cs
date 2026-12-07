using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;

namespace Nights.Infrastructure.Security;

/// <summary>
/// DİVAN granüler rol, modül claim ve yetkilendirme politikaları.
/// </summary>
public static class DivanPermissions
{
    public const string ClaimType = "divan_perm";

    // Roller
    public const string RoleSuperAdmin = "SuperAdmin";
    public const string RoleAdmin = "Admin";
    public const string RoleJournalWriter = "JournalWriter";
    public const string RoleLegacyNoteContributor = "NoteContributor";

    // Granüler Modül Yetki Claim Değerleri
    public const string CanAccessJournal = "CanAccessJournal";
    public const string CanManageUsers = "CanManageUsers";
    public const string CanManageGamesAndSettings = "CanManageGamesAndSettings";
    public const string CanManageContent = "CanManageContent";

    public static readonly string[] AllPermissionClaims =
    [
        CanAccessJournal,
        CanManageUsers,
        CanManageGamesAndSettings,
        CanManageContent
    ];

    // Policy İsimleri
    public const string PolicySuperAdmin = "RequireSuperAdmin";
    public const string PolicyAdminPanel = "RequireAdminPanel";
    public const string PolicyManageUsers = "PolicyManageUsers";
    public const string PolicyManageGamesAndSettings = "PolicyManageGamesAndSettings";
    public const string PolicyManageContent = "PolicyManageContent";
    public const string PolicyAccessJournal = "PolicyAccessJournal";

    public static void ConfigurePolicies(AuthorizationOptions options)
    {
        options.AddPolicy(PolicySuperAdmin, p =>
            p.RequireRole(RoleSuperAdmin));

        options.AddPolicy(PolicyAdminPanel, p =>
            p.RequireRole(RoleSuperAdmin, RoleAdmin));

        options.AddPolicy(PolicyManageUsers, p =>
            p.RequireAssertion(ctx => HasAdminModuleAccess(ctx.User, CanManageUsers)));

        options.AddPolicy(PolicyManageGamesAndSettings, p =>
            p.RequireAssertion(ctx => HasAdminModuleAccess(ctx.User, CanManageGamesAndSettings)));

        options.AddPolicy(PolicyManageContent, p =>
            p.RequireAssertion(ctx => HasAdminModuleAccess(ctx.User, CanManageContent)));

        options.AddPolicy(PolicyAccessJournal, p =>
            p.RequireAssertion(ctx => HasJournalAccess(ctx.User)));
    }

    public static bool IsSuperAdmin(ClaimsPrincipal? user)
        => user?.Identity?.IsAuthenticated == true && user.IsInRole(RoleSuperAdmin);

    public static bool IsAnyAdmin(ClaimsPrincipal? user)
        => user?.Identity?.IsAuthenticated == true &&
           (user.IsInRole(RoleSuperAdmin) || user.IsInRole(RoleAdmin));

    public static bool HasAdminModuleAccess(ClaimsPrincipal? user, string permission)
    {
        if (user?.Identity?.IsAuthenticated != true) return false;
        if (user.IsInRole(RoleSuperAdmin)) return true;
        return user.IsInRole(RoleAdmin) && user.HasClaim(ClaimType, permission);
    }

    public static bool HasJournalAccess(ClaimsPrincipal? user)
    {
        if (user?.Identity?.IsAuthenticated != true) return false;
        return user.IsInRole(RoleSuperAdmin) ||
               user.IsInRole(RoleAdmin) ||
               user.IsInRole(RoleJournalWriter) ||
               user.IsInRole(RoleLegacyNoteContributor) ||
               user.HasClaim(ClaimType, CanAccessJournal) ||
               Nights.Security.Permissions.HasPermission(user, Nights.Security.Permissions.Notlar.Read) ||
               Nights.Security.Permissions.HasPermission(user, Nights.Security.Permissions.Notlar.Write);
    }
}
