using Microsoft.AspNetCore.Authorization;

namespace Nights.Security;

/// <summary>
/// Dinamik izin politikaları için yetkilendirme gereksinimi.
/// </summary>
public sealed class PermissionRequirement : IAuthorizationRequirement
{
    public string Permission { get; }

    public PermissionRequirement(string permission)
    {
        Permission = permission;
    }
}
