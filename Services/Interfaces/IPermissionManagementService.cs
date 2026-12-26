using Nights.Models.ViewModels;

namespace Nights.Services.Interfaces;

/// <summary>
/// Yönetim paneli kullanıcı listesi, KPI özetleri, rol şablonları ve kullanıcı bazlı
/// granüler Permission-Based Authorization matrisini yöneten servis sözleşmesi.
/// </summary>
public interface IPermissionManagementService
{
    Task<AdminUsersMatrixPageViewModel> GetMatrixPageAsync(
        string actorUserId,
        bool actorIsSuperAdmin,
        CancellationToken ct = default);

    Task<(bool Success, string Message)> SaveUserPermissionsAsync(
        SaveUserPermissionMatrixInput input,
        string actorUserId,
        string actorUserName,
        bool actorIsSuperAdmin,
        CancellationToken ct = default);

    Task<(bool Success, bool IsLockedOut, string Message)> ToggleUserLockoutAsync(
        string targetUserId,
        string actorUserId,
        string actorUserName,
        bool actorIsSuperAdmin,
        CancellationToken ct = default);

    /// <summary>Hesabı askıya almadan bütün cihazlardaki oturumlarını kapatır.</summary>
    Task<(bool Success, string Message)> ForceSignOutAsync(
        string targetUserId, string actorUserId, string actorUserName, bool actorIsSuperAdmin, CancellationToken ct = default);

    /// <summary>Hesabı ve ona bağlı verileri kalıcı olarak siler.</summary>
    Task<(bool Success, string Message)> DeleteUserAsync(
        string targetUserId, string confirmation, string actorUserId, string actorUserName, bool actorIsSuperAdmin, CancellationToken ct = default);

    Task<(bool Success, string Message, string? ResetCode, string? TargetEmail)> GeneratePasswordResetTokenAsync(
        string targetUserId,
        string actorUserId,
        string actorUserName,
        bool actorIsSuperAdmin,
        CancellationToken ct = default);
}
