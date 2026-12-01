using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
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

    public ProfileController(
        IProfileService profileService,
        UserManager<IdentityUser> userManager,
        SignInManager<IdentityUser> signInManager,
        IAuditLogService auditLog)
    {
        _profileService = profileService;
        _userManager = userManager;
        _signInManager = signInManager;
        _auditLog = auditLog;
    }

    [HttpGet("")]
    public async Task<IActionResult> Index(int? year, int? month, CancellationToken ct)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return RedirectToPage("/Account/Login", new { area = "Identity" });

        await _profileService.EvaluateAndUnlockAchievementsAsync(user.Id, ct);
        var model = await _profileService.GetDashboardAsync(
            user.Id,
            user.UserName ?? user.Email ?? "Kullanıcı",
            user.Email ?? string.Empty,
            year,
            month,
            ct);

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
        return RedirectToAction(nameof(Index));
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
            return RedirectToAction(nameof(Index));
        }

        if (!string.Equals(newPassword, confirmPassword, StringComparison.Ordinal))
        {
            TempData["ErrorMessage"] = "Yeni şifre ve tekrar alanı eşleşmiyor.";
            return RedirectToAction(nameof(Index));
        }

        var user = await _userManager.GetUserAsync(User);
        if (user == null) return RedirectToPage("/Account/Login", new { area = "Identity" });

        var result = await _userManager.ChangePasswordAsync(user, currentPassword, newPassword);
        if (!result.Succeeded)
        {
            TempData["ErrorMessage"] = string.Join(" ", result.Errors.Select(e => e.Description));
            return RedirectToAction(nameof(Index));
        }

        await _signInManager.RefreshSignInAsync(user);
        await _auditLog.LogAsync(
            user.UserName ?? user.Email ?? "User",
            "PasswordChanged",
            "UserProfile",
            user.Id,
            "Kullanıcı hesap şifresini güncelledi.");

        TempData["SuccessMessage"] = "Şifreniz başarıyla güncellendi.";
        return RedirectToAction(nameof(Index));
    }
}
