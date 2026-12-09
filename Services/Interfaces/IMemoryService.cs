using Nights.Models.Entities;

namespace Nights.Services.Interfaces;

public interface IMemoryService
{
    /// <summary>Onaylanmış anıları döndürür (cache'li, en fazla 60).</summary>
    Task<List<Memory>> GetApprovedMemoriesAsync();

    /// <summary>Onay bekleyen tüm anıları döndürür (en yeni önce).</summary>
    Task<List<Memory>> GetPendingMemoriesAsync();

    /// <summary>Admin paneli için tüm onaylı anıları (cache bağımsız) döndürür.</summary>
    Task<List<Memory>> GetAllApprovedForAdminAsync();

    /// <summary>
    /// Dashboard'da gösterilmek üzere en son N adet onay bekleyen anıyı döndürür.
    /// SQL tarafında TOP/TAKE uygulanır — in-memory filtering yok.
    /// </summary>
    Task<List<Memory>> GetRecentPendingAsync(int count);

    Task<Memory?> GetByIdAsync(int id);

    Task AddPendingMemoryAsync(
        string description,
        IFormFile file,
        string ipAddress,
        string? location = null,
        DateTime? memoryDate = null,
        string? userId = null,
        string? authorName = null,
        string? title = null);

    Task<bool> ApproveAsync(int id);
    Task<bool> DeleteAsync(int id, string? deletedBy = null);

    // Admin Düzenleme & Kalıcı Silme
    Task<(bool Success, string Message)> AdminUpdateAsync(
        int id,
        string? title,
        string description,
        string? location,
        DateTime? memoryDate,
        bool isApproved,
        IFormFile? newFile,
        string performedBy);

    Task<(bool Success, string Message)> AdminHardDeleteAsync(int id, string performedBy);

    // Kullanıcı Kendi Anısını Düzenleme & Silme (IDOR Korumalı)
    Task<(bool Success, string Message)> UserUpdateOwnAsync(
        int id,
        string? title,
        string description,
        string? location,
        DateTime? memoryDate,
        IFormFile? newFile,
        string currentUserId,
        string currentUserName);

    Task<(bool Success, string Message)> UserDeleteOwnAsync(int id, string currentUserId, string currentUserName);

    // Anı Yorumları
    Task<Dictionary<int, List<MemoryComment>>> GetCommentsByMemoryIdsAsync(IEnumerable<int> memoryIds);
    Task<(bool Success, string Message, MemoryComment? Comment)> AddCommentAsync(int memoryId, string content, string userId, string authorName);
    Task<(bool Success, string Message)> DeleteCommentAsync(int commentId, string currentUserId, string currentUserName, bool isAdmin);

    Task<(int pendingCount, int approvedCount)> GetCountsAsync();
    Task<bool> IsApprovedImageAccessibleAsync(string fileName, CancellationToken ct = default);
    Task<Dictionary<string, string>> GetAvatarPathsByUserIdsAsync(IEnumerable<string> userIds, CancellationToken ct = default);
}
