using Nights.Models.ViewModels;

namespace Nights.Services.Interfaces;

/// <summary>
/// Granüler kullanıcı, rol, modül yetki claim ve şifre sıfırlama yönetim servisi.
/// </summary>
public interface IUserService
{
    Task<List<UserPermissionViewModel>> GetUsersWithPermissionsAsync();
    Task<(bool success, bool hasAccess, string message)> ToggleNoteAccessAsync(string userId, string? performedBy = null);
    Task<(bool success, string message)> UpdateUserPermissionsAsync(
        UpdateUserPermissionsInputModel model,
        string actorUserId,
        string actorUserName,
        bool actorIsSuperAdmin,
        CancellationToken ct = default);
    Task<(bool success, string message, string? resetCode, string? targetEmail)> GeneratePasswordResetTokenAsync(
        string targetUserId,
        string actorUserId,
        string actorUserName,
        bool actorIsSuperAdmin,
        CancellationToken ct = default);
}
