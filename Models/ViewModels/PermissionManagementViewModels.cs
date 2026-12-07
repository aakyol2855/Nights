using System.ComponentModel.DataAnnotations;
using Nights.Security;

namespace Nights.Models.ViewModels;

public sealed class AdminUserMatrixRowViewModel
{
    public string UserId { get; init; } = string.Empty;
    public string UserName { get; init; } = string.Empty;
    public string Email { get; init; } = string.Empty;

    public string AvatarKey { get; init; } = "avatar-seyyah";
    public string AvatarIcon { get; init; } = "🧭";
    public string AvatarLabel { get; init; } = "Seyyah";
    public string AvatarImagePath { get; init; } = "/images/avatars/avatar-seyyah.webp";

    /// <summary>
    /// "Admin" (Tam Yönetici Rolü) veya "Custom" (Özel / Üye Bireysel İzin Modu).
    /// </summary>
    public string RoleMode { get; init; } = "Custom";

    public string RoleBadgeText { get; init; } = "Standart Üye";
    public string RoleBadgeVariant { get; init; } = "member"; // admin | moderator | contributor | member
    public string FilterCategory { get; init; } = "member";   // admin | contributor | locked | member

    public bool IsFullAdminRole { get; init; }
    public bool IsSuperAdmin { get; init; }
    public bool IsCustomContributor { get; init; }
    public bool IsLockedOut { get; init; }
    public bool IsSelf { get; init; }
    public bool IsProtectedFromActor { get; init; }

    public int ActivePermissionCount { get; init; }
    public int TotalPermissionCount { get; init; }
    public string RegisteredAtTrt { get; init; } = "-";

    public IReadOnlyList<string> EffectivePermissions { get; init; } = Array.Empty<string>();
}

public sealed class AdminUsersMatrixPageViewModel
{
    public int TotalUsersCount { get; init; }
    public int AdminUsersCount { get; init; }
    public int ContributorUsersCount { get; init; }
    public int LockedUsersCount { get; init; }

    public string CurrentActorUserId { get; init; } = string.Empty;
    public bool IsCurrentSuperAdmin { get; init; }
    public int TotalCatalogPermissionsCount { get; init; }

    public IReadOnlyList<Permissions.PermissionGroup> PermissionGroups { get; init; } = Permissions.GroupedCatalog;
    public IReadOnlyList<Permissions.RoleTemplateDefinition> RoleTemplates { get; init; } = Permissions.RoleTemplates;
    public IReadOnlyList<AdminUserMatrixRowViewModel> Users { get; init; } = Array.Empty<AdminUserMatrixRowViewModel>();
}

public sealed class SaveUserPermissionMatrixInput
{
    [Required]
    public string UserId { get; set; } = string.Empty;

    /// <summary>
    /// "Admin" -> Identity Admin rolü (tam yetki); "Custom" -> Özel / Üye (bireysel AspNetUserClaims).
    /// </summary>
    [Required]
    public string RoleMode { get; set; } = "Custom";

    public string? TemplateKey { get; set; }

    public List<string>? GrantedPermissions { get; set; }
}
