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
            p.RequireAssertion(ctx => Nights.Security.Permissions.HasPermission(ctx.User, Nights.Security.Permissions.Admin.Access)));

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
        if (!Nights.Security.Permissions.HasPermission(user, Nights.Security.Permissions.Admin.Access))
            return false;

        var mappedPermission = permission switch
        {
            CanManageUsers => Nights.Security.Permissions.Admin.UsersManage,
            CanManageGamesAndSettings => Nights.Security.Permissions.Admin.Maintenance,
            CanManageContent => Nights.Security.Permissions.Admin.Write,
            CanAccessJournal => Nights.Security.Permissions.Notlar.Write,
            _ => permission
        };

        return Nights.Security.Permissions.HasPermission(user, mappedPermission);
    }

    public static bool HasJournalAccess(ClaimsPrincipal? user)
        => Nights.Security.Permissions.HasPermission(user, Nights.Security.Permissions.Notlar.Read) ||
           Nights.Security.Permissions.HasPermission(user, Nights.Security.Permissions.Notlar.Write);
}
