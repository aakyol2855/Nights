using Nights.Infrastructure.Security;
using System.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Nights.Data;
using Nights.Models.Entities;
using Nights.Models.ViewModels;
using Nights.Services.Interfaces;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Webp;
using SixLabors.ImageSharp.Processing;
using static Nights.Infrastructure.Ui;

namespace Nights.Services.Implementations;

public sealed class TasniflowService : ITasniflowService
{
    private readonly ApplicationDbContext _context;
    private readonly UserManager<IdentityUser> _userManager;
    private readonly ILogger<TasniflowService> _logger;
    private readonly string _avatarsDir;

    private const long MaxAvatarSizeBytes = 5 * 1024 * 1024; // 5 MB
    private static readonly string[] AllowedAvatarExtensions = [".jpg", ".jpeg", ".png", ".gif", ".webp"];
    private static readonly string[] AllowedAvatarContentTypes = ["image/jpeg", "image/jpg", "image/png", "image/gif", "image/webp"];

    private static readonly string[] DefaultSuggestions =
    [
        "Kişisel",
        "İş",
        "Projeler",
        "Eğitim",
        "Alışveriş",
        "Sağlık",
        "Acil",
        "Planlanan"
    ];

    public TasniflowService(
        ApplicationDbContext context,
        UserManager<IdentityUser> userManager,
        IWebHostEnvironment env,
        ILogger<TasniflowService> logger)
    {
        _context = context;
        _userManager = userManager;
        _logger = logger;
        _avatarsDir = Path.GetFullPath(Path.Combine(env.ContentRootPath, "Storage", "uploads", "avatars"));
        Directory.CreateDirectory(_avatarsDir);
    }

    public async Task<TasniflowWorkspaceViewModel> GetWorkspaceAsync(
        string userId,
        string fallbackUserName,
        string fallbackEmail,
        CancellationToken ct = default)
    {
        var profile = await GetOrCreateProfileAsync(userId, fallbackUserName, ct);

        var lists = await _context.TasniflowLists
            .AsNoTracking()
            .Where(l => l.UserId == userId)
            .OrderBy(l => l.DisplayOrder)
            .ThenBy(l => l.Id)
            .ToListAsync(ct);

        await ResetDailyTasksIfNeededAsync(userId, ct);

        var tasks = await _context.TasniflowTasks
            .AsNoTracking()
            .Where(t => t.UserId == userId)
            .OrderBy(t => t.DisplayOrder)
            .ThenBy(t => t.Id)
            .ToListAsync(ct);

        var listNameMap = lists.ToDictionary(l => l.Id, l => l.Name);
        var taskCountByList = tasks
            .Where(t => !t.IsCompleted && t.ListId.HasValue)
            .GroupBy(t => t.ListId!.Value)
            .ToDictionary(g => g.Key, g => g.Count());

        var listDtos = lists.Select(l => new TasniflowListDto
        {
            Id = l.Id,
            Name = l.Name,
            Order = l.DisplayOrder,
            TaskCount = taskCountByList.GetValueOrDefault(l.Id, 0),
            CreatedAtIso = DateTime.SpecifyKind(l.CreatedAtUtc, DateTimeKind.Utc).ToString("O")
        }).ToList();

        var taskDtos = tasks.Select(t => MapTaskDto(t, t.ListId.HasValue ? listNameMap.GetValueOrDefault(t.ListId.Value) : null)).ToList();

        var totalTasks = taskDtos.Count;
        var completedTasks = taskDtos.Count(t => t.Completed);
        var ongoingTasks = taskDtos.Count(t => t.Status == "ongoing");
        var pendingTasks = taskDtos.Count(t => !t.Completed && t.Status == "pending");
        var importantTasks = taskDtos.Count(t => !t.Completed && t.IsImportant);
        var dailyTasks = taskDtos.Count(t => t.IsDaily);
        var emptyLists = listDtos.Count(l => l.TaskCount == 0);
        var mostActiveList = listDtos.Where(l => l.TaskCount > 0).OrderByDescending(l => l.TaskCount).FirstOrDefault();

        var displayName = !string.IsNullOrWhiteSpace(profile.DisplayName)
            ? profile.DisplayName
            : (!string.IsNullOrWhiteSpace(fallbackUserName) ? fallbackUserName : "Kullanıcı");

        // Son seçilen liste geçerliliğini doğrula
        var selectedKey = profile.LastSelectedListKey;
        if (selectedKey is not ("all" or "important" or "daily") &&
            (!int.TryParse(selectedKey, out var parsedListId) || !listNameMap.ContainsKey(parsedListId)))
        {
            selectedKey = "all";
        }

        var characterAvatarPath = await ResolveCharacterAvatarPathAsync(userId, ct);

        return new TasniflowWorkspaceViewModel
        {
            UserId = userId,
            DisplayName = displayName,
            Email = fallbackEmail,
            Initials = BuildInitials(displayName),
            AvatarUrl = ResolveAvatarUrl(profile, characterAvatarPath),
            LastSelectedListKey = selectedKey,
            Lists = listDtos,
            Tasks = taskDtos,
            Stats = new TasniflowStatsDto
            {
                TotalTasks = totalTasks,
                CompletedTasks = completedTasks,
                OngoingTasks = ongoingTasks,
                PendingTasks = pendingTasks,
                ImportantTasks = importantTasks,
                DailyTasks = dailyTasks,
                CompletionRate = totalTasks > 0 ? (int)Math.Round(completedTasks * 100.0 / totalTasks) : 0,
                TotalLists = listDtos.Count,
                EmptyLists = emptyLists,
                MostActiveListId = mostActiveList?.Id
            },
            ListSuggestions = DefaultSuggestions.ToList()
        };
    }

    // ==================== LİSTE İŞLEMLERİ ====================

    public async Task<(bool Success, string Message, TasniflowListDto? List)> CreateListAsync(
        string userId,
        string name,
        CancellationToken ct = default)
    {
        var trimmed = (name ?? string.Empty).Trim();
        var validationError = ValidateListName(trimmed);
        if (validationError != null)
            return (false, validationError, null);

        var exists = await _context.TasniflowLists
            .AsNoTracking()
            .AnyAsync(l => l.UserId == userId && l.Name.ToLower() == trimmed.ToLower(), ct);

        if (exists)
            return (false, "Bu isimde bir listeniz zaten mevcut.", null);

        var entity = new TasniflowList
        {
            UserId = userId,
            Name = trimmed,
            DisplayOrder = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            CreatedAtUtc = DateTime.UtcNow
        };

        _context.TasniflowLists.Add(entity);
        await _context.SaveChangesAsync(ct);

        return (true, T("Liste oluşturuldu.", "List created."), new TasniflowListDto
        {
            Id = entity.Id,
            Name = entity.Name,
            Order = entity.DisplayOrder,
            TaskCount = 0,
            CreatedAtIso = DateTime.SpecifyKind(entity.CreatedAtUtc, DateTimeKind.Utc).ToString("O")
        });
    }

    public async Task<(bool Success, string Message, TasniflowListDto? List)> RenameListAsync(
        string userId,
        int listId,
        string newName,
        CancellationToken ct = default)
    {
        var trimmed = (newName ?? string.Empty).Trim();
        var validationError = ValidateListName(trimmed);
        if (validationError != null)
            return (false, validationError, null);

        var entity = await _context.TasniflowLists
            .FirstOrDefaultAsync(l => l.Id == listId && l.UserId == userId, ct);

        if (entity == null)
            return (false, T("Liste bulunamadı.", "List not found."), null);

        var duplicate = await _context.TasniflowLists
            .AsNoTracking()
            .AnyAsync(l => l.UserId == userId && l.Id != listId && l.Name.ToLower() == trimmed.ToLower(), ct);

        if (duplicate)
            return (false, T("Bu isimde başka bir listeniz bulunuyor.", "You already have a list with this name."), null);

        entity.Name = trimmed;
        entity.UpdatedAtUtc = DateTime.UtcNow;
        await _context.SaveChangesAsync(ct);

        var taskCount = await _context.TasniflowTasks
            .AsNoTracking()
            .CountAsync(t => t.UserId == userId && t.ListId == entity.Id && !t.IsCompleted, ct);

        return (true, T("Liste adı güncellendi.", "List renamed."), new TasniflowListDto
        {
            Id = entity.Id,
            Name = entity.Name,
            Order = entity.DisplayOrder,
            TaskCount = taskCount,
            CreatedAtIso = DateTime.SpecifyKind(entity.CreatedAtUtc, DateTimeKind.Utc).ToString("O")
        });
    }

    public async Task<(bool Success, string Message)> DeleteListAsync(
        string userId,
        int listId,
        CancellationToken ct = default)
    {
        var entity = await _context.TasniflowLists
            .FirstOrDefaultAsync(l => l.Id == listId && l.UserId == userId, ct);

        if (entity == null)
            return (false, T("Liste bulunamadı.", "List not found."));

        // Cascade ile bağlı görevler de silinir
        _context.TasniflowLists.Remove(entity);

        var profile = await _context.TasniflowUserProfiles
            .FirstOrDefaultAsync(p => p.UserId == userId, ct);
        if (profile != null && profile.LastSelectedListKey == listId.ToString())
        {
            profile.LastSelectedListKey = "all";
            profile.UpdatedAtUtc = DateTime.UtcNow;
        }

        await _context.SaveChangesAsync(ct);
        return (true, T("Liste ve içindeki görevler silindi.", "The list and its tasks were deleted."));
    }

    public async Task<(bool Success, string Message)> ReorderListsAsync(
        string userId,
        IReadOnlyList<int> orderedIds,
        CancellationToken ct = default)
    {
        if (orderedIds == null || orderedIds.Count == 0)
            return (false, T("Sıralama listesi boş.", "Nothing to sort."));

        var lists = await _context.TasniflowLists
            .Where(l => l.UserId == userId && orderedIds.Contains(l.Id))
            .ToListAsync(ct);

        var map = lists.ToDictionary(l => l.Id);
        for (var idx = 0; idx < orderedIds.Count; idx++)
        {
            if (map.TryGetValue(orderedIds[idx], out var item))
            {
                item.DisplayOrder = idx;
                item.UpdatedAtUtc = DateTime.UtcNow;
            }
        }

        await _context.SaveChangesAsync(ct);
        return (true, T("Liste sıralaması güncellendi.", "List order updated."));
    }

    public async Task SaveSelectedListAsync(string userId, string listKey, CancellationToken ct = default)
    {
        var safeKey = string.IsNullOrWhiteSpace(listKey) ? "all" : listKey.Trim();
        if (safeKey.Length > 32) safeKey = "all";

        var profile = await GetOrCreateProfileAsync(userId, string.Empty, ct);
        profile.LastSelectedListKey = safeKey;
        profile.UpdatedAtUtc = DateTime.UtcNow;
        await _context.SaveChangesAsync(ct);
    }

    // ==================== GÖREV & ZAMANLAYICI İŞLEMLERİ ====================

    public async Task<(bool Success, string Message, TasniflowTaskDto? Task)> CreateTaskAsync(
        string userId,
        TasniflowTaskSaveInput input,
        CancellationToken ct = default)
    {
        var title = (input.Title ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(title))
            return (false, T("Görev adı boş olamaz.", "The task needs a name."), null);

        string? listName = null;
        int? validListId = null;
        if (input.ListId.HasValue && input.ListId.Value > 0)
        {
            var list = await _context.TasniflowLists
                .AsNoTracking()
                .FirstOrDefaultAsync(l => l.Id == input.ListId.Value && l.UserId == userId, ct);
            if (list != null)
            {
                validListId = list.Id;
                listName = list.Name;
            }
        }

        var dailyDuration = input.IsDaily && input.DailyDuration.HasValue
            ? Math.Clamp(input.DailyDuration.Value, 0, 1440)
            : 0;

        DateTime? dueDateUtc = null;
        if (input.DueDate.HasValue)
        {
            dueDateUtc = input.DueDate.Value.Kind == DateTimeKind.Utc
                ? input.DueDate.Value
                : input.DueDate.Value.ToUniversalTime();
        }

        var (goalType, targetValue, unitLabel) = NormalizeGoal(input);
        if (goalType == TasniflowGoalType.Duration) dailyDuration = targetValue ?? 0;

        var entity = new TasniflowTask
        {
            UserId = userId,
            ListId = validListId,
            Title = title,
            Content = (input.Content ?? string.Empty).Trim(),
            IsImportant = input.IsImportant,
            IsDaily = input.IsDaily,
            DailyDurationMinutes = dailyDuration,
            GoalType = goalType,
            TargetValue = targetValue,
            CurrentValue = 0,
            UnitLabel = unitLabel,
            LastResetDateTr = TodayTr(),
            DueDateUtc = dueDateUtc,
            IsCompleted = false,
            Status = TasniflowTaskStatus.Pending,
            StartTimeUtc = null,
            ElapsedTimeMs = 0L,
            DisplayOrder = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            CreatedAtUtc = DateTime.UtcNow
        };

        _context.TasniflowTasks.Add(entity);
        await _context.SaveChangesAsync(ct);

        return (true, T("Görev eklendi.", "Task added."), MapTaskDto(entity, listName));
    }

    public async Task<(bool Success, string Message, TasniflowTaskDto? Task)> UpdateTaskAsync(
        string userId,
        TasniflowTaskSaveInput input,
        CancellationToken ct = default)
    {
        if (!input.Id.HasValue || input.Id.Value <= 0)
            return (false, T("Geçersiz görev kimliği.", "Invalid task."), null);

        var title = (input.Title ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(title))
            return (false, T("Görev adı boş olamaz.", "The task needs a name."), null);

        var entity = await _context.TasniflowTasks
            .FirstOrDefaultAsync(t => t.Id == input.Id.Value && t.UserId == userId, ct);

        if (entity == null)
            return (false, T("Görev bulunamadı.", "Task not found."), null);

        string? listName = null;
        int? validListId = null;
        if (input.ListId.HasValue && input.ListId.Value > 0)
        {
            var list = await _context.TasniflowLists
                .AsNoTracking()
                .FirstOrDefaultAsync(l => l.Id == input.ListId.Value && l.UserId == userId, ct);
            if (list != null)
            {
                validListId = list.Id;
                listName = list.Name;
            }
        }

        DateTime? dueDateUtc = null;
        if (input.DueDate.HasValue)
        {
            dueDateUtc = input.DueDate.Value.Kind == DateTimeKind.Utc
                ? input.DueDate.Value
                : input.DueDate.Value.ToUniversalTime();
        }

        entity.Title = title;
        entity.Content = (input.Content ?? string.Empty).Trim();
        entity.IsImportant = input.IsImportant;
        var (goalType, targetValue, unitLabel) = NormalizeGoal(input);
        var goalChanged = entity.GoalType != goalType || entity.TargetValue != targetValue;

        entity.IsDaily = input.IsDaily;
        entity.DailyDurationMinutes = goalType == TasniflowGoalType.Duration
            ? targetValue ?? 0
            : (input.IsDaily && input.DailyDuration.HasValue ? Math.Clamp(input.DailyDuration.Value, 0, 1440) : 0);
        entity.GoalType = goalType;
        entity.TargetValue = targetValue;
        entity.UnitLabel = unitLabel;
        if (entity.IsDaily && entity.LastResetDateTr == null) entity.LastResetDateTr = TodayTr();
        if (goalChanged && goalType != TasniflowGoalType.Duration) entity.CurrentValue = 0;
        if (goalChanged || goalType == TasniflowGoalType.None) ApplyGoalCompletion(entity, DateTime.UtcNow);
        entity.DueDateUtc = dueDateUtc;
        entity.ListId = validListId;
        entity.UpdatedAtUtc = DateTime.UtcNow;

        await _context.SaveChangesAsync(ct);

        return (true, T("Görev güncellendi.", "Task updated."), MapTaskDto(entity, listName));
    }

    public async Task<(bool Success, string Message, TasniflowTaskDto? Task)> ToggleTaskCompletionAsync(
        string userId,
        int taskId,
        bool completed,
        CancellationToken ct = default)
    {
        var entity = await _context.TasniflowTasks
            .Include(t => t.List)
            .FirstOrDefaultAsync(t => t.Id == taskId && t.UserId == userId, ct);

        if (entity == null)
            return (false, T("Görev bulunamadı.", "Task not found."), null);

        var now = DateTime.UtcNow;

        // Eğer görev çalışıyorken (Ongoing) tamamlandıysa geçen süreyi biriktir ve kronometreyi durdur
        if (entity.Status == TasniflowTaskStatus.Ongoing && entity.StartTimeUtc.HasValue)
        {
            var startUtc = DateTime.SpecifyKind(entity.StartTimeUtc.Value, DateTimeKind.Utc);
            var deltaMs = Math.Max(0L, (long)(now - startUtc).TotalMilliseconds);
            entity.ElapsedTimeMs += deltaMs;
            entity.StartTimeUtc = null;
        }

        entity.IsCompleted = completed;
        entity.Status = completed ? TasniflowTaskStatus.Completed : TasniflowTaskStatus.Pending;
        entity.UpdatedAtUtc = now;

        if (entity.IsDaily && entity.GoalType == TasniflowGoalType.Count && entity.TargetValue.HasValue)
        {
            // Tamamlandı → hedefe ulaşıldı; tik kaldırıldı → sayaç sıfırlanır
            entity.CurrentValue = completed ? entity.TargetValue.Value : 0;
        }
        else if (entity.IsDaily && entity.GoalType == TasniflowGoalType.Duration)
        {
            entity.CurrentValue = (int)(entity.ElapsedTimeMs / 60000);
        }

        await _context.SaveChangesAsync(ct);
        return (true, completed ? T("Görev tamamlandı.", "Task completed.") : T("Görev bekleyenlere alındı.", "Task moved back to pending."), MapTaskDto(entity, entity.List?.Name));
    }

    public async Task<(bool Success, string Message, TasniflowTaskDto? Task)> ToggleTaskTimerAsync(
        string userId,
        int taskId,
        CancellationToken ct = default)
    {
        var entity = await _context.TasniflowTasks
            .Include(t => t.List)
            .FirstOrDefaultAsync(t => t.Id == taskId && t.UserId == userId, ct);

        if (entity == null)
            return (false, T("Görev bulunamadı.", "Task not found."), null);

        var now = DateTime.UtcNow;

        if (entity.Status == TasniflowTaskStatus.Ongoing)
        {
            // Görevi duraklat ve geçen süreyi milisaniye olarak ekle
            if (entity.StartTimeUtc.HasValue)
            {
                var startUtc = DateTime.SpecifyKind(entity.StartTimeUtc.Value, DateTimeKind.Utc);
                var deltaMs = Math.Max(0L, (long)(now - startUtc).TotalMilliseconds);
                entity.ElapsedTimeMs += deltaMs;
            }

            entity.StartTimeUtc = null;
            entity.Status = entity.IsCompleted ? TasniflowTaskStatus.Completed : TasniflowTaskStatus.Pending;
            entity.UpdatedAtUtc = now;

            if (entity.IsDaily && entity.GoalType == TasniflowGoalType.Duration)
            {
                ApplyGoalCompletion(entity, now);
            }

            await _context.SaveChangesAsync(ct);
            return (true, T("Zamanlayıcı duraklatıldı.", "Timer paused."), MapTaskDto(entity, entity.List?.Name));
        }

        // Tamamlanmış bir görevde sayaç başlatılırsa tekrar aktif duruma geçir
        if (entity.IsCompleted)
        {
            entity.IsCompleted = false;
        }

        entity.Status = TasniflowTaskStatus.Ongoing;
        entity.StartTimeUtc = now;
        entity.UpdatedAtUtc = now;

        await _context.SaveChangesAsync(ct);
        return (true, T("Görev zamanlayıcısı başlatıldı.", "Timer started."), MapTaskDto(entity, entity.List?.Name));
    }

    public async Task<(bool Success, string Message, TasniflowTaskDto? Task)> AdjustTaskProgressAsync(
        string userId,
        int taskId,
        int delta,
        CancellationToken ct = default)
    {
        var entity = await _context.TasniflowTasks
            .Include(t => t.List)
            .FirstOrDefaultAsync(t => t.Id == taskId && t.UserId == userId, ct);

        if (entity == null)
            return (false, T("Görev bulunamadı.", "Task not found."), null);

        if (!entity.IsDaily || entity.GoalType != TasniflowGoalType.Count || !entity.TargetValue.HasValue)
            return (false, T("Bu görev sayı hedefli değil.", "This task has no count goal."), null);

        // Gün dönmüşse önce sıfırla (sayfa açık kalmış olabilir)
        ResetIfNewDay(entity, DateTime.UtcNow, TodayTr());

        var now = DateTime.UtcNow;
        var step = Math.Clamp(delta, -1000, 1000);
        entity.CurrentValue = Math.Clamp(entity.CurrentValue + step, 0, entity.TargetValue.Value);
        ApplyGoalCompletion(entity, now);
        entity.UpdatedAtUtc = now;

        await _context.SaveChangesAsync(ct);
        return (true, entity.IsCompleted ? T("Günlük hedef tamamlandı.", "Daily goal reached.") : T("İlerleme güncellendi.", "Progress updated."), MapTaskDto(entity, entity.List?.Name));
    }

    public async Task<(bool Success, string Message)> DeleteTaskAsync(
        string userId,
        int taskId,
        CancellationToken ct = default)
    {
        var entity = await _context.TasniflowTasks
            .FirstOrDefaultAsync(t => t.Id == taskId && t.UserId == userId, ct);

        if (entity == null)
            return (false, T("Görev bulunamadı.", "Task not found."));

        _context.TasniflowTasks.Remove(entity);
        await _context.SaveChangesAsync(ct);
        return (true, T("Görev silindi.", "Task deleted."));
    }

    public async Task<(bool Success, string Message)> ReorderTasksAsync(
        string userId,
        IReadOnlyList<int> orderedIds,
        CancellationToken ct = default)
    {
        if (orderedIds == null || orderedIds.Count == 0)
            return (false, T("Sıralama listesi boş.", "Nothing to sort."));

        var tasks = await _context.TasniflowTasks
            .Where(t => t.UserId == userId && orderedIds.Contains(t.Id))
            .ToListAsync(ct);

        var map = tasks.ToDictionary(t => t.Id);
        for (var idx = 0; idx < orderedIds.Count; idx++)
        {
            if (map.TryGetValue(orderedIds[idx], out var item))
            {
                item.DisplayOrder = idx;
                item.UpdatedAtUtc = DateTime.UtcNow;
            }
        }

        await _context.SaveChangesAsync(ct);
        return (true, T("Görev sıralaması güncellendi.", "Task order updated."));
    }

    // ==================== PROFİL & AVATAR İŞLEMLERİ ====================

    public async Task<(bool Success, string Message, string? AvatarUrl)> UpdateAvatarFileAsync(
        string userId,
        IFormFile file,
        CancellationToken ct = default)
    {
        if (file == null || file.Length == 0)
            return (false, T("Lütfen bir resim dosyası seçin.", "Please choose a picture."), null);

        if (file.Length > MaxAvatarSizeBytes)
            return (false, "Dosya boyutu en fazla 5MB olabilir.", null);

        var ext = Path.GetExtension(file.FileName ?? string.Empty).ToLowerInvariant();
        if (!AllowedAvatarExtensions.Contains(ext))
            return (false, T("Yalnızca JPEG, PNG, GIF ve WebP formatları desteklenir.", "Only JPEG, PNG, GIF and WebP are supported."), null);

        var rawMime = (file.ContentType ?? string.Empty).Split(';', 2)[0].Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(rawMime) || !AllowedAvatarContentTypes.Contains(rawMime))
            return (false, T("Geçersiz görsel MIME türü.", "Invalid picture type."), null);

        await using var stream = file.OpenReadStream();
        if (!IsValidImageHeader(stream, ext))
            return (false, T("Dosya içeriği geçerli bir görsel imzasına sahip değil.", "The file is not a valid picture."), null);

        stream.Position = 0;
        var safeFileName = $"{Guid.NewGuid():N}.webp";
        var targetPath = ResolveSafeAvatarPath(safeFileName);
        if (targetPath == null)
            return (false, "Güvenli dosya yolu oluşturulamadı.", null);

        try
        {
            using var image = await SafeImage.LoadAsync(stream, ct);
            image.Mutate(x => x.AutoOrient());
            image.Metadata.ExifProfile = null;
            image.Metadata.IptcProfile = null;
            image.Metadata.XmpProfile = null;

            image.Mutate(x => x.Resize(new ResizeOptions
            {
                Mode = ResizeMode.Crop,
                Size = new Size(256, 256)
            }));

            await image.SaveAsWebpAsync(targetPath, new WebpEncoder { Quality = 80 }, ct);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "[TasniflowService] Profil resmi işlenemedi. UserId={UserId}", userId);
            return (false, T("Görsel işlenirken bir hata oluştu.", "The picture could not be processed."), null);
        }

        var profile = await GetOrCreateProfileAsync(userId, string.Empty, ct);
        DeletePhysicalAvatarIfExists(profile.ProfileImageFileName);

        profile.ProfileImageFileName = safeFileName;
        profile.ExternalAvatarUrl = null;
        profile.UpdatedAtUtc = DateTime.UtcNow;
        await _context.SaveChangesAsync(ct);

        return (true, T("Profil resmi güncellendi.", "Profile picture updated."), ResolveAvatarUrl(profile));
    }

    public async Task<(bool Success, string Message, string? AvatarUrl)> UpdateAvatarUrlAsync(
        string userId,
        string imageUrl,
        CancellationToken ct = default)
    {
        var sanitized = (imageUrl ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(sanitized) || sanitized.Length > 2048)
            return (false, T("Geçersiz resim URL'si.", "Invalid picture address."), null);

        if (!Uri.TryCreate(sanitized, UriKind.Absolute, out var uri) ||
            !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            return (false, T("Güvenlik nedeniyle yalnızca HTTPS resim URL'leri kabul edilir.", "Only HTTPS picture addresses are accepted."), null);
        }

        if (uri.IsLoopback || IPAddress.TryParse(uri.Host, out _))
        {
            return (false, T("Yerel veya doğrudan IP tabanlı adresler kullanılamaz.", "Local or IP-based addresses are not allowed."), null);
        }

        var profile = await GetOrCreateProfileAsync(userId, string.Empty, ct);
        DeletePhysicalAvatarIfExists(profile.ProfileImageFileName);

        profile.ProfileImageFileName = null;
        profile.ExternalAvatarUrl = uri.AbsoluteUri;
        profile.UpdatedAtUtc = DateTime.UtcNow;
        await _context.SaveChangesAsync(ct);

        return (true, T("Profil resmi URL üzerinden güncellendi.", "Profile picture updated from the address."), ResolveAvatarUrl(profile));
    }

    public async Task<(bool Success, string Message, string? FallbackAvatarUrl)> RemoveAvatarAsync(
        string userId,
        CancellationToken ct = default)
    {
        var profile = await _context.TasniflowUserProfiles
            .FirstOrDefaultAsync(p => p.UserId == userId, ct);

        if (profile != null)
        {
            DeletePhysicalAvatarIfExists(profile.ProfileImageFileName);
            profile.ProfileImageFileName = null;
            profile.ExternalAvatarUrl = null;
            profile.UpdatedAtUtc = DateTime.UtcNow;
            await _context.SaveChangesAsync(ct);
        }

        var fallbackUrl = await ResolveCharacterAvatarPathAsync(userId, ct);
        return (true, T("Özel profil resmi kaldırıldı; karakter avatarınız aktif.", "Your picture was removed; your character avatar is active."), fallbackUrl);
    }

    public async Task<(byte[] Bytes, string ContentType)?> GetUserAvatarBytesAsync(
        string userId,
        CancellationToken ct = default)
    {
        var profile = await _context.TasniflowUserProfiles
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.UserId == userId, ct);

        if (profile == null || string.IsNullOrWhiteSpace(profile.ProfileImageFileName))
            return null;

        var safePath = ResolveSafeAvatarPath(profile.ProfileImageFileName);
        if (safePath == null || !File.Exists(safePath))
            return null;

        var bytes = await File.ReadAllBytesAsync(safePath, ct);
        return (bytes, "image/webp");
    }

    public async Task<(bool Success, string Message, string DisplayName)> UpdateProfileSettingsAsync(
        string userId,
        TasniflowProfileSettingsInput input,
        CancellationToken ct = default)
    {
        var displayName = (input.DisplayName ?? string.Empty).Trim();
        if (displayName.Length is < 2 or > 80)
            return (false, T("Görünen ad 2 ile 80 karakter arasında olmalıdır.", "The display name must be 2 to 80 characters."), string.Empty);

        // Yeni şifre girilmişse Identity üzerinden doğrula ve güncelle
        if (!string.IsNullOrWhiteSpace(input.NewPassword))
        {
            if (string.IsNullOrWhiteSpace(input.CurrentPassword))
                return (false, T("Şifre değiştirmek için mevcut şifrenizi girmelisiniz.", "Enter your current password to change it."), displayName);

            var user = await _userManager.FindByIdAsync(userId);
            if (user == null)
                return (false, T("Kullanıcı hesabı bulunamadı.", "Account not found."), displayName);

            var pwdResult = await _userManager.ChangePasswordAsync(user, input.CurrentPassword, input.NewPassword);
            if (!pwdResult.Succeeded)
            {
                var err = pwdResult.Errors.Select(e => e.Description).FirstOrDefault()
                          ?? T("Şifre güncellenemedi. Mevcut şifrenizi ve parola kurallarını kontrol edin.", "The password could not be changed. Check your current password and the password rules.");
                return (false, err, displayName);
            }
        }

        var profile = await GetOrCreateProfileAsync(userId, displayName, ct);
        profile.DisplayName = displayName;
        profile.UpdatedAtUtc = DateTime.UtcNow;
        await _context.SaveChangesAsync(ct);

        return (true, T("Profil ayarlarınız kaydedildi.", "Your profile settings are saved."), displayName);
    }

    // ==================== YARDIMCI METOTLAR ====================

    private async Task<TasniflowUserProfile> GetOrCreateProfileAsync(
        string userId,
        string fallbackDisplayName,
        CancellationToken ct)
    {
        var profile = await _context.TasniflowUserProfiles
            .FirstOrDefaultAsync(p => p.UserId == userId, ct);

        if (profile != null)
            return profile;

        var cleanName = !string.IsNullOrWhiteSpace(fallbackDisplayName)
            ? (fallbackDisplayName.Contains('@') ? fallbackDisplayName.Split('@')[0] : fallbackDisplayName)
            : "Kullanıcı";

        if (cleanName.Length > 80) cleanName = cleanName[..80];

        profile = new TasniflowUserProfile
        {
            UserId = userId,
            DisplayName = cleanName,
            LastSelectedListKey = "all",
            UpdatedAtUtc = DateTime.UtcNow
        };

        _context.TasniflowUserProfiles.Add(profile);
        await _context.SaveChangesAsync(ct);
        return profile;
    }

    // ==================== GÜNLÜK SIFIRLAMA & HEDEF YARDIMCILARI (Europe/Istanbul) ====================

    private static readonly TimeZoneInfo TurkeyTimeZone = ResolveTurkeyTimeZone();

    private static TimeZoneInfo ResolveTurkeyTimeZone()
    {
        foreach (var id in new[] { "Europe/Istanbul", "Turkey Standard Time" })
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
            catch (TimeZoneNotFoundException) { }
            catch (InvalidTimeZoneException) { }
        }
        // Türkiye kalıcı UTC+3 (DST yok)
        return TimeZoneInfo.CreateCustomTimeZone("TRT", TimeSpan.FromHours(3), "TRT", "TRT");
    }

    private static DateOnly TodayTr() =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, TurkeyTimeZone));

    /// <summary>Türkiye saatine göre verilen günün başlangıcının UTC karşılığı.</summary>
    private static DateTime TrDayStartUtc(DateOnly day) =>
        TimeZoneInfo.ConvertTimeToUtc(day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified), TurkeyTimeZone);

    /// <summary>
    /// Günlük görevi yeni güne geçtiyse sıfırlar. Değişiklik yapıldıysa true döner.
    /// </summary>
    private static bool ResetIfNewDay(TasniflowTask t, DateTime nowUtc, DateOnly todayTr)
    {
        if (!t.IsDaily) return false;
        if (t.LastResetDateTr.HasValue && t.LastResetDateTr.Value >= todayTr) return false;

        t.IsCompleted = false;
        t.CurrentValue = 0;
        t.ElapsedTimeMs = 0;
        t.LastResetDateTr = todayTr;
        t.UpdatedAtUtc = nowUtc;

        if (t.StartTimeUtc.HasValue)
        {
            // Çalışan sayaç yeni günün başlangıcından itibaren saymaya devam eder
            var dayStart = TrDayStartUtc(todayTr);
            var started = DateTime.SpecifyKind(t.StartTimeUtc.Value, DateTimeKind.Utc);
            t.StartTimeUtc = started < dayStart ? dayStart : started;
            t.Status = TasniflowTaskStatus.Ongoing;
        }
        else
        {
            t.Status = TasniflowTaskStatus.Pending;
        }
        return true;
    }

    private async Task ResetDailyTasksIfNeededAsync(string userId, CancellationToken ct)
    {
        var todayTr = TodayTr();
        var stale = await _context.TasniflowTasks
            .Where(t => t.UserId == userId && t.IsDaily
                        && (t.LastResetDateTr == null || t.LastResetDateTr < todayTr))
            .ToListAsync(ct);

        if (stale.Count == 0) return;

        var now = DateTime.UtcNow;
        foreach (var t in stale) ResetIfNewDay(t, now, todayTr);
        await _context.SaveChangesAsync(ct);
    }

    private static (TasniflowGoalType Type, int? Target, string? Unit) NormalizeGoal(TasniflowTaskSaveInput input)
    {
        if (!input.IsDaily) return (TasniflowGoalType.None, null, null);

        var raw = (input.GoalType ?? string.Empty).Trim().ToLowerInvariant();
        var type = raw switch
        {
            "duration" => TasniflowGoalType.Duration,
            "count" => TasniflowGoalType.Count,
            // Geriye uyumluluk: yalnızca DailyDuration gönderilmişse süre hedefi say
            "" when input.DailyDuration is > 0 => TasniflowGoalType.Duration,
            _ => TasniflowGoalType.None
        };

        if (type == TasniflowGoalType.None) return (type, null, null);

        var target = type == TasniflowGoalType.Duration
            ? input.TargetValue ?? input.DailyDuration
            : input.TargetValue;
        if (!target.HasValue || target.Value <= 0) return (TasniflowGoalType.None, null, null);

        target = type == TasniflowGoalType.Duration
            ? Math.Clamp(target.Value, 1, 1440)
            : Math.Clamp(target.Value, 1, 100000);

        var unit = (input.UnitLabel ?? string.Empty).Trim();
        if (unit.Length > 30) unit = unit[..30];
        if (unit.Length == 0) unit = type == TasniflowGoalType.Duration ? "Dk" : "Adet";
        if (type == TasniflowGoalType.Duration) unit = "Dk";

        return (type, target, unit);
    }

    /// <summary>Hedef doluysa görevi tamamlandı işaretler; düşerse tekrar açar.</summary>
    private static void ApplyGoalCompletion(TasniflowTask t, DateTime nowUtc)
    {
        if (t.GoalType == TasniflowGoalType.Duration)
            t.CurrentValue = (int)Math.Min(int.MaxValue, t.ElapsedTimeMs / 60000);

        if (t.GoalType == TasniflowGoalType.None || !t.TargetValue.HasValue) return;

        var reached = t.CurrentValue >= t.TargetValue.Value;
        if (reached && !t.IsCompleted)
        {
            if (t.Status == TasniflowTaskStatus.Ongoing && t.StartTimeUtc.HasValue)
            {
                var startUtc = DateTime.SpecifyKind(t.StartTimeUtc.Value, DateTimeKind.Utc);
                t.ElapsedTimeMs += Math.Max(0L, (long)(nowUtc - startUtc).TotalMilliseconds);
                t.StartTimeUtc = null;
            }
            t.IsCompleted = true;
            t.Status = TasniflowTaskStatus.Completed;
        }
        else if (!reached && t.IsCompleted && t.GoalType == TasniflowGoalType.Count)
        {
            t.IsCompleted = false;
            t.Status = TasniflowTaskStatus.Pending;
        }
    }

    private static TasniflowTaskDto MapTaskDto(TasniflowTask entity, string? listName)
    {
        var statusStr = entity.Status switch
        {
            TasniflowTaskStatus.Ongoing => "ongoing",
            TasniflowTaskStatus.Completed => "completed",
            _ => "pending"
        };

        return new TasniflowTaskDto
        {
            Id = entity.Id,
            ListId = entity.ListId,
            ListName = listName,
            Title = entity.Title,
            Content = entity.Content,
            IsImportant = entity.IsImportant,
            IsDaily = entity.IsDaily,
            DailyDuration = entity.DailyDurationMinutes,
            GoalType = entity.GoalType switch
            {
                TasniflowGoalType.Duration => "duration",
                TasniflowGoalType.Count => "count",
                _ => "none"
            },
            TargetValue = entity.TargetValue,
            CurrentValue = entity.CurrentValue,
            UnitLabel = entity.UnitLabel,
            DueDateIso = entity.DueDateUtc.HasValue
                ? DateTime.SpecifyKind(entity.DueDateUtc.Value, DateTimeKind.Utc).ToString("O")
                : null,
            Completed = entity.IsCompleted,
            Status = statusStr,
            StartTimeIso = entity.StartTimeUtc.HasValue
                ? DateTime.SpecifyKind(entity.StartTimeUtc.Value, DateTimeKind.Utc).ToString("O")
                : null,
            ElapsedTimeMs = entity.ElapsedTimeMs,
            Order = entity.DisplayOrder,
            CreatedAtIso = DateTime.SpecifyKind(entity.CreatedAtUtc, DateTimeKind.Utc).ToString("O"),
            UpdatedAtIso = entity.UpdatedAtUtc.HasValue
                ? DateTime.SpecifyKind(entity.UpdatedAtUtc.Value, DateTimeKind.Utc).ToString("O")
                : null
        };
    }

    private static string? ValidateListName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return T("Liste adı boş olamaz.", "The list needs a name.");
        if (name.Length < 2)
            return T("Liste adı en az 2 karakter olmalıdır.", "The list name needs at least 2 characters.");
        if (name.Length > 50)
            return T("Liste adı en fazla 50 karakter olabilir.", "The list name can be at most 50 characters.");
        return null;
    }

    private static string BuildInitials(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "TF";
        var parts = name.Trim().Split([' ', '.', '_', '-'], StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length >= 2)
            return $"{char.ToUpperInvariant(parts[0][0])}{char.ToUpperInvariant(parts[1][0])}";
        return parts[0].Length >= 2
            ? parts[0][..2].ToUpperInvariant()
            : parts[0].ToUpperInvariant();
    }

    private async Task<string> ResolveCharacterAvatarPathAsync(string userId, CancellationToken ct)
    {
        var avatarKey = await _context.UserProfiles
            .AsNoTracking()
            .Where(p => p.UserId == userId)
            .Select(p => p.AvatarKey)
            .FirstOrDefaultAsync(ct);

        return ProfileService.ResolveAvatarInfo(avatarKey).ImagePath;
    }

    private static string? ResolveAvatarUrl(TasniflowUserProfile profile, string? fallbackCharacterAvatarPath = null)
    {
        if (!string.IsNullOrWhiteSpace(profile.ProfileImageFileName))
        {
            return $"/Tasniflow/Avatar?v={profile.UpdatedAtUtc.Ticks}";
        }
        if (!string.IsNullOrWhiteSpace(profile.ExternalAvatarUrl))
        {
            return profile.ExternalAvatarUrl;
        }
        return fallbackCharacterAvatarPath;
    }

    private string? ResolveSafeAvatarPath(string fileName)
    {
        var safeName = Path.GetFileName(fileName);
        if (string.IsNullOrWhiteSpace(safeName) || safeName is "." or "..") return null;

        var fullRoot = _avatarsDir.EndsWith(Path.DirectorySeparatorChar)
            ? _avatarsDir
            : _avatarsDir + Path.DirectorySeparatorChar;
        var fullPath = Path.GetFullPath(Path.Combine(_avatarsDir, safeName));

        return fullPath.StartsWith(fullRoot, StringComparison.Ordinal) ? fullPath : null;
    }

    private void DeletePhysicalAvatarIfExists(string? fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName)) return;
        var path = ResolveSafeAvatarPath(fileName);
        if (path != null && File.Exists(path))
        {
            try
            {
                File.Delete(path);
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "[TasniflowService] Eski avatar silinemedi: {File}", fileName);
            }
        }
    }

    private static bool IsValidImageHeader(Stream stream, string extension)
    {
        Span<byte> header = stackalloc byte[12];
        var bytesRead = stream.Read(header);
        if (bytesRead < 4) return false;

        if (extension is ".jpg" or ".jpeg")
            return header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF;

        if (extension is ".png")
            return bytesRead >= 8 &&
                   header[0] == 0x89 && header[1] == 0x50 && header[2] == 0x4E && header[3] == 0x47 &&
                   header[4] == 0x0D && header[5] == 0x0A && header[6] == 0x1A && header[7] == 0x0A;

        if (extension is ".gif")
            return bytesRead >= 6 &&
                   header[0] == 0x47 && header[1] == 0x49 && header[2] == 0x46 && header[3] == 0x38;

        if (extension is ".webp")
            return bytesRead >= 12 &&
                   header[0] == 0x52 && header[1] == 0x49 && header[2] == 0x46 && header[3] == 0x46 &&
                   header[8] == 0x57 && header[9] == 0x45 && header[10] == 0x42 && header[11] == 0x50;

        return false;
    }
}
