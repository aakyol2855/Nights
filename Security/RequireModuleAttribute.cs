using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Nights.Security;

/// <summary>
/// Misafire açık modüller içindir: misafir girebilir, ancak yönetici bir üyenin iznini
/// kaldırdıysa o üye sayfayı da API'sini de kullanamaz.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class RequireModuleAttribute(string permission) : Attribute, IAuthorizationFilter
{
    public void OnAuthorization(AuthorizationFilterContext context)
    {
        var user = context.HttpContext.User;
        if (user.Identity?.IsAuthenticated == true && !Permissions.HasPermission(user, permission))
            context.Result = new ForbidResult();
    }
}
