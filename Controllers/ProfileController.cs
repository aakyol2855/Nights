using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Caching.Memory;
using Nights.Services.Games;
using Nights.Infrastructure.Security;
using Nights.Services.Interfaces;
using static Nights.Infrastructure.Ui;

namespace Nights.Controllers;

[Authorize]
[Route("Hesabim")]
public class ProfileController : Controller
{
    private readonly IProfileService _profileService;
    private readonly UserManager<IdentityUser> _userManager;
    private readonly SignInManager<IdentityUser> _signInManager;
    private readonly IAuditLogService _auditLog;
    private readonly IGameScoreService _scoreService;
    private readonly IAccountDataService _accountData;
    private readonly IMemoryCache _cache;

    public ProfileController(
        IProfileService profileService,
        UserManager<IdentityUser> userManager,
        SignInManager<IdentityUser> signInManager,
        IAuditLogService auditLog,
        IGameScoreService scoreService,
        IAccountDataService accountData,
        IMemoryCache cache)
    {
        _profileService = profileService;
        _userManager = userManager;
        _signInManager = signInManager;
        _auditLog = auditLog;
        _scoreService = scoreService;
        _accountData = accountData;
        _cache = cache;
    }

    [HttpGet("")]
    public async Task<IActionResult> Index(int? year, int? month, CancellationToken ct)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return RedirectToPage("/Account/Login", new { area = "Identity" });

        var model = await _profileService.GetDashboardAsync(
            user.Id,
            user.UserName ?? user.Email ?? "Kullanıcı",
            user.Email ?? string.Empty,
            year,
            month,
            ct);

        model.Standing = (await _scoreService.GetGlobalTopTierListAsync(User, HttpContext.Session, ct))
            .FirstOrDefault(e => e.IsCurrentUser && !e.IsGuestSession);

        ViewBag.TwoFactorEnabled = user.TwoFactorEnabled;
        ViewBag.RecoveryCodesLeft = user.TwoFactorEnabled ? await _userManager.CountRecoveryCodesAsync(user) : 0;
        ViewBag.CanDeleteAccount = !DivanPermissions.IsSuperAdmin(User);
        ViewData["Title"] = T("Hesabım", "My Account");
        ViewData["DisableOpenGraph"] = true;
        return View(model);
    }

    [HttpPost("UpdateProfile")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateProfile([FromForm] string avatarKey, [FromForm] string? bio, CancellationToken ct)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(userId)) return Unauthorized();

        var (success, message) = await _profileService.UpdateProfileAsync(userId, avatarKey, bio, ct);
        TempData[success ? "SuccessMessage" : "ErrorMessage"] = message;
        return RedirectToAction(nameof(Index), "Profile", null, "ayarlar");
    }

    [HttpPost("ChangePassword")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("auth-policy")]
    public async Task<IActionResult> ChangePassword(
        [FromForm] string currentPassword,
        [FromForm] string newPassword,
        [FromForm] string confirmPassword)
    {
        if (string.IsNullOrWhiteSpace(currentPassword) || string.IsNullOrWhiteSpace(newPassword))
        {
            TempData["ErrorMessage"] = T("Lütfen mevcut ve yeni şifrenizi girin.", "Please enter your current and new password.");
            return RedirectToAction(nameof(Index), "Profile", null, "ayarlar");
        }

        if (!string.Equals(newPassword, confirmPassword, StringComparison.Ordinal))
        {
            TempData["ErrorMessage"] = T("Yeni şifre ve tekrar alanı eşleşmiyor.", "The new passwords do not match.");
            return RedirectToAction(nameof(Index), "Profile", null, "ayarlar");
        }

        var user = await _userManager.GetUserAsync(User);
        if (user == null) return RedirectToPage("/Account/Login", new { area = "Identity" });

        var result = await _userManager.ChangePasswordAsync(user, currentPassword, newPassword);
        if (!result.Succeeded)
        {
            TempData["ErrorMessage"] = string.Join(" ", result.Errors.Select(e => e.Code == "PasswordMismatch" ? T("Mevcut şifren doğru değil.", "Your current password is not right.") : e.Description));
            return RedirectToAction(nameof(Index), "Profile", null, "ayarlar");
        }

        await RenewSessionAsync(user);
        await _auditLog.LogAsync(
            category: "PasswordChanged",
            summary: "Kullanıcı hesap şifresini güncelledi.",
            targetEntityType: "IdentityUser",
            targetEntityId: user.Id,
            logLevel: "Security",
            username: user.UserName,
            component: "ProfileController");

        TempData["SuccessMessage"] = T("Şifren güncellendi, diğer cihazlardaki oturumların kapatıldı.", "Password updated. Your sessions on other devices were signed out.");
        return RedirectToAction(nameof(Index), "Profile", null, "ayarlar");
    }

    /// <summary>Bu oturumu yeniler; diğer oturumlar önbelleği beklemeden bir sonraki istekte düşer.</summary>
    private Task RenewSessionAsync(IdentityUser user)
    {
        DivanPrincipalValidator.InvalidateUserStamp(_cache, user.Id);
        return _signInManager.RefreshSignInAsync(user);
    }

    private RedirectToActionResult ToSettings(bool ok, string message)
    {
        TempData[ok ? "SuccessMessage" : "ErrorMessage"] = message;
        return RedirectToAction(nameof(Index), "Profile", null, "ayarlar");
    }

    private Task LogSecurityAsync(IdentityUser user, string category, string summary)
        => _auditLog.LogAsync(category, summary, "IdentityUser", user.Id, "Security", user.UserName, component: "ProfileController");

    /// <summary>
    /// Parolayı yanlış denemeleri sayarak doğrular; açık kalmış bir oturumdan parola tahmin edilemez.
    /// </summary>
    private async Task<bool> CheckPasswordAsync(IdentityUser user, string? password)
        => !string.IsNullOrEmpty(password) &&
           (await _signInManager.CheckPasswordSignInAsync(user, password, lockoutOnFailure: true)).Succeeded;

    [HttpPost("SignOutOthers")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SignOutOthers()
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return Unauthorized();

        await SessionCredential.RevokeAllAsync(_userManager, user);
        await RenewSessionAsync(user);
        await LogSecurityAsync(user, "SessionsRevoked", "Kullanıcı diğer cihazlardaki oturumlarını kapattı.");
        return ToSettings(true, T("Diğer cihazlardaki oturumların kapatıldı.", "Your other sessions were signed out."));
    }

    public sealed record TwoFactorSetup(string Key, string OtpAuthUrl);

    /// <summary>
    /// Kurulum şimdilik kapalı; açmak için false'u true yapmak yeterli. Önceden açmış olanların girişi ve kapatması çalışır.
    /// </summary>
    public static readonly bool TwoFactorSetupVisible = false;

    [HttpGet("IkiAdimli")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> TwoFactor()
    {
        if (!TwoFactorSetupVisible) return NotFound();
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return Unauthorized();
        if (user.TwoFactorEnabled) return RedirectToAction(nameof(Index), "Profile", null, "ayarlar");

        var key = await _userManager.GetAuthenticatorKeyAsync(user);
        if (string.IsNullOrEmpty(key))
        {
            await _userManager.ResetAuthenticatorKeyAsync(user);
            await RenewSessionAsync(user);
            key = await _userManager.GetAuthenticatorKeyAsync(user);
        }

        ViewData["DisableOpenGraph"] = true;
        var account = Uri.EscapeDataString(user.Email ?? user.UserName ?? "uye");
        return View(new TwoFactorSetup(
            string.Join(' ', key!.ToLowerInvariant().Chunk(4).Select(c => new string(c))),
            $"otpauth://totp/DIVAN:{account}?secret={key}&issuer=DIVAN&digits=6"));
    }

    [HttpPost("IkiAdimli")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("auth-policy")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> EnableTwoFactor([FromForm] string? code)
    {
        if (!TwoFactorSetupVisible) return NotFound();
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return Unauthorized();

        var clean = (code ?? string.Empty).Replace(" ", "").Replace("-", "");
        if (!await _userManager.VerifyTwoFactorTokenAsync(user, _userManager.Options.Tokens.AuthenticatorTokenProvider, clean))
        {
            TempData["ErrorMessage"] = T("Kod doğru değil. Telefonunun saatinin otomatik ayarlı olduğundan emin ol ve yeni kodu gir.", "That code is not right. Make sure your phone's clock is set automatically and enter the new code.");
            return RedirectToAction(nameof(TwoFactor));
        }

        await _userManager.SetTwoFactorEnabledAsync(user, true);
        await RenewSessionAsync(user);
        await LogSecurityAsync(user, "TwoFactorEnabled", "İki adımlı doğrulama açıldı.");
        return await NewRecoveryCodesView(user);
    }

    [HttpPost("YeniKurtarmaKodlari")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("auth-policy")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> NewRecoveryCodes([FromForm] string? password)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return Unauthorized();
        if (!user.TwoFactorEnabled) return RedirectToAction(nameof(Index));
        if (!await CheckPasswordAsync(user, password))
            return ToSettings(false, T("Şifren doğru değil.", "Your password is not correct."));

        await LogSecurityAsync(user, "RecoveryCodesRenewed", "Kurtarma kodları yenilendi.");
        return await NewRecoveryCodesView(user);
    }

    private async Task<IActionResult> NewRecoveryCodesView(IdentityUser user)
    {
        ViewData["DisableOpenGraph"] = true;
        var codes = await _userManager.GenerateNewTwoFactorRecoveryCodesAsync(user, 10);
        return View("RecoveryCodes", codes!.ToList());
    }

    [HttpPost("IkiAdimliKapat")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("auth-policy")]
    public async Task<IActionResult> DisableTwoFactor([FromForm] string? password)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return Unauthorized();
        if (!await CheckPasswordAsync(user, password))
            return ToSettings(false, T("Şifren doğru değil.", "Your password is not correct."));

        await _userManager.SetTwoFactorEnabledAsync(user, false);
        await _userManager.ResetAuthenticatorKeyAsync(user);
        await RenewSessionAsync(user);
        await LogSecurityAsync(user, "TwoFactorDisabled", "İki adımlı doğrulama kapatıldı.");
        return ToSettings(true, T("İki adımlı doğrulama kapatıldı.", "Two-step verification is off."));
    }

    [HttpPost("VerilerimiIndir")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("comment-policy")]
    public async Task<IActionResult> ExportData(CancellationToken ct)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return Unauthorized();
        var english = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "en";
        return File(await _accountData.ExportPdfAsync(user, english, ct), "application/pdf",
            $"{(english ? "divan-my-data" : "divan-verilerim")}-{DateTime.UtcNow:yyyy-MM-dd}.pdf");
    }

    [HttpPost("HesabimiSil")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("auth-policy")]
    public async Task<IActionResult> DeleteAccount([FromForm] string? password, [FromForm] bool understood, CancellationToken ct)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return Unauthorized();
        if (!understood || !await CheckPasswordAsync(user, password))
            return ToSettings(false, T("Hesap silinmedi: şifreni gir ve onay kutusunu işaretle.", "Account not deleted: enter your password and tick the box."));

        var (success, message) = await _accountData.DeleteAccountAsync(user, "(hesap sahibi)", ct);
        if (!success) return ToSettings(false, message);

        await _signInManager.SignOutAsync();
        return Redirect("/");
    }
}
