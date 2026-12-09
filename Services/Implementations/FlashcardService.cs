using Microsoft.EntityFrameworkCore;
using Nights.Data;
using Nights.Models.Entities;
using Nights.Services.Interfaces;

namespace Nights.Services.Implementations;

public sealed class FlashcardService : IFlashcardService
{
    private readonly ApplicationDbContext _context;
    private readonly IAuditLogService _auditLogService;

    public FlashcardService(ApplicationDbContext context, IAuditLogService auditLogService)
    {
        _context = context;
        _auditLogService = auditLogService;
    }

    public Task<List<Language>> GetActiveLanguagesAsync(CancellationToken ct = default)
        => _context.Languages.AsNoTracking().Where(l => l.IsActive).OrderBy(l => l.Id).ToListAsync(ct);

    public Task<List<Language>> GetAllLanguagesAsync(CancellationToken ct = default)
        => _context.Languages.AsNoTracking().Include(l => l.Flashcards).OrderBy(l => l.Id).ToListAsync(ct);

    public async Task<(bool Success, string Message)> CreateLanguageAsync(string code, string name, string flagIcon, string performedBy, CancellationToken ct = default)
    {
        var cleanCode = (code ?? string.Empty).Trim().ToLowerInvariant();
        var cleanName = (name ?? string.Empty).Trim();
        var cleanFlag = string.IsNullOrWhiteSpace(flagIcon) ? "🌐" : flagIcon.Trim();

        if (cleanCode.Length < 2 || cleanCode.Length > 16 || cleanName.Length < 2)
            return (false, "Geçerli bir dil kodu (örn: de, ar) ve dil adı giriniz.");

        if (await _context.Languages.AnyAsync(l => l.Code == cleanCode, ct))
            return (false, $"'{cleanCode}' kodlu dil zaten mevcut.");

        var lang = new Language
        {
            Code = cleanCode,
            Name = cleanName.Length > 60 ? cleanName[..60] : cleanName,
            FlagIcon = cleanFlag.Length > 16 ? cleanFlag[..16] : cleanFlag,
            IsActive = true,
            CreatedAtUtc = DateTime.UtcNow
        };

        _context.Languages.Add(lang);
        await _context.SaveChangesAsync(ct);

        await _auditLogService.LogAsync("FlashcardLanguageCreated", $"Yeni dil eklendi: {lang.Name} ({lang.Code}).", "Language", lang.Id.ToString(), "Information", performedBy, component: "FlashcardService", ct: ct);
        return (true, $"'{lang.Name}' dili başarıyla eklendi.");
    }

    public async Task<(bool Success, string Message)> ToggleLanguageAsync(int id, string performedBy, CancellationToken ct = default)
    {
        var lang = await _context.Languages.FindAsync([id], ct);
        if (lang == null) return (false, "Dil bulunamadı.");

        lang.IsActive = !lang.IsActive;
        await _context.SaveChangesAsync(ct);
        return (true, $"{lang.Name} {(lang.IsActive ? "aktif edildi" : "pasife alındı")}.");
    }

    public async Task<List<FlashcardStudyItemDto>> GetStudyDeckAsync(int? languageId, string? category, string? userId, CancellationToken ct = default)
    {
        var query = _context.Flashcards
            .AsNoTracking()
            .Include(f => f.Language)
            .Where(f => f.Language != null && f.Language.IsActive);

        if (languageId.HasValue)
            query = query.Where(f => f.LanguageId == languageId.Value);

        if (!string.IsNullOrWhiteSpace(category))
        {
            var cat = category.Trim();
            query = query.Where(f => f.Category == cat);
        }

        var cards = await query.OrderBy(f => f.DifficultyLevel).ThenBy(f => f.Id).ToListAsync(ct);
        Dictionary<int, UserFlashcardProgress> progressMap = new();

        if (!string.IsNullOrWhiteSpace(userId) && cards.Count > 0)
        {
            var cardIds = cards.Select(c => c.Id).ToList();
            progressMap = await _context.UserFlashcardProgresses
                .AsNoTracking()
                .Where(p => p.UserId == userId && cardIds.Contains(p.FlashcardId))
                .ToDictionaryAsync(p => p.FlashcardId, ct);
        }

        var now = DateTime.UtcNow;

        // Zorlandığı (Hard) ve tekrar zamanı gelmiş kartları öne çıkar (Spaced Repetition)
        return cards
            .Select(c =>
            {
                progressMap.TryGetValue(c.Id, out var pr);
                var status = pr?.Status ?? "Unknown";
                var priority = status switch
                {
                    "Hard" => 0,
                    "Unknown" => 1,
                    "Mastered" when pr != null && pr.NextReviewDateUtc <= now => 2,
                    _ => 3
                };

                return (Priority: priority, NextReview: pr?.NextReviewDateUtc ?? DateTime.MinValue, Item: new FlashcardStudyItemDto
                {
                    Id = c.Id,
                    LanguageId = c.LanguageId,
                    LanguageCode = c.Language?.Code ?? string.Empty,
                    LanguageName = c.Language?.Name ?? string.Empty,
                    FlagIcon = c.Language?.FlagIcon ?? "🌐",
                    Category = c.Category,
                    FrontWordOrPhrase = c.FrontWordOrPhrase,
                    BackMeaning = c.BackMeaning,
                    ExampleSentence = c.ExampleSentence,
                    PronunciationHint = c.PronunciationHint,
                    DifficultyLevel = c.DifficultyLevel,
                    UserStatus = status,
                    ReviewCount = pr?.ReviewCount ?? 0
                });
            })
            .OrderBy(x => x.Priority)
            .ThenBy(x => x.NextReview)
            .ThenBy(x => x.Item.Id)
            .Select(x => x.Item)
            .ToList();
    }

    public async Task<List<string>> GetCategoriesAsync(int? languageId, CancellationToken ct = default)
    {
        var query = _context.Flashcards.AsNoTracking().Where(f => f.Language != null && f.Language.IsActive);
        if (languageId.HasValue) query = query.Where(f => f.LanguageId == languageId.Value);

        return await query.Select(f => f.Category).Distinct().OrderBy(c => c).ToListAsync(ct);
    }

    private static readonly HashSet<string> AllowedProgressStatuses = new(StringComparer.Ordinal)
    {
        "Mastered",
        "Hard",
        "Unknown"
    };

    public async Task<(bool Success, string Message, string Status, DateTime NextReviewUtc)> RecordProgressAsync(string userId, int flashcardId, string status, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(userId))
            return (false, "İlerlemenizi kaydetmek için giriş yapmalısınız.", "Unknown", DateTime.UtcNow);

        var cleanStatus = (status ?? string.Empty).Trim();
        if (!AllowedProgressStatuses.Contains(cleanStatus))
            return (false, "Geçersiz ilerleme durumu gönderildi.", "Unknown", DateTime.UtcNow);

        var normalized = cleanStatus;

        var exists = await _context.Flashcards
            .AsNoTracking()
            .AnyAsync(f => f.Id == flashcardId && f.Language != null && f.Language.IsActive, ct);
        if (!exists) return (false, "Kart bulunamadı.", normalized, DateTime.UtcNow);

        var now = DateTime.UtcNow;
        var nextReview = normalized switch
        {
            "Mastered" => now.AddDays(7),
            "Hard" => now.AddHours(4),
            _ => now.AddMinutes(30)
        };

        var record = await _context.UserFlashcardProgresses
            .FirstOrDefaultAsync(p => p.UserId == userId && p.FlashcardId == flashcardId, ct);

        if (record == null)
        {
            record = new UserFlashcardProgress
            {
                UserId = userId,
                FlashcardId = flashcardId,
                Status = normalized,
                NextReviewDateUtc = nextReview,
                ReviewCount = 1,
                LastReviewedAtUtc = now
            };
            _context.UserFlashcardProgresses.Add(record);
        }
        else
        {
            record.Status = normalized;
            record.NextReviewDateUtc = nextReview;
            record.ReviewCount++;
            record.LastReviewedAtUtc = now;
        }

        await _context.SaveChangesAsync(ct);

        var msg = normalized switch
        {
            "Mastered" => "Harika! Bu kart öğrenildi olarak işaretlendi.",
            "Hard" => "Not alındı! Bu kart tekrarında daha sık karşına çıkacak.",
            _ => "Tekrar listesine eklendi."
        };
        return (true, msg, normalized, nextReview);
    }

    public async Task<List<Flashcard>> GetAllForAdminAsync(int? languageId = null, CancellationToken ct = default)
    {
        var query = _context.Flashcards.AsNoTracking().Include(f => f.Language).AsQueryable();
        if (languageId.HasValue) query = query.Where(f => f.LanguageId == languageId.Value);
        return await query.OrderByDescending(f => f.CreatedAtUtc).ToListAsync(ct);
    }

    public async Task<(bool Success, string Message)> CreateFlashcardAsync(
        int languageId, string category, string front, string back, string? example, string? pronunciation, int difficulty, string performedBy, CancellationToken ct = default)
    {
        if (!await _context.Languages.AnyAsync(l => l.Id == languageId, ct))
            return (false, "Seçilen dil bulunamadı.");

        var cleanFront = (front ?? string.Empty).Trim();
        var cleanBack = (back ?? string.Empty).Trim();
        if (cleanFront.Length < 1 || cleanBack.Length < 1)
            return (false, "Ön yüz (kelime/kalıp) ve arka yüz (anlam) zorunludur.");

        var card = new Flashcard
        {
            LanguageId = languageId,
            Category = string.IsNullOrWhiteSpace(category) ? "Günlük Konuşma" : category.Trim()[..Math.Min(category.Trim().Length, 80)],
            FrontWordOrPhrase = cleanFront[..Math.Min(cleanFront.Length, 200)],
            BackMeaning = cleanBack[..Math.Min(cleanBack.Length, 300)],
            ExampleSentence = string.IsNullOrWhiteSpace(example) ? null : example.Trim()[..Math.Min(example.Trim().Length, 400)],
            PronunciationHint = string.IsNullOrWhiteSpace(pronunciation) ? null : pronunciation.Trim()[..Math.Min(pronunciation.Trim().Length, 150)],
            DifficultyLevel = Math.Clamp(difficulty, 1, 3),
            CreatedAtUtc = DateTime.UtcNow
        };

        _context.Flashcards.Add(card);
        await _context.SaveChangesAsync(ct);

        await _auditLogService.LogAsync("FlashcardCreated", $"Yeni dil kartı eklendi: '{card.FrontWordOrPhrase}'.", "Flashcard", card.Id.ToString(), "Information", performedBy, component: "FlashcardService", ct: ct);
        return (true, "Dil kartı başarıyla eklendi.");
    }

    public async Task<(bool Success, string Message)> UpdateFlashcardAsync(
        int id, int languageId, string category, string front, string back, string? example, string? pronunciation, int difficulty, string performedBy, CancellationToken ct = default)
    {
        var card = await _context.Flashcards.FindAsync([id], ct);
        if (card == null) return (false, "Dil kartı bulunamadı.");

        var cleanFront = (front ?? string.Empty).Trim();
        var cleanBack = (back ?? string.Empty).Trim();
        if (cleanFront.Length < 1 || cleanBack.Length < 1)
            return (false, "Ön yüz ve arka yüz alanları boş bırakılamaz.");

        card.LanguageId = languageId;
        card.Category = string.IsNullOrWhiteSpace(category) ? "Günlük Konuşma" : category.Trim()[..Math.Min(category.Trim().Length, 80)];
        card.FrontWordOrPhrase = cleanFront[..Math.Min(cleanFront.Length, 200)];
        card.BackMeaning = cleanBack[..Math.Min(cleanBack.Length, 300)];
        card.ExampleSentence = string.IsNullOrWhiteSpace(example) ? null : example.Trim()[..Math.Min(example.Trim().Length, 400)];
        card.PronunciationHint = string.IsNullOrWhiteSpace(pronunciation) ? null : pronunciation.Trim()[..Math.Min(pronunciation.Trim().Length, 150)];
        card.DifficultyLevel = Math.Clamp(difficulty, 1, 3);

        await _context.SaveChangesAsync(ct);
        return (true, "Dil kartı güncellendi.");
    }

    public async Task<(bool Success, string Message)> DeleteFlashcardAsync(int id, string performedBy, CancellationToken ct = default)
    {
        var card = await _context.Flashcards.FindAsync([id], ct);
        if (card == null) return (false, "Dil kartı bulunamadı.");

        _context.Flashcards.Remove(card);
        await _context.SaveChangesAsync(ct);

        await _auditLogService.LogAsync("FlashcardDeleted", $"Dil kartı silindi: '{card.FrontWordOrPhrase}' (#{id}).", "Flashcard", id.ToString(), "Warning", performedBy, component: "FlashcardService", ct: ct);
        return (true, "Dil kartı silindi.");
    }

    public async Task<DailyPhrasesShowcaseDto> GetDailyPhrasesAsync(CancellationToken ct = default)
    {
        var daySeed = DateTime.UtcNow.DayOfYear + DateTime.UtcNow.Year * 366;

        async Task<FlashcardStudyItemDto?> PickForCodeAsync(string langCode)
        {
            var list = await _context.Flashcards
                .AsNoTracking()
                .Include(f => f.Language)
                .Where(f => f.Language != null && f.Language.IsActive && f.Language.Code == langCode)
                .OrderBy(f => f.Id)
                .ToListAsync(ct);

            if (list.Count == 0) return null;
            var picked = list[Math.Abs(daySeed) % list.Count];
            return new FlashcardStudyItemDto
            {
                Id = picked.Id,
                LanguageId = picked.LanguageId,
                LanguageCode = picked.Language?.Code ?? langCode,
                LanguageName = picked.Language?.Name ?? langCode,
                FlagIcon = picked.Language?.FlagIcon ?? "🌐",
                Category = picked.Category,
                FrontWordOrPhrase = picked.FrontWordOrPhrase,
                BackMeaning = picked.BackMeaning,
                ExampleSentence = picked.ExampleSentence,
                PronunciationHint = picked.PronunciationHint,
                DifficultyLevel = picked.DifficultyLevel
            };
        }

        return new DailyPhrasesShowcaseDto
        {
            EnglishPhrase = await PickForCodeAsync("en"),
            FrenchPhrase = await PickForCodeAsync("fr")
        };
    }

    public Task<int> GetTotalCountAsync(CancellationToken ct = default)
        => _context.Flashcards.AsNoTracking().CountAsync(ct);
}
