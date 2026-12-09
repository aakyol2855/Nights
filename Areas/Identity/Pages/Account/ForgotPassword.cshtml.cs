using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.RateLimiting;
using Nights.Services.Interfaces;

namespace Nights.Areas.Identity.Pages.Account;

[AllowAnonymous]
[EnableRateLimiting("auth-policy")]
[ValidateAntiForgeryToken]
public class ForgotPasswordModel : PageModel
{
    private readonly UserManager<IdentityUser> _userManager;
    private readonly ITurnstileService _turnstileService;
    private readonly IAuditLogService _auditLogService;

    public ForgotPasswordModel(
        UserManager<IdentityUser> userManager,
        ITurnstileService turnstileService,
        IAuditLogService auditLogService)
    {
        _userManager = userManager;
        _turnstileService = turnstileService;
        _auditLogService = auditLogService;
    }

    [BindProperty]
    public InputModel Input { get; set; } = new();

    public bool RequestSubmitted { get; set; }

    public class InputModel
    {
        [Required(ErrorMessage = "E-posta veya kullanıcı adı zorunludur.")]
        [StringLength(120)]
        public string EmailOrUserName { get; set; } = string.Empty;
    }

    public void OnGet()
    {
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            return Page();
        }

        var token = Request.Form["cf-turnstile-response"].ToString();
        var remoteIp = HttpContext.Connection.RemoteIpAddress?.ToString();
        if (!await _turnstileService.VerifyTokenAsync(token, remoteIp))
        {
            ModelState.AddModelError(string.Empty, "Güvenlik doğrulaması (Turnstile) tamamlanamadı.");
            return Page();
        }

        var query = Input.EmailOrUserName.Trim();
        var user = await _userManager.FindByEmailAsync(query) ?? await _userManager.FindByNameAsync(query);

        // Hesap varlığını dışarıya ifşa etmeden (enumeration koruması) talebi AuditLog'a kaydet
        await _auditLogService.LogAsync(
            category: "PasswordResetRequested",
            summary: user != null
                ? $"'{user.UserName}' hesabı için şifre sıfırlama talebi alındı (Yönetici sıfırlama bağlantısı üretmeli)."
                : $"Bilinmeyen hesap için şifre sıfırlama talebi denemesi: {query}",
            targetEntityType: "IdentityUser",
            targetEntityId: user?.Id,
            logLevel: "Warning",
            username: user?.UserName ?? "Anonim",
            component: "ForgotPasswordModel",
            ct: ct);

        RequestSubmitted = true;
        return Page();
    }
}
