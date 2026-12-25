using Nights.Infrastructure.Security;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Nights.Data;
using Nights.Models.Entities;
using Nights.Services.Interfaces;

namespace Nights.Services.Implementations;

/// <summary>
/// Günlük (Varaklar) Servisi: Public/HalfPrivate görünürlük, normalize etiketleme,
/// okuma süresi hesaplama, RSS feed kaynağı ve versiyonlu IMemoryCache.
/// </summary>
public partial class NoteService : INoteService
{
    private readonly ApplicationDbContext _context;
    private readonly IMemoryCache _cache;
    private readonly IAuditLogService _auditLogService;
    private readonly ILogger<NoteService> _logger;
    private const string NotesCacheTag = "cache_notes_version";

    [GeneratedRegex(@"[^a-z0-9çğıöşü-]")]
    private static partial Regex InvalidTagCharsRegex();

    public NoteService(
        ApplicationDbContext context,
        IMemoryCache cache,
        IAuditLogService auditLogService,
        ILogger<NoteService> logger)
    {
        _context = context;
        _cache = cache;
        _auditLogService = auditLogService;
        _logger = logger;
    }

    /// <summary>
    /// Kelime sayısına göre tahmini okuma süresini (dakika, en az 1 dk) hesaplar.
    /// </summary>
    public static int EstimateReadingMinutes(int wordCount)
        => Math.Max(1, (int)Math.Ceiling(Math.Max(0, wordCount) / 200.0));

    /// <summary>
    /// Tek bir etiketi güvenli, küçük harfli ve URL dostu biçime normalize eder.
    /// </summary>
    public static string? NormalizeSingleTag(string? rawTag)
    {
        if (string.IsNullOrWhiteSpace(rawTag)) return null;
        var clean = rawTag.Trim().TrimStart('#').ToLowerInvariant().Replace(' ', '-');
        clean = InvalidTagCharsRegex().Replace(clean, string.Empty).Trim('-');
        if (clean.Length < 2) return null;
        return clean.Length > 32 ? clean[..32] : clean;
    }

    /// <summary>
    /// Virgül veya boşlukla girilen etiket listesini normalize edip tekrarları kaldırır (en fazla 6 etiket).
    /// </summary>
    public static string NormalizeTags(string? rawTags)
    {
        if (string.IsNullOrWhiteSpace(rawTags)) return string.Empty;

        var parts = rawTags.Split([',', ';', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries);
        var set = new List<string>();
        foreach (var part in parts)
        {
            var norm = NormalizeSingleTag(part);
            if (norm != null && !set.Contains(norm, StringComparer.Ordinal))
            {
                set.Add(norm);
                if (set.Count >= 6) break;
            }
        }
        return string.Join(",", set);
    }

    public static IReadOnlyList<string> ParseTags(string? normalizedTags)
    {
        if (string.IsNullOrWhiteSpace(normalizedTags)) return Array.Empty<string>();
        return normalizedTags.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    public async Task<(List<Note> notes, int totalCount, int totalPages)> GetNotesPagedAsync(
        int page = 1, int pageSize = 15, bool includeHalfPrivate = false, string? tag = null)
    {
        if (page < 1) page = 1;
        if (pageSize < 1 || pageSize > 50) pageSize = 15;

        var normTag = NormalizeSingleTag(tag);
        var cacheVersion = GetCacheVersion();
        var scope = includeHalfPrivate ? "all" : "public";
        var cacheKey = $"notes_paged_{cacheVersion}_{scope}_{normTag ?? "none"}_{page}_{pageSize}";

        return await _cache.GetOrCreateAsync(cacheKey, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(10);

            var query = _context.Notes
                .AsNoTracking()
                .Where(n => !n.IsDeleted);

            if (!includeHalfPrivate)
            {
                query = query.Where(n => n.Visibility == NoteVisibility.Public);
            }

            if (normTag != null)
            {
                // Tam etiket eşleşmesi: ",tag," kontrolü ile kısmi alt-dize çakışmasını engeller
                var wrapped = $",{normTag},";
                query = query.Where(n => ("," + n.Tags + ",").Contains(wrapped));
            }

            var total = await query.CountAsync();

            var totalPages = (int)Math.Ceiling(total / (double)pageSize);
            if (totalPages < 1) totalPages = 1;

            var items = await query
                .OrderByDescending(n => n.IsPinned)
                .ThenByDescending(n => n.CreatedAt)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();

            return (items, total, totalPages);
        });
    }

    public async Task<List<string>> GetAvailableTagsAsync(bool includeHalfPrivate = false)
    {
        var cacheVersion = GetCacheVersion();
        var scope = includeHalfPrivate ? "all" : "public";
        var cacheKey = $"notes_tags_{cacheVersion}_{scope}";

        return await _cache.GetOrCreateAsync(cacheKey, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(15);

            var query = _context.Notes
                .AsNoTracking()
                .Where(n => !n.IsDeleted && n.Tags != "");

            if (!includeHalfPrivate)
            {
                query = query.Where(n => n.Visibility == NoteVisibility.Public);
            }

            var rawList = await query.Select(n => n.Tags).ToListAsync();
            return rawList
                .SelectMany(ParseTags)
                .Distinct(StringComparer.Ordinal)
                .OrderBy(t => t, StringComparer.Ordinal)
                .Take(40)
                .ToList();
        }) ?? new List<string>();
    }

    public async Task<List<Note>> GetPublicNotesForRssAsync(int count = 25)
    {
        var cacheVersion = GetCacheVersion();
        var cacheKey = $"notes_rss_public_{cacheVersion}_{count}";

        return await _cache.GetOrCreateAsync(cacheKey, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(15);
            return await _context.Notes
                .AsNoTracking()
                .Where(n => !n.IsDeleted && n.Visibility == NoteVisibility.Public)
                .OrderByDescending(n => n.CreatedAt)
                .Take(Math.Clamp(count, 1, 50))
                .ToListAsync();
        }) ?? new List<Note>();
    }

    public async Task<Note?> GetByIdAsync(int id)
    {
        return await _context.Notes
            .FirstOrDefaultAsync(n => n.Id == id && !n.IsDeleted);
    }

    public async Task<(bool success, string message, Note? note)> CreateNoteAsync(
        string title, string content, bool isPinned, NoteVisibility visibility, string? tags, string userId, string authorName, bool isAdmin)
    {
        title = title?.Trim() ?? string.Empty;
        content = content?.Trim() ?? string.Empty;

        if (string.IsNullOrWhiteSpace(title))
            return (false, "Not başlığı boş bırakılamaz.", null);

        if (string.IsNullOrWhiteSpace(content))
            return (false, "Not içeriği boş bırakılamaz.", null);

        var words = CountWords(content);
        if (!isAdmin && words > 280)
        {
            _logger.LogWarning("[NoteService] Kelime sınırı aşıldı. UserId={UserId}, Words={Words}", userId, words);
            return (false, $"İzin verilen kelime sınırını aştınız. Sizin için sınır 280 kelimedir (Girdiğiniz: {words} kelime).", null);
        }

        var safeVisibility = Enum.IsDefined(visibility) ? visibility : NoteVisibility.HalfPrivate;
        var normTags = NormalizeTags(tags);

        var note = new Note
        {
            Title = title,
            Content = content,
            UserId = userId,
            AuthorName = string.IsNullOrWhiteSpace(authorName) ? "Anonim" : authorName,
            IsAdminNote = isAdmin,
            IsPinned = isAdmin && isPinned,
            Visibility = safeVisibility,
            Tags = normTags,
            WordCount = words,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = null,
            IsDeleted = false
        };

        _context.Notes.Add(note);
        await _context.SaveChangesAsync();

        InvalidateCache();

        await _auditLogService.LogAsync(
            category: "NoteCreated",
            summary: $"Yeni varak (not) oluşturuldu: '{note.Title}' (#{note.Id}). Görünürlük: {safeVisibility}, Kelime: {words}.",
            targetEntityType: "Note",
            targetEntityId: note.Id.ToString(),
            logLevel: "Information",
            username: authorName,
            component: "NoteService");

        _logger.LogInformation("[NoteService] Yeni not oluşturuldu. NoteId={NoteId}, Visibility={Vis}, Tags={Tags}", note.Id, safeVisibility, normTags);
        return (true, "Notunuz başarıyla kaydedildi.", note);
    }

    public async Task<(bool success, string message)> UpdateNoteAsync(
        int id, string title, string content, bool isPinned, NoteVisibility visibility, string? tags, string userId, bool isAdmin)
    {
        var note = await _context.Notes.FirstOrDefaultAsync(n => n.Id == id && !n.IsDeleted);
        if (note == null)
            return (false, "Not bulunamadı.");

        if (!isAdmin && note.UserId != userId)
        {
            _logger.LogWarning("[NoteService] Yetkisiz düzenleme girişimi. NoteId={NoteId}, UserId={UserId}", id, userId);
            return (false, "Bu notu düzenleme yetkiniz bulunmuyor.");
        }

        title = title?.Trim() ?? string.Empty;
        content = content?.Trim() ?? string.Empty;

        if (string.IsNullOrWhiteSpace(title))
            return (false, "Not başlığı boş bırakılamaz.");

        if (string.IsNullOrWhiteSpace(content))
            return (false, "Not içeriği boş bırakılamaz.");

        var words = CountWords(content);
        if (!isAdmin && words > 280)
        {
            return (false, $"İzin verilen kelime sınırını aştınız. Sizin için sınır 280 kelimedir (Girdiğiniz: {words} kelime).");
        }

        note.Title = title;
        note.Content = content;
        note.WordCount = words;
        note.Tags = NormalizeTags(tags);
        note.Visibility = Enum.IsDefined(visibility) ? visibility : note.Visibility;
        if (isAdmin)
        {
            note.IsPinned = isPinned;
        }
        note.UpdatedAt = DateTime.UtcNow;

        await _context.SaveChangesAsync();
        InvalidateCache();

        await _auditLogService.LogAsync(
            category: "NoteUpdated",
            summary: $"Varak (not) güncellendi: '{note.Title}' (#{note.Id}). Görünürlük: {note.Visibility}, Kelime: {words}.",
            targetEntityType: "Note",
            targetEntityId: note.Id.ToString(),
            logLevel: "Information",
            component: "NoteService");

        _logger.LogInformation("[NoteService] Not güncellendi. NoteId={NoteId}, Visibility={Vis}", id, note.Visibility);
        return (true, "Not başarıyla güncellendi.");
    }

    public async Task<(bool success, string message)> DeleteNoteAsync(int id, string userId, bool isAdmin)
    {
        var note = await _context.Notes.FirstOrDefaultAsync(n => n.Id == id && !n.IsDeleted);
        if (note == null)
            return (false, "Not bulunamadı.");

        if (!isAdmin && note.UserId != userId)
        {
            _logger.LogWarning("[NoteService] Yetkisiz silme girişimi. NoteId={NoteId}, UserId={UserId}", id, userId);
            return (false, "Bu notu silme yetkiniz bulunmuyor.");
        }

        note.IsDeleted = true;
        note.DeletedAtUtc = DateTime.UtcNow;
        note.DeletedBy = string.IsNullOrWhiteSpace(userId) ? "System" : userId;
        note.UpdatedAt = DateTime.UtcNow;

        await _context.SaveChangesAsync();
        InvalidateCache();

        await _auditLogService.LogAsync(
            category: "ItemSoftDeleted",
            summary: $"Varak (not) silindi (çöp kutusuna taşındı): '{note.Title}' (#{note.Id}).",
            targetEntityType: "Note",
            targetEntityId: note.Id.ToString(),
            logLevel: "Warning",
            username: note.DeletedBy,
            component: "NoteService");

        _logger.LogInformation("[NoteService] Not soft-delete uygulandı. NoteId={NoteId}", id);
        return (true, "Not silindi.");
    }

    public async Task<int> GetTotalCountAsync()
    {
        return await _context.Notes
            .AsNoTracking()
            .Where(n => !n.IsDeleted)
            .CountAsync();
    }

    public int CountWords(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return 0;
        return text.Split([' ', '\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries).Length;
    }

    // ==================== OKUYUCU YORUMLARI & ADMİN MODERASYONU ====================

    public Task<List<NoteCommentDisplayDto>> GetApprovedCommentsForNoteAsync(int noteId, CancellationToken ct = default)
        => GetApprovedCommentsCoreAsync(noteId, null, ct);

    public Task<List<NoteCommentDisplayDto>> GetApprovedCommentsForArticleAsync(int articleNoteId, CancellationToken ct = default)
        => GetApprovedCommentsCoreAsync(null, articleNoteId, ct);

    private async Task<List<NoteCommentDisplayDto>> GetApprovedCommentsCoreAsync(int? noteId, int? articleNoteId, CancellationToken ct)
    {
        var query = _context.NoteComments.AsNoTracking().Where(c => c.IsApproved);
        if (noteId.HasValue) query = query.Where(c => c.NoteId == noteId.Value);
        else if (articleNoteId.HasValue) query = query.Where(c => c.ArticleNoteId == articleNoteId.Value);
        else return new List<NoteCommentDisplayDto>();

        var rows = await query.OrderByDescending(c => c.CreatedAtUtc).Take(100).ToListAsync(ct);
        if (rows.Count == 0) return new List<NoteCommentDisplayDto>();

        var userIds = rows.Where(r => !string.IsNullOrWhiteSpace(r.UserId)).Select(r => r.UserId!).Distinct().ToList();
        var avatars = userIds.Count > 0
            ? await _context.UserProfiles.AsNoTracking()
                .Where(p => userIds.Contains(p.UserId))
                .ToDictionaryAsync(p => p.UserId, p => p.AvatarKey, ct)
            : new Dictionary<string, string>();

        return rows.Select(c =>
        {
            AvatarCatalogItemDto? av = null;
            if (!string.IsNullOrWhiteSpace(c.UserId))
                av = ProfileService.ResolveAvatarInfo(avatars.GetValueOrDefault(c.UserId));

            return new NoteCommentDisplayDto
            {
                Id = c.Id,
                NoteId = c.NoteId,
                ArticleNoteId = c.ArticleNoteId,
                AuthorName = PublicName.Of(c.AuthorName),
                Content = c.Content,
                IsApproved = c.IsApproved,
                CreatedAtUtc = c.CreatedAtUtc,
                AvatarIcon = av?.Icon,
                AvatarBg = av?.BgGradient,
                AvatarImagePath = av?.ImagePath
            };
        }).ToList();
    }

    public async Task<(bool success, bool isApproved, string message, NoteCommentDisplayDto? comment)> AddCommentAsync(
        int? noteId, int? articleNoteId, string authorName, string content, string? userId, bool isAdmin, string? ipAddress, CancellationToken ct = default)
    {
        var cleanAuthor = (authorName ?? string.Empty).Trim();
        var cleanContent = (content ?? string.Empty).Trim();

        if (cleanAuthor.Length < 2 || cleanAuthor.Length > 80)
            return (false, false, "İsim 2 ile 80 karakter arasında olmalıdır.", null);

        if (cleanContent.Length < 3 || cleanContent.Length > 1000)
            return (false, false, "Yorum 3 ile 1000 karakter arasında olmalıdır.", null);

        string targetTitle;
        if (noteId.HasValue && noteId.Value > 0)
        {
            var note = await _context.Notes.AsNoTracking().FirstOrDefaultAsync(n => n.Id == noteId.Value && !n.IsDeleted, ct);
            if (note == null || note.Visibility != NoteVisibility.Public)
                return (false, false, "Yalnızca kamuya açık notlara yorum eklenebilir.", null);
            targetTitle = note.Title;
            articleNoteId = null;
        }
        else if (articleNoteId.HasValue && articleNoteId.Value > 0)
        {
            var article = await _context.ArticleNotes.AsNoTracking().FirstOrDefaultAsync(a => a.Id == articleNoteId.Value && !a.IsDeleted && a.IsPublished, ct);
            if (article == null)
                return (false, false, "Yayınlanmış yazı bulunamadı.", null);
            targetTitle = article.Title;
            noteId = null;
        }
        else
        {
            return (false, false, "Geçersiz yazı veya not hedefi.", null);
        }

        var entity = new NoteComment
        {
            NoteId = noteId,
            ArticleNoteId = articleNoteId,
            UserId = string.IsNullOrWhiteSpace(userId) ? null : userId,
            AuthorName = cleanAuthor,
            Content = cleanContent,
            IsApproved = isAdmin,
            CreatedAtUtc = DateTime.UtcNow,
            IpAddress = string.IsNullOrWhiteSpace(ipAddress) ? null : ipAddress.Trim()[..Math.Min(ipAddress.Trim().Length, 64)]
        };

        _context.NoteComments.Add(entity);
        await _context.SaveChangesAsync(ct);

        await _auditLogService.LogAsync(
            category: "NoteCommentCreated",
            summary: $"'{targetTitle}' altına yeni okuyucu yorumu bırakıldı (Yazar: {cleanAuthor}, Onay: {(isAdmin ? "Otomatik" : "Bekliyor")}).",
            targetEntityType: "NoteComment",
            targetEntityId: entity.Id.ToString(),
            logLevel: "Information",
            username: cleanAuthor,
            ipAddress: entity.IpAddress,
            component: "NoteService");

        AvatarCatalogItemDto? av = null;
        if (!string.IsNullOrWhiteSpace(userId))
        {
            var avKey = await _context.UserProfiles.AsNoTracking()
                .Where(p => p.UserId == userId)
                .Select(p => p.AvatarKey)
                .FirstOrDefaultAsync(ct);
            av = ProfileService.ResolveAvatarInfo(avKey);
        }

        var dto = new NoteCommentDisplayDto
        {
            Id = entity.Id,
            NoteId = entity.NoteId,
            ArticleNoteId = entity.ArticleNoteId,
            AuthorName = PublicName.Of(entity.AuthorName),
            Content = entity.Content,
            IsApproved = entity.IsApproved,
            CreatedAtUtc = entity.CreatedAtUtc,
            AvatarIcon = av?.Icon,
            AvatarBg = av?.BgGradient,
            AvatarImagePath = av?.ImagePath
        };

        var msg = isAdmin
            ? "Yorumunuz doğrudan yayınlandı."
            : "Yorumunuz alındı, yönetici onayından sonra yayınlanacaktır.";
        return (true, isAdmin, msg, dto);
    }

    public async Task<List<NoteCommentDisplayDto>> GetAllCommentsForAdminAsync(CancellationToken ct = default)
    {
        var rows = await _context.NoteComments
            .AsNoTracking()
            .Include(c => c.Note)
            .Include(c => c.ArticleNote)
            .OrderBy(c => c.IsApproved)
            .ThenByDescending(c => c.CreatedAtUtc)
            .Take(200)
            .ToListAsync(ct);

        return rows.Select(c => new NoteCommentDisplayDto
        {
            Id = c.Id,
            NoteId = c.NoteId,
            ArticleNoteId = c.ArticleNoteId,
            AuthorName = PublicName.Of(c.AuthorName),
            Content = c.Content,
            IsApproved = c.IsApproved,
            CreatedAtUtc = c.CreatedAtUtc,
            IsArticle = c.ArticleNoteId.HasValue,
            TargetTitle = c.ArticleNote != null ? c.ArticleNote.Title : (c.Note != null ? c.Note.Title : "Silinmiş İçerik"),
            TargetUrl = c.ArticleNote != null ? $"/yazilar/{c.ArticleNote.Slug}" : (c.Note != null ? $"/Notes/Detail/{c.Note.Id}" : "#")
        }).ToList();
    }

    public async Task<(bool success, string message)> ApproveCommentAsync(int commentId, string performedBy, CancellationToken ct = default)
    {
        var entity = await _context.NoteComments.FirstOrDefaultAsync(c => c.Id == commentId, ct);
        if (entity == null) return (false, "Yorum bulunamadı.");

        entity.IsApproved = true;
        await _context.SaveChangesAsync(ct);

        await _auditLogService.LogAsync(
            category: "NoteCommentApproved",
            summary: $"Yazı/not yorumu (#{commentId}, Yazar: {entity.AuthorName}) onaylandı.",
            targetEntityType: "NoteComment",
            targetEntityId: commentId.ToString(),
            logLevel: "Information",
            username: performedBy,
            component: "NoteService");

        return (true, "Yorum onaylanarak yayına alındı.");
    }

    public async Task<(bool success, string message)> DeleteCommentAsync(int commentId, string performedBy, CancellationToken ct = default)
    {
        var entity = await _context.NoteComments.FirstOrDefaultAsync(c => c.Id == commentId, ct);
        if (entity == null) return (false, "Yorum bulunamadı.");

        var author = entity.AuthorName;
        _context.NoteComments.Remove(entity);
        await _context.SaveChangesAsync(ct);

        await _auditLogService.LogAsync(
            category: "NoteCommentDeleted",
            summary: $"Yazı/not yorumu (#{commentId}, Yazar: {author}) kalıcı olarak silindi.",
            targetEntityType: "NoteComment",
            targetEntityId: commentId.ToString(),
            logLevel: "Warning",
            username: performedBy,
            component: "NoteService");

        return (true, "Yorum kalıcı olarak silindi.");
    }

    private int GetCacheVersion()
    {
        return _cache.GetOrCreate(NotesCacheTag, entry =>
        {
            entry.Priority = CacheItemPriority.NeverRemove;
            return 1;
        });
    }

    private void InvalidateCache()
    {
        var current = GetCacheVersion();
        _cache.Set(NotesCacheTag, current + 1);
    }
}
