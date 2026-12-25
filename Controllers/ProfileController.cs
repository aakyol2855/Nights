using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Nights.Services.Games;
using Nights.Services.Interfaces;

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

    public ProfileController(
        IProfileService profileService,
        UserManager<IdentityUser> userManager,
        SignInManager<IdentityUser> signInManager,
        IAuditLogService auditLog,
        IGameScoreService scoreService)
    {
        _profileService = profileService;
        _userManager = userManager;
        _signInManager = signInManager;
        _auditLog = auditLog;
        _scoreService = scoreService;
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

        ViewData["Title"] = "Hesabım & Profil";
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
    public async Task<IActionResult> ChangePassword(
        [FromForm] string currentPassword,
        [FromForm] string newPassword,
        [FromForm] string confirmPassword)
    {
        if (string.IsNullOrWhiteSpace(currentPassword) || string.IsNullOrWhiteSpace(newPassword))
        {
            TempData["ErrorMessage"] = "Lütfen mevcut ve yeni şifrenizi girin.";
            return RedirectToAction(nameof(Index), "Profile", null, "ayarlar");
        }

        if (!string.Equals(newPassword, confirmPassword, StringComparison.Ordinal))
        {
            TempData["ErrorMessage"] = "Yeni şifre ve tekrar alanı eşleşmiyor.";
            return RedirectToAction(nameof(Index), "Profile", null, "ayarlar");
        }

        var user = await _userManager.GetUserAsync(User);
        if (user == null) return RedirectToPage("/Account/Login", new { area = "Identity" });

        var result = await _userManager.ChangePasswordAsync(user, currentPassword, newPassword);
        if (!result.Succeeded)
        {
            TempData["ErrorMessage"] = string.Join(" ", result.Errors.Select(e => e.Code == "PasswordMismatch" ? "Mevcut şifren doğru değil." : e.Description));
            return RedirectToAction(nameof(Index), "Profile", null, "ayarlar");
        }

        await _signInManager.RefreshSignInAsync(user);
        await _auditLog.LogAsync(
            user.UserName ?? user.Email ?? "User",
            "PasswordChanged",
            "UserProfile",
            user.Id,
            "Kullanıcı hesap şifresini güncelledi.");

        TempData["SuccessMessage"] = "Şifreniz başarıyla güncellendi.";
        return RedirectToAction(nameof(Index), "Profile", null, "ayarlar");
    }
}
