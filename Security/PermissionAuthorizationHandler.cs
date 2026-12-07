using Microsoft.AspNetCore.Authorization;

namespace Nights.Security;

/// <summary>
/// PermissionRequirement gereksinimlerini ClaimsPrincipal rol ve Permission claim'lerine göre değerlendiren handler.
/// </summary>
public sealed class PermissionAuthorizationHandler : AuthorizationHandler<PermissionRequirement>
{
    protected override Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        PermissionRequirement requirement)
    {
        if (Permissions.HasPermission(context.User, requirement.Permission))
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }
}
