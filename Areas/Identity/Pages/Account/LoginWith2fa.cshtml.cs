using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.RateLimiting;
using Nights.Services.Interfaces;
using static Nights.Infrastructure.Ui;

namespace Nights.Areas.Identity.Pages.Account;

/// <summary>Girişin ikinci adımı: doğrulama uygulamasındaki kod ya da bir kurtarma kodu.</summary>
[EnableRateLimiting("auth-policy")]
[ValidateAntiForgeryToken]
public class LoginWith2faModel(
    SignInManager<IdentityUser> signInManager,
    IAuditLogService auditLog) : PageModel
{
    [BindProperty]
    public string? Code { get; set; }

    [BindProperty]
    public bool RememberMachine { get; set; }

    [BindProperty(SupportsGet = true)]
    public bool RememberMe { get; set; }

    [BindProperty(SupportsGet = true)]
    public string? ReturnUrl { get; set; }

    /// <summary>Kurtarma koduyla giriş görünümü.</summary>
    [BindProperty(SupportsGet = true)]
    public bool Recovery { get; set; }

    public async Task<IActionResult> OnGetAsync()
        => await signInManager.GetTwoFactorAuthenticationUserAsync() == null
            ? RedirectToPage("./Login", new { ReturnUrl })
            : Page();

    public async Task<IActionResult> OnPostAsync()
    {
        var user = await signInManager.GetTwoFactorAuthenticationUserAsync();
        if (user == null) return RedirectToPage("./Login", new { ReturnUrl });

        var clean = (Code ?? string.Empty).Replace(" ", "");
        var result = Recovery
            ? await signInManager.TwoFactorRecoveryCodeSignInAsync(clean)
            : await signInManager.TwoFactorAuthenticatorSignInAsync(clean.Replace("-", ""), RememberMe, RememberMachine);

        var ip = HttpContext.Connection.RemoteIpAddress?.ToString();
        if (result.Succeeded)
        {
            await auditLog.LogAsync(
                "AdminLoginSuccess",
                Recovery ? $"Kurtarma koduyla oturum açıldı: {user.UserName}" : $"İki adımlı doğrulamayla oturum açıldı: {user.UserName}",
                "IdentityUser", user.Id, "Security", user.UserName, ip, "LoginWith2fa");
            return LocalRedirect(Url.IsLocalUrl(ReturnUrl) ? ReturnUrl! : "~/");
        }

        await auditLog.LogAsync("AdminLoginFailed", $"İkinci adım kodu hatalı: {user.UserName}",
            "IdentityUser", user.Id, "Security", user.UserName, ip, "LoginWith2fa");
        if (result.IsLockedOut) return RedirectToPage("./Lockout");

        ModelState.AddModelError(string.Empty, T("Kod doğru değil, tekrar dene.", "That code is not right, try again."));
        return Page();
    }
}
