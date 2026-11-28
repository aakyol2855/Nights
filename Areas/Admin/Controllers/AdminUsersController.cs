using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Nights.Infrastructure.Security;
using Nights.Models.ViewModels;
using Nights.Services.Interfaces;

namespace Nights.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Policy = DivanPermissions.PolicyManageUsers)]
public class AdminUsersController : Controller
{
    private readonly IUserService _userService;
    private readonly ILogger<AdminUsersController> _logger;

    public AdminUsersController(IUserService userService, ILogger<AdminUsersController> logger)
    {
        _userService = userService;
        _logger = logger;
    }

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        _logger.LogInformation("[AdminUsersController] Kullanıcı ve granüler yetki listesi talep edildi.");
        var list = await _userService.GetUsersWithPermissionsAsync();
        ViewBag.IsCurrentSuperAdmin = DivanPermissions.IsSuperAdmin(User);
        return View(list);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleNoteAccess(string userId)
    {
        if (string.IsNullOrWhiteSpace(userId))
        {
            return Json(new { success = false, message = "Geçersiz kullanıcı kimliği." });
        }

        var (success, hasAccess, message) = await _userService.ToggleNoteAccessAsync(userId, User.Identity?.Name);
        return Json(new { success, hasAccess, message });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdatePermissions([FromForm] UpdateUserPermissionsInputModel model, CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            return Json(new { success = false, message = "Geçersiz yetki güncelleme verisi." });
        }

        var actorUserId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
        var actorUserName = User.Identity?.Name ?? "Admin";
        var actorIsSuperAdmin = DivanPermissions.IsSuperAdmin(User);

        var (success, message) = await _userService.UpdateUserPermissionsAsync(
            model, actorUserId, actorUserName, actorIsSuperAdmin, ct);

        return Json(new { success, message });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> GenerateResetLink(string userId, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(userId))
        {
            return Json(new { success = false, message = "Geçersiz kullanıcı kimliği." });
        }

        var actorUserId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
        var actorUserName = User.Identity?.Name ?? "Admin";
        var actorIsSuperAdmin = DivanPermissions.IsSuperAdmin(User);

        var (success, message, resetCode, targetEmail) = await _userService.GeneratePasswordResetTokenAsync(
            userId, actorUserId, actorUserName, actorIsSuperAdmin, ct);

        if (!success || string.IsNullOrWhiteSpace(resetCode) || string.IsNullOrWhiteSpace(targetEmail))
        {
            return Json(new { success = false, message });
        }

        var resetUrl = Url.Page(
            "/Account/ResetPassword",
            pageHandler: null,
            values: new { area = "Identity", email = targetEmail, code = resetCode },
            protocol: Request.Scheme);

        return Json(new { success = true, message, resetUrl });
    }
}
