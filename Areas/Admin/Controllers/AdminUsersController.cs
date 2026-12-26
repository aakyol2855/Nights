using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Nights.Infrastructure.Security;
using Nights.Models.ViewModels;
using Nights.Security;
using Nights.Services.Interfaces;

namespace Nights.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Policy = Permissions.Admin.Access)]
[Authorize(Policy = Permissions.Admin.UsersManage)]
public class AdminUsersController : Controller
{
    private readonly IPermissionManagementService _permissionService;
    private readonly ILogger<AdminUsersController> _logger;

    public AdminUsersController(
        IPermissionManagementService permissionService,
        ILogger<AdminUsersController> logger)
    {
        _permissionService = permissionService;
        _logger = logger;
    }

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var actorUserId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
        var actorIsSuperAdmin = DivanPermissions.IsSuperAdmin(User);

        _logger.LogInformation("[AdminUsersController] Kullanıcı ve granüler yetki matrisi sayfası açıldı.");
        var vm = await _permissionService.GetMatrixPageAsync(actorUserId, actorIsSuperAdmin, ct);
        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveMatrix([FromForm] SaveUserPermissionMatrixInput input, CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            return Json(new { success = false, message = "Geçersiz yetki matrisi verisi." });
        }

        var actorUserId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
        var actorUserName = User.Identity?.Name ?? "Admin";
        var actorIsSuperAdmin = DivanPermissions.IsSuperAdmin(User);

        var (success, message) = await _permissionService.SaveUserPermissionsAsync(
            input, actorUserId, actorUserName, actorIsSuperAdmin, ct);

        return Json(new { success, message });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleLockout([FromForm] string userId, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(userId))
        {
            return Json(new { success = false, message = "Geçersiz kullanıcı kimliği." });
        }

        var actorUserId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
        var actorUserName = User.Identity?.Name ?? "Admin";
        var actorIsSuperAdmin = DivanPermissions.IsSuperAdmin(User);

        var (success, isLockedOut, message) = await _permissionService.ToggleUserLockoutAsync(
            userId, actorUserId, actorUserName, actorIsSuperAdmin, ct);

        return Json(new { success, isLockedOut, message });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> GenerateResetLink([FromForm] string userId, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(userId))
        {
            return Json(new { success = false, message = "Geçersiz kullanıcı kimliği." });
        }

        var actorUserId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
        var actorUserName = User.Identity?.Name ?? "Admin";
        var actorIsSuperAdmin = DivanPermissions.IsSuperAdmin(User);

        var (success, message, resetCode, targetEmail) = await _permissionService.GeneratePasswordResetTokenAsync(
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

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ForceSignOut([FromForm] string userId, CancellationToken ct)
    {
        var (success, message) = await _permissionService.ForceSignOutAsync(
            userId, User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty, User.Identity?.Name ?? "Admin", DivanPermissions.IsSuperAdmin(User), ct);
        return Json(new { success, message });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteUser([FromForm] string userId, [FromForm] string confirmation, CancellationToken ct)
    {
        var (success, message) = await _permissionService.DeleteUserAsync(
            userId, confirmation, User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty, User.Identity?.Name ?? "Admin", DivanPermissions.IsSuperAdmin(User), ct);
        return Json(new { success, message });
    }
}
