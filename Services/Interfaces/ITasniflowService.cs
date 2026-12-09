using Microsoft.AspNetCore.Http;
using Nights.Models.ViewModels;

namespace Nights.Services.Interfaces;

public interface ITasniflowService
{
    Task<TasniflowWorkspaceViewModel> GetWorkspaceAsync(string userId, string fallbackUserName, string fallbackEmail, CancellationToken ct = default);

    // Liste İşlemleri
    Task<(bool Success, string Message, TasniflowListDto? List)> CreateListAsync(string userId, string name, CancellationToken ct = default);
    Task<(bool Success, string Message, TasniflowListDto? List)> RenameListAsync(string userId, int listId, string newName, CancellationToken ct = default);
    Task<(bool Success, string Message)> DeleteListAsync(string userId, int listId, CancellationToken ct = default);
    Task<(bool Success, string Message)> ReorderListsAsync(string userId, IReadOnlyList<int> orderedIds, CancellationToken ct = default);
    Task SaveSelectedListAsync(string userId, string listKey, CancellationToken ct = default);

    // Görev & Canlı Sayaç (Kronometre) İşlemleri
    Task<(bool Success, string Message, TasniflowTaskDto? Task)> CreateTaskAsync(string userId, TasniflowTaskSaveInput input, CancellationToken ct = default);
    Task<(bool Success, string Message, TasniflowTaskDto? Task)> UpdateTaskAsync(string userId, TasniflowTaskSaveInput input, CancellationToken ct = default);
    Task<(bool Success, string Message, TasniflowTaskDto? Task)> ToggleTaskCompletionAsync(string userId, int taskId, bool completed, CancellationToken ct = default);
    Task<(bool Success, string Message, TasniflowTaskDto? Task)> ToggleTaskTimerAsync(string userId, int taskId, CancellationToken ct = default);
    Task<(bool Success, string Message, TasniflowTaskDto? Task)> AdjustTaskProgressAsync(string userId, int taskId, int delta, CancellationToken ct = default);
    Task<(bool Success, string Message)> DeleteTaskAsync(string userId, int taskId, CancellationToken ct = default);
    Task<(bool Success, string Message)> ReorderTasksAsync(string userId, IReadOnlyList<int> orderedIds, CancellationToken ct = default);

    // Kullanıcı Profil & Avatar İşlemleri
    Task<(bool Success, string Message, string? AvatarUrl)> UpdateAvatarFileAsync(string userId, IFormFile file, CancellationToken ct = default);
    Task<(bool Success, string Message, string? AvatarUrl)> UpdateAvatarUrlAsync(string userId, string imageUrl, CancellationToken ct = default);
    Task<(bool Success, string Message, string? FallbackAvatarUrl)> RemoveAvatarAsync(string userId, CancellationToken ct = default);
    Task<(byte[] Bytes, string ContentType)?> GetUserAvatarBytesAsync(string userId, CancellationToken ct = default);
    Task<(bool Success, string Message, string DisplayName)> UpdateProfileSettingsAsync(string userId, TasniflowProfileSettingsInput input, CancellationToken ct = default);
}
