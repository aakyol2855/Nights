using System.ComponentModel.DataAnnotations;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.WebUtilities;
using Nights.Services.Interfaces;

namespace Nights.Areas.Identity.Pages.Account;

[AllowAnonymous]
[EnableRateLimiting("auth-policy")]
[ValidateAntiForgeryToken]
public class ResetPasswordModel : PageModel
{
    private readonly UserManager<IdentityUser> _userManager;
    private readonly IAuditLogService _auditLogService;

    public ResetPasswordModel(
        UserManager<IdentityUser> userManager,
        IAuditLogService auditLogService)
    {
        _userManager = userManager;
        _auditLogService = auditLogService;
    }

    [BindProperty]
    public InputModel Input { get; set; } = new();

    public bool ResetCompleted { get; set; }

    public class InputModel
    {
        [Required(ErrorMessage = "E-posta zorunludur.")]
        [EmailAddress]
        public string Email { get; set; } = string.Empty;

        [Required(ErrorMessage = "Sıfırlama kodu zorunludur.")]
        public string Code { get; set; } = string.Empty;

        [Required(ErrorMessage = "Yeni parola zorunludur.")]
        [StringLength(100, MinimumLength = 8, ErrorMessage = "Parola en az 8 karakter olmalıdır.")]
        [DataType(DataType.Password)]
        public string Password { get; set; } = string.Empty;

        [DataType(DataType.Password)]
        [Compare("Password", ErrorMessage = "Parolalar eşleşmiyor.")]
        public string ConfirmPassword { get; set; } = string.Empty;
    }

    public IActionResult OnGet(string? email = null, string? code = null)
    {
        Input = new InputModel
        {
            Email = email ?? string.Empty,
            Code = code ?? string.Empty
        };
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            return Page();
        }

        var user = await _userManager.FindByEmailAsync(Input.Email.Trim());
        if (user == null)
        {
            // Enumeration koruması: kullanıcı yoksa da geçersiz token hatası dön
            ModelState.AddModelError(string.Empty, "Şifre sıfırlama bağlantısı geçersiz veya süresi dolmuş.");
            return Page();
        }

        string decodedToken;
        try
        {
            decodedToken = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(Input.Code.Trim()));
        }
        catch
        {
            ModelState.AddModelError(string.Empty, "Şifre sıfırlama kodu geçersiz formatta.");
            return Page();
        }

        var result = await _userManager.ResetPasswordAsync(user, decodedToken, Input.Password);
        if (result.Succeeded)
        {
            await _userManager.UpdateSecurityStampAsync(user);
            await _auditLogService.LogAsync(
                category: "PasswordResetCompleted",
                summary: $"'{user.UserName}' hesabı güvenli tek kullanımlık token ile parolasını sıfırladı.",
                targetEntityType: "IdentityUser",
                targetEntityId: user.Id,
                logLevel: "Information",
                username: user.UserName,
                component: "ResetPasswordModel",
                ct: ct);

            ResetCompleted = true;
            return Page();
        }

        foreach (var error in result.Errors)
        {
            ModelState.AddModelError(string.Empty, error.Description);
        }

        return Page();
    }
}
