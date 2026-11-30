using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Nights.Data;
using Nights.Models.Entities;
using Nights.Services.Interfaces;

namespace Nights.Services.Implementations;

/// <summary>
/// Anı (Memory) yönetim servisi.
/// Performans & Mimari Kuralları:
/// - Tüm okuma sorguları: AsNoTracking + IQueryable filtresi (SQL tarafında WHERE/ORDER/TAKE).
/// - DTO/Projeksiyon: UI'a gönderilen anılarda hassas SubmitterIpHash çekilmez.
/// - Delete: Dosya sistemiyle birlikte kaldırılması gerektiğinden fiziksel silme yapılır.
/// </summary>
public class MemoryService : IMemoryService
{
    private readonly ApplicationDbContext _context;
    private readonly IImageService _imageService;
    private readonly IMemoryCache _cache;
    private readonly IAuditLogService _auditLogService;
    private readonly ILogger<MemoryService> _logger;
    private const string ApprovedMemoriesCacheKey = "cache_approved_memories";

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
            return await _context.Memories
                .AsNoTracking()
                .Where(m => m.IsApproved)
                .OrderByDescending(m => m.MemoryDate ?? m.CreatedAt)
                .Take(60)
                .Select(m => new Memory
                {
                    Id = m.Id,
                    Description = m.Description,
                    ImageFileName = m.ImageFileName,
                    IsApproved = m.IsApproved,
                    CreatedAt = m.CreatedAt,
                    MemoryDate = m.MemoryDate,
                    Location = m.Location,
                    SubmitterIpHash = string.Empty // Güvenlik & Projeksiyon: UI'a sızdırılmaz
                })
                .ToListAsync();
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
    /// <remarks>
    /// SQL tarafında TOP uygulanır. Dashboard'da in-memory .Take() kullanılmaz.
    /// </remarks>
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
    public async Task AddPendingMemoryAsync(string description, IFormFile file, string ipAddress, string? location = null, DateTime? memoryDate = null)
    {
        var safeFileName = await _imageService.ProcessAndSavePendingAsync(file);

        var ipHash = string.IsNullOrEmpty(ipAddress)
            ? "unknown"
            : Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(ipAddress)));

        var cleanLocation = string.IsNullOrWhiteSpace(location) ? null : location.Trim();
        if (cleanLocation != null && cleanLocation.Length > 100) cleanLocation = cleanLocation[..100];

        var safeDate = memoryDate.HasValue && memoryDate.Value.Year is >= 1950 and <= 2100
            ? DateTime.SpecifyKind(memoryDate.Value, DateTimeKind.Utc)
            : (DateTime?)null;

        var memory = new Memory
        {
            Description = description.Trim(),
            ImageFileName = safeFileName,
            IsApproved = false,
            CreatedAt = DateTime.UtcNow,
            MemoryDate = safeDate,
            Location = cleanLocation,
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
        await _context.SaveChangesAsync();

        _cache.Remove(ApprovedMemoriesCacheKey);
        _logger.LogInformation("[MemoryService] Anı onaylandı. MemoryId={Id}", id);
        return true;
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Soft-delete: Anı Çöp Kutusu'na taşınır (IsDeleted = true) ve fiziksel görsel dosyası
    /// uploads/trash/ karantina dizinine aktarılır. 30 gün içinde geri getirilebilir.
    /// </remarks>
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
    public async Task<(int pendingCount, int approvedCount)> GetCountsAsync()
    {
        var pending = await _context.Memories
            .AsNoTracking()
            .Where(m => !m.IsApproved)
            .CountAsync();

        var approved = await _context.Memories
            .AsNoTracking()
            .Where(m => m.IsApproved)
            .CountAsync();

        return (pending, approved);
    }
}
