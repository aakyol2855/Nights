using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Nights.Services.Interfaces;

namespace Nights.Areas.Identity.Pages.Account;

[ValidateAntiForgeryToken]
public class LogoutModel : PageModel
{
    private readonly SignInManager<IdentityUser> _signInManager;
    private readonly IAuditLogService _auditLogService;
    private readonly ILogger<LogoutModel> _logger;

    public LogoutModel(
        SignInManager<IdentityUser> signInManager,
        IAuditLogService auditLogService,
        ILogger<LogoutModel> logger)
    {
        _signInManager = signInManager;
        _auditLogService = auditLogService;
        _logger = logger;
    }

    public async Task<IActionResult> OnPost(string? returnUrl = null)
    {
        var userName = User.Identity?.Name ?? "Kullanıcı";
        await _signInManager.SignOutAsync();
        _logger.LogInformation("[Auth-Security] Kullanıcı güvenli çıkış yaptı: {User}", userName);

        await _auditLogService.LogAsync(
            category: "UserLogout",
            summary: $"Kullanıcı güvenli oturum kapattı (Logout): {userName}",
            targetEntityType: "User",
            logLevel: "Information",
            username: userName,
            component: "LogoutPage");

        if (returnUrl != null && Url.IsLocalUrl(returnUrl))
        {
            return LocalRedirect(returnUrl);
        }

        return RedirectToPage("/Index", new { area = "" });
    }
}
