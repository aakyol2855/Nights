using Nights.Infrastructure.Security;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Nights.Data;
using Nights.Models.Entities;
using Nights.Services.Interfaces;
using static Nights.Infrastructure.Ui;

namespace Nights.Services.Implementations;

/// <summary>
/// Anı (Memory) ve Yorum yönetim servisi.
/// Performans & Mimari Kuralları:
/// - Tüm okuma sorguları: AsNoTracking + IQueryable filtresi (SQL tarafında WHERE/ORDER/TAKE).
/// - DTO/Projeksiyon: UI'a gönderilen anılarda hassas SubmitterIpHash çekilmez.
/// - IDOR Koruması: Kullanıcı düzenleme/silme işlemlerinde sunucu tarafında UserId sahiplik kontrolü uygulanır.
/// </summary>
public class MemoryService : IMemoryService
{
    private readonly ApplicationDbContext _context;
    private readonly IImageService _imageService;
    private readonly IMemoryCache _cache;
    private readonly IAuditLogService _auditLogService;
    private readonly ILogger<MemoryService> _logger;
    private const int MaxPendingPerUser = 20;
    internal const string ApprovedMemoriesCacheKey = "cache_approved_memories";

    public MemoryService(
        ApplicationDbContext context,
        IImageService imageService,
        IMemoryCache cache,
        IAuditLogService auditLogService,
        ILogger<MemoryService> logger)
    {
        _context = context;
        _imageService = imageService;
        _cache = cache;
        _auditLogService = auditLogService;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task<List<Memory>> GetApprovedMemoriesAsync()
    {
        return await _cache.GetOrCreateAsync(ApprovedMemoriesCacheKey, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(30);

            // IQueryable: Tüm filtre SQL tarafında çalışır, AsNoTracking ve Projeksiyon ile IP gizlenir
            var list = await _context.Memories
                .AsNoTracking()
                .Where(m => m.IsApproved)
                .OrderByDescending(m => m.MemoryDate ?? m.CreatedAt)
                .Select(m => new Memory
                {
                    Id = m.Id,
                    Title = m.Title,
                    Description = m.Description,
                    ImageFileName = m.ImageFileName,
                    IsApproved = m.IsApproved,
                    CreatedAt = m.CreatedAt,
                    UpdatedAt = m.UpdatedAt,
                    MemoryDate = m.MemoryDate,
                    Location = m.Location,
                    UserId = m.UserId,
                    AuthorName = m.AuthorName,
                    SubmitterIpHash = string.Empty // Güvenlik & Projeksiyon: UI'a sızdırılmaz
                })
                .ToListAsync();

            // Eski kayıtlarda yazar adı olarak e-posta adresi duruyor olabilir
            foreach (var m in list.Where(m => !string.IsNullOrWhiteSpace(m.AuthorName)))
                m.AuthorName = PublicName.Of(m.AuthorName);
            return list;
        }) ?? new List<Memory>();
    }

    /// <inheritdoc/>
    public async Task<List<Memory>> GetPendingMemoriesAsync()
    {
        return await _context.Memories
            .AsNoTracking()
            .Where(m => !m.IsApproved)
            .OrderByDescending(m => m.CreatedAt)
            .ToListAsync();
    }

    /// <inheritdoc/>
    public async Task<List<Memory>> GetAllApprovedForAdminAsync()
    {
        return await _context.Memories
            .AsNoTracking()
            .Where(m => m.IsApproved)
            .OrderByDescending(m => m.CreatedAt)
            .ToListAsync();
    }

    /// <inheritdoc/>
    public async Task<List<Memory>> GetRecentPendingAsync(int count)
    {
        if (count < 1) count = 5;

        return await _context.Memories
            .AsNoTracking()
            .Where(m => !m.IsApproved)
            .OrderByDescending(m => m.CreatedAt)
            .Take(count)
            .ToListAsync();
    }

    /// <inheritdoc/>
    public async Task<Memory?> GetByIdAsync(int id)
    {
        return await _context.Memories.FindAsync(id);
    }

    /// <inheritdoc/>
    public async Task AddPendingMemoryAsync(
        string description,
        IFormFile file,
        string ipAddress,
        string? location = null,
        DateTime? memoryDate = null,
        string? userId = null,
        string? authorName = null,
        string? title = null)
    {
        // Onay bekleyen kayıtlarla disk ve onay listesi doldurulamasın
        if (!string.IsNullOrWhiteSpace(userId) &&
            await _context.Memories.CountAsync(m => !m.IsApproved && m.UserId == userId.Trim()) >= MaxPendingPerUser)
            throw new InvalidOperationException(T($"Onay bekleyen {MaxPendingPerUser} anınız var. Yenisini eklemeden önce onaylanmalarını bekleyin.", $"You have {MaxPendingPerUser} memories awaiting review. Please wait for them to be reviewed first."));

        var safeFileName = await _imageService.ProcessAndSavePendingAsync(file);

        var ipHash = string.IsNullOrEmpty(ipAddress)
            ? "unknown"
            : Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(ipAddress)));

        var cleanLocation = NormalizeOptionalText(location, 100);
        var cleanTitle = NormalizeOptionalText(title, 120);
        var cleanAuthor = NormalizeOptionalText(authorName, 120);
        var safeDate = NormalizeMemoryDate(memoryDate);

        var memory = new Memory
        {
            Title = cleanTitle,
            Description = description.Trim(),
            ImageFileName = safeFileName,
            IsApproved = false,
            CreatedAt = DateTime.UtcNow,
            MemoryDate = safeDate,
            Location = cleanLocation,
            UserId = string.IsNullOrWhiteSpace(userId) ? null : userId.Trim(),
            AuthorName = cleanAuthor,
            SubmitterIpHash = ipHash
        };

        _context.Memories.Add(memory);
        await _context.SaveChangesAsync();

        await _auditLogService.LogAsync(
            category: "MemorySubmitted",
            summary: $"Yeni anı gönderildi (onay bekliyor): #{memory.Id}. Dosya: {safeFileName}, Konum: {cleanLocation ?? "Belirtilmedi"}.",
            targetEntityType: "Memory",
            targetEntityId: memory.Id.ToString(),
            logLevel: "Information",
            username: cleanAuthor,
            ipAddress: ipAddress,
            component: "MemoryService");

        _logger.LogInformation("[MemoryService] Yeni anı beklemeye alındı. FileName={FileName}", safeFileName);
    }

    /// <inheritdoc/>
    public async Task<bool> ApproveAsync(int id)
    {
        var memory = await _context.Memories.FindAsync(id);
        if (memory == null) return false;

        var moved = await _imageService.ApproveImageAsync(memory.ImageFileName);
        if (!moved)
        {
            _logger.LogWarning("[MemoryService] Görsel taşıma başarısız. MemoryId={Id}, FileName={FileName}", id, memory.ImageFileName);
            return false;
        }

        memory.IsApproved = true;
        memory.UpdatedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync();

        _cache.Remove(ApprovedMemoriesCacheKey);
        _logger.LogInformation("[MemoryService] Anı onaylandı. MemoryId={Id}", id);
        return true;
    }

    /// <inheritdoc/>
    public async Task<bool> DeleteAsync(int id, string? deletedBy = null)
    {
        var memory = await _context.Memories.FindAsync(id);
        if (memory == null) return false;

        _imageService.MoveToTrash(memory.ImageFileName, isPending: !memory.IsApproved);

        memory.IsDeleted = true;
        memory.DeletedAtUtc = DateTime.UtcNow;
        memory.DeletedBy = string.IsNullOrWhiteSpace(deletedBy) ? "Admin" : deletedBy;
        await _context.SaveChangesAsync();

        if (memory.IsApproved)
        {
            _cache.Remove(ApprovedMemoriesCacheKey);
        }

        _logger.LogInformation("[MemoryService] Anı çöp kutusuna taşındı. MemoryId={Id}, DeletedBy={User}", id, memory.DeletedBy);
        return true;
    }

    /// <inheritdoc/>
    public async Task<(bool Success, string Message)> AdminUpdateAsync(
        int id,
        string? title,
        string description,
        string? location,
        DateTime? memoryDate,
        bool isApproved,
        IFormFile? newFile,
        string performedBy)
    {
        var memory = await _context.Memories.FindAsync(id);
        if (memory == null)
            return (false, "Düzenlenecek anı bulunamadı.");

        var cleanDesc = (description ?? string.Empty).Trim();
        if (cleanDesc.Length < 3 || cleanDesc.Length > 280)
            return (false, T("Açıklama 3 ile 280 karakter arasında olmalıdır.", "The description must be 3 to 280 characters."));

        var wasApproved = memory.IsApproved;
        var oldFileName = memory.ImageFileName;

        if (newFile != null && newFile.Length > 0)
        {
            var newSafeFile = await _imageService.ProcessAndSaveAsync(newFile, saveToApproved: isApproved);
            _imageService.DeleteImage(oldFileName, isPending: !wasApproved);
            memory.ImageFileName = newSafeFile;
        }
        else if (wasApproved != isApproved)
        {
            var moved = isApproved
                ? await _imageService.ApproveImageAsync(oldFileName)
                : await _imageService.MoveApprovedToPendingAsync(oldFileName);

            if (!moved)
                return (false, "Anı görseli hedef klasöre taşınamadı; dosya sisteminde bulunamadı.");
        }

        memory.Title = NormalizeOptionalText(title, 120);
        memory.Description = cleanDesc;
        memory.Location = NormalizeOptionalText(location, 100);
        memory.MemoryDate = NormalizeMemoryDate(memoryDate);
        memory.IsApproved = isApproved;
        memory.UpdatedAt = DateTime.UtcNow;

        await _context.SaveChangesAsync();
        _cache.Remove(ApprovedMemoriesCacheKey);

        await _auditLogService.LogAsync(
            category: "MemoryUpdated",
            summary: $"Yönetici anı #{memory.Id} kaydını güncelledi. Durum: {(isApproved ? "Onaylı" : "Onay Bekliyor")}.",
            targetEntityType: "Memory",
            targetEntityId: memory.Id.ToString(),
            logLevel: "Information",
            username: performedBy,
            component: "MemoryService");

        return (true, "Anı başarıyla güncellendi.");
    }

    /// <inheritdoc/>
    public async Task<(bool Success, string Message)> AdminHardDeleteAsync(int id, string performedBy)
    {
        var memory = await _context.Memories
            .Include(m => m.Comments)
            .FirstOrDefaultAsync(m => m.Id == id);

        if (memory == null)
            return (false, "Silinecek anı bulunamadı.");

        var fileName = memory.ImageFileName;
        var wasPending = !memory.IsApproved;

        // Hem fiziksel görsel dosyasını hem de veritabanı kaydını güvenli şekilde temizle
        _imageService.DeleteImage(fileName, isPending: wasPending);
        _imageService.DeleteImage(fileName, isPending: !wasPending);

        _context.Memories.Remove(memory);
        await _context.SaveChangesAsync();
        _cache.Remove(ApprovedMemoriesCacheKey);

        await _auditLogService.LogAsync(
            category: "ItemHardDeleted",
            summary: $"Yönetici anı #{id} kaydını ve fiziksel görsel dosyasını ({fileName}) kalıcı olarak sildi.",
            targetEntityType: "Memory",
            targetEntityId: id.ToString(),
            logLevel: "Warning",
            username: performedBy,
            component: "MemoryService");

        return (true, "Anı ve fiziksel görsel dosyası kalıcı olarak silindi.");
    }

    /// <inheritdoc/>
    public async Task<(bool Success, string Message)> UserUpdateOwnAsync(
        int id,
        string? title,
        string description,
        string? location,
        DateTime? memoryDate,
        IFormFile? newFile,
        string currentUserId,
        string currentUserName)
    {
        if (string.IsNullOrWhiteSpace(currentUserId))
            return (false, T("Bu işlem için oturum açmanız gerekmektedir.", "Please sign in to do this."));

        var memory = await _context.Memories.FindAsync(id);
        if (memory == null)
            return (false, T("Anı bulunamadı.", "Memory not found."));

        // IDOR Koruması: Yalnızca anının sahibi düzenleyebilir
        if (!string.Equals(memory.UserId, currentUserId, StringComparison.Ordinal))
        {
            await _auditLogService.LogAsync(
                category: "SecurityWarning",
                summary: $"Yetkisiz anı düzenleme girişimi (IDOR) engellendi. MemoryId={id}",
                targetEntityType: "Memory",
                targetEntityId: id.ToString(),
                logLevel: "Security",
                username: currentUserName,
                component: "MemoryService");
            return (false, T("Yalnızca kendi yüklediğiniz anıları düzenleyebilirsiniz.", "You can only edit your own memories."));
        }

        var cleanDesc = (description ?? string.Empty).Trim();
        if (cleanDesc.Length < 3 || cleanDesc.Length > 280)
            return (false, T("Açıklama 3 ile 280 karakter arasında olmalıdır.", "The description must be 3 to 280 characters."));

        var wasApproved = memory.IsApproved;
        var oldFileName = memory.ImageFileName;

        // Güvenlik & Moderasyon Kuralı: Metin veya görsel güncellendiğinde anı tekrar yönetici onayına (pending) alınır
        if (newFile != null && newFile.Length > 0)
        {
            var newSafeFile = await _imageService.ProcessAndSavePendingAsync(newFile);
            _imageService.DeleteImage(oldFileName, isPending: !wasApproved);
            memory.ImageFileName = newSafeFile;
        }
        else if (wasApproved)
        {
            await _imageService.MoveApprovedToPendingAsync(oldFileName);
        }

        memory.Title = NormalizeOptionalText(title, 120);
        memory.Description = cleanDesc;
        memory.Location = NormalizeOptionalText(location, 100);
        memory.MemoryDate = NormalizeMemoryDate(memoryDate);
        memory.IsApproved = false;
        memory.UpdatedAt = DateTime.UtcNow;

        await _context.SaveChangesAsync();
        _cache.Remove(ApprovedMemoriesCacheKey);

        await _auditLogService.LogAsync(
            category: "MemoryUpdated",
            summary: $"Kullanıcı kendi anısını (#{memory.Id}) güncelledi; kayıt tekrar yönetici onayına alındı.",
            targetEntityType: "Memory",
            targetEntityId: memory.Id.ToString(),
            logLevel: "Information",
            username: currentUserName,
            component: "MemoryService");

        return (true, T("Anınız güncellendi ve güvenlik moderasyonu için yeniden onay kuyruğuna alındı.", "Your memory was updated and sent back for review."));
    }

    /// <inheritdoc/>
    public async Task<(bool Success, string Message)> UserDeleteOwnAsync(int id, string currentUserId, string currentUserName)
    {
        if (string.IsNullOrWhiteSpace(currentUserId))
            return (false, T("Bu işlem için oturum açmanız gerekmektedir.", "Please sign in to do this."));

        var memory = await _context.Memories.FindAsync(id);
        if (memory == null)
            return (false, T("Anı bulunamadı.", "Memory not found."));

        // IDOR Koruması: Yalnızca anının sahibi silebilir
        if (!string.Equals(memory.UserId, currentUserId, StringComparison.Ordinal))
        {
            await _auditLogService.LogAsync(
                category: "SecurityWarning",
                summary: $"Yetkisiz anı silme girişimi (IDOR) engellendi. MemoryId={id}",
                targetEntityType: "Memory",
                targetEntityId: id.ToString(),
                logLevel: "Security",
                username: currentUserName,
                component: "MemoryService");
            return (false, T("Yalnızca kendi yüklediğiniz anıları silebilirsiniz.", "You can only delete your own memories."));
        }

        _imageService.MoveToTrash(memory.ImageFileName, isPending: !memory.IsApproved);

        memory.IsDeleted = true;
        memory.DeletedAtUtc = DateTime.UtcNow;
        memory.DeletedBy = string.IsNullOrWhiteSpace(currentUserName) ? currentUserId : currentUserName;
        await _context.SaveChangesAsync();
        _cache.Remove(ApprovedMemoriesCacheKey);

        await _auditLogService.LogAsync(
            category: "ItemSoftDeleted",
            summary: $"Kullanıcı kendi anısını (#{memory.Id}) sildi (Çöp Kutusu'na taşındı).",
            targetEntityType: "Memory",
            targetEntityId: memory.Id.ToString(),
            logLevel: "Information",
            username: currentUserName,
            component: "MemoryService");

        return (true, T("Anınız başarıyla silindi.", "Your memory was deleted."));
    }

    /// <inheritdoc/>
    public async Task<Dictionary<int, List<MemoryComment>>> GetCommentsByMemoryIdsAsync(IEnumerable<int> memoryIds)
    {
        var ids = memoryIds.Distinct().ToList();
        if (ids.Count == 0)
            return new Dictionary<int, List<MemoryComment>>();

        var comments = await _context.MemoryComments
            .AsNoTracking()
            .Where(c => ids.Contains(c.MemoryId))
            .OrderBy(c => c.CreatedAtUtc)
            .ToListAsync();

        return comments
            .GroupBy(c => c.MemoryId)
            .ToDictionary(g => g.Key, g => g.ToList());
    }

    /// <inheritdoc/>
    public async Task<(bool Success, string Message, MemoryComment? Comment)> AddCommentAsync(
        int memoryId,
        string content,
        string userId,
        string authorName)
    {
        if (string.IsNullOrWhiteSpace(userId))
            return (false, T("Yorum yapmak için giriş yapmalısınız.", "Sign in to comment."), null);

        var cleanContent = (content ?? string.Empty).Trim();
        if (cleanContent.Length < 2 || cleanContent.Length > 500)
            return (false, T("Yorum 2 ile 500 karakter arasında olmalıdır.", "A comment must be 2 to 500 characters."), null);

        var memoryExists = await _context.Memories
            .AsNoTracking()
            .AnyAsync(m => m.Id == memoryId && m.IsApproved);

        if (!memoryExists)
            return (false, T("Onaylı anı bulunamadı.", "This memory was not found."), null);

        var cleanAuthor = string.IsNullOrWhiteSpace(authorName) ? "Üye" : authorName.Trim();
        if (cleanAuthor.Length > 120) cleanAuthor = cleanAuthor[..120];

        var comment = new MemoryComment
        {
            MemoryId = memoryId,
            UserId = userId.Trim(),
            AuthorName = cleanAuthor,
            Content = cleanContent,
            CreatedAtUtc = DateTime.UtcNow,
            IsDeleted = false
        };

        _context.MemoryComments.Add(comment);
        await _context.SaveChangesAsync();

        await _auditLogService.LogAsync(
            category: "MemoryCommentCreated",
            summary: $"Anı #{memoryId} altına yeni yorum eklendi (Yorum #{comment.Id}).",
            targetEntityType: "MemoryComment",
            targetEntityId: comment.Id.ToString(),
            logLevel: "Information",
            username: cleanAuthor,
            component: "MemoryService");

        return (true, "Yorumunuz eklendi.", comment);
    }

    /// <inheritdoc/>
    public async Task<(bool Success, string Message)> DeleteCommentAsync(
        int commentId,
        string currentUserId,
        string currentUserName,
        bool isAdmin)
    {
        var comment = await _context.MemoryComments.FirstOrDefaultAsync(c => c.Id == commentId);
        if (comment == null)
            return (false, T("Yorum bulunamadı.", "Comment not found."));

        if (!isAdmin && !string.Equals(comment.UserId, currentUserId, StringComparison.Ordinal))
        {
            await _auditLogService.LogAsync(
                category: "SecurityWarning",
                summary: $"Yetkisiz yorum silme girişimi (IDOR) engellendi. CommentId={commentId}",
                targetEntityType: "MemoryComment",
                targetEntityId: commentId.ToString(),
                logLevel: "Security",
                username: currentUserName,
                component: "MemoryService");
            return (false, "Bu yorumu silme yetkiniz bulunmuyor.");
        }

        comment.IsDeleted = true;
        comment.DeletedAtUtc = DateTime.UtcNow;
        comment.DeletedBy = string.IsNullOrWhiteSpace(currentUserName) ? currentUserId : currentUserName;
        await _context.SaveChangesAsync();

        await _auditLogService.LogAsync(
            category: "MemoryCommentDeleted",
            summary: $"Anı #{comment.MemoryId} yorumu (#{comment.Id}) silindi.",
            targetEntityType: "MemoryComment",
            targetEntityId: comment.Id.ToString(),
            logLevel: "Information",
            username: currentUserName,
            component: "MemoryService");

        return (true, "Yorum silindi.");
    }

    /// <inheritdoc/>
    public async Task<(int pendingCount, int approvedCount)> GetCountsAsync()
    {
        var pending = await _context.Memories
            .AsNoTracking()
            .CountAsync(m => !m.IsApproved);

        var approved = await _context.Memories
            .AsNoTracking()
            .CountAsync(m => m.IsApproved);

        return (pending, approved);
    }

    /// <inheritdoc/>
    public async Task<bool> IsApprovedImageAccessibleAsync(string fileName, CancellationToken ct = default)
    {
        var safeName = Path.GetFileName(fileName);
        if (string.IsNullOrWhiteSpace(safeName) || safeName is "." or "..")
            return false;

        return await _context.Memories
            .AsNoTracking()
            .AnyAsync(m => !m.IsDeleted && m.IsApproved && m.ImageFileName == safeName, ct);
    }

    /// <inheritdoc/>
    public async Task<Dictionary<string, string>> GetAvatarPathsByUserIdsAsync(IEnumerable<string> userIds, CancellationToken ct = default)
    {
        var ids = userIds
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Select(id => id.Trim())
            .Distinct(StringComparer.Ordinal)
            .ToList();

        if (ids.Count == 0)
            return new Dictionary<string, string>(StringComparer.Ordinal);

        var storedKeys = await _context.UserProfiles
            .AsNoTracking()
            .Where(p => ids.Contains(p.UserId))
            .ToDictionaryAsync(p => p.UserId, p => p.AvatarKey, ct);

        var result = new Dictionary<string, string>(ids.Count, StringComparer.Ordinal);
        foreach (var id in ids)
        {
            storedKeys.TryGetValue(id, out var key);
            result[id] = ProfileService.ResolveAvatarInfo(key).ImagePath;
        }

        return result;
    }

    private static string? NormalizeOptionalText(string? value, int maxLen)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var clean = value.Trim();
        return clean.Length > maxLen ? clean[..maxLen] : clean;
    }

    private static DateTime? NormalizeMemoryDate(DateTime? memoryDate)
    {
        return memoryDate.HasValue && memoryDate.Value.Year is >= 1950 and <= 2100
            ? DateTime.SpecifyKind(memoryDate.Value, DateTimeKind.Utc)
            : null;
    }
}
