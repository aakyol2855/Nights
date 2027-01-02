using Microsoft.EntityFrameworkCore;
using Nights.Data;
using Nights.Models.Entities;
using Nights.Services.Interfaces;
using static Nights.Infrastructure.Ui;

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
        => _context.Languages.AsNoTracking().OrderBy(l => l.Id).ToListAsync(ct);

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

    /// <summary>Açık dildeki, kapalı bir pakette olmayan kartlar.</summary>
    public static IQueryable<Flashcard> Visible(ApplicationDbContext db) => db.Flashcards.AsNoTracking()
        .Where(f => f.Language != null && f.Language.IsActive && (f.Pack == null || f.Pack.IsActive));

    public async Task<List<FlashcardStudyItemDto>> GetStudyDeckAsync(int languageId, int level, string? category, bool? phrases, string? userId, bool onlyHard = false, CancellationToken ct = default)
    {
        // Zorlanılan kartlar bütün seviyelerden gelir; önceki seviyedeki bir eksik gözden kaçmasın
        var query = Visible(_context).Include(f => f.Language).Where(f => f.LanguageId == languageId);
        query = onlyHard
            ? query.Where(f => _context.UserFlashcardProgresses.Any(p => p.UserId == userId && p.FlashcardId == f.Id && p.Status == "Hard"))
            : query.Where(f => f.DifficultyLevel == level);
        if (phrases.HasValue)
            query = query.Where(f => f.IsPhrase == phrases.Value);

        if (!string.IsNullOrWhiteSpace(category))
        {
            var cat = category.Trim();
            query = query.Where(f => f.Category == cat);
        }

        var cards = await query.OrderBy(f => f.Id).ToListAsync(ct);
        Dictionary<int, UserFlashcardProgress> progressMap = new();

        if (!string.IsNullOrWhiteSpace(userId) && cards.Count > 0)
        {
            progressMap = await _context.UserFlashcardProgresses
                .AsNoTracking()
                .Where(p => p.UserId == userId && p.Flashcard!.LanguageId == languageId && (onlyHard ? p.Status == "Hard" : p.Flashcard.DifficultyLevel == level))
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

                return (Priority: priority, NextReview: pr?.NextReviewDateUtc ?? DateTime.MinValue, Item: ToItem(c, status, pr?.ReviewCount ?? 0));
            })
            .OrderBy(x => x.Priority)
            .ThenBy(x => x.NextReview)
            .ThenBy(x => x.Item.Id)
            .Select(x => x.Item)
            .ToList();
    }

    public static FlashcardStudyItemDto ToItem(Flashcard c, string status, int reviewCount) => new FlashcardStudyItemDto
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
        ExampleTranslation = c.ExampleTranslation,
        IsPhrase = c.IsPhrase,
        PronunciationHint = c.PronunciationHint,
        DifficultyLevel = c.DifficultyLevel,
        UserStatus = status,
        ReviewCount = reviewCount
    };

    public Task<List<string>> GetCategoriesAsync(int languageId, int level, CancellationToken ct = default) =>
        Visible(_context).Where(f => f.LanguageId == languageId && f.DifficultyLevel == level)
            .Select(f => f.Category).Distinct().OrderBy(c => c).ToListAsync(ct);

    private static readonly HashSet<string> AllowedProgressStatuses = new(StringComparer.Ordinal)
    {
        "Mastered",
        "Hard",
        "Unknown"
    };

    public async Task<(bool Success, string Message, string Status, DateTime NextReviewUtc)> RecordProgressAsync(string userId, int flashcardId, string status, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(userId))
            return (false, T("İlerlemenizi kaydetmek için giriş yapmalısınız.", "Sign in to save your progress."), "Unknown", DateTime.UtcNow);

        var cleanStatus = (status ?? string.Empty).Trim();
        if (!AllowedProgressStatuses.Contains(cleanStatus))
            return (false, T("Geçersiz ilerleme durumu gönderildi.", "Invalid progress status."), "Unknown", DateTime.UtcNow);

        var normalized = cleanStatus;

        var exists = await _context.Flashcards
            .AsNoTracking()
            .AnyAsync(f => f.Id == flashcardId && f.Language != null && f.Language.IsActive, ct);
        if (!exists) return (false, T("Kart bulunamadı.", "Card not found."), normalized, DateTime.UtcNow);

        var now = DateTime.UtcNow;
        var nextReview = NextReview(normalized, now);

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
            "Mastered" => T("Harika! Bu kart öğrenildi olarak işaretlendi.", "Great! This card is marked as learned."),
            "Hard" => T("Not alındı! Bu kart tekrarında daha sık karşına çıkacak.", "Noted! You will see this card more often."),
            _ => T("Tekrar listesine eklendi.", "Added to your review list.")
        };
        return (true, msg, normalized, nextReview);
    }

    private static DateTime NextReview(string status, DateTime now) => status switch
    {
        "Mastered" => now.AddDays(7),
        "Hard" => now.AddHours(4),
        _ => now.AddMinutes(30)
    };

    /// <summary>Bir testin sonuçlarını tek seferde işler; bağlamda bekleyen diğer kayıtlar da birlikte yazılır.</summary>
    public async Task RecordManyAsync(string userId, IReadOnlyDictionary<int, string> statuses, CancellationToken ct = default)
    {
        var ids = statuses.Keys.ToList();
        var now = DateTime.UtcNow;
        var rows = await _context.UserFlashcardProgresses.Where(p => p.UserId == userId && ids.Contains(p.FlashcardId)).ToDictionaryAsync(p => p.FlashcardId, ct);
        // Test sürerken silinen kart atlanır
        foreach (var id in await _context.Flashcards.Where(f => ids.Contains(f.Id)).Select(f => f.Id).ToListAsync(ct))
        {
            if (!rows.TryGetValue(id, out var row)) _context.UserFlashcardProgresses.Add(row = new UserFlashcardProgress { UserId = userId, FlashcardId = id });
            row.Status = statuses[id];
            row.NextReviewDateUtc = NextReview(row.Status, now);
            row.ReviewCount++;
            row.LastReviewedAtUtc = now;
        }
        await _context.SaveChangesAsync(ct);
    }

    public async Task<(List<Flashcard> Cards, int Total)> GetForAdminAsync(int? languageId, int? level, string? search, CancellationToken ct = default)
    {
        var query = _context.Flashcards.AsNoTracking().Include(f => f.Language).AsQueryable();
        if (languageId.HasValue) query = query.Where(f => f.LanguageId == languageId.Value);
        if (level.HasValue) query = query.Where(f => f.DifficultyLevel == level.Value);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var text = search.Trim();
            query = query.Where(f => f.FrontWordOrPhrase.Contains(text) || f.BackMeaning.Contains(text));
        }
        return (await query.OrderByDescending(f => f.Id).Take(100).ToListAsync(ct), await query.CountAsync(ct));
    }

    public async Task<(bool Success, string Message)> CreateFlashcardAsync(
        int languageId, string category, string front, string back, string? example, string? pronunciation, int difficulty, bool isPhrase, string performedBy, CancellationToken ct = default)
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
            DifficultyLevel = Math.Clamp(difficulty, 1, 6),
            IsPhrase = isPhrase,
            CreatedAtUtc = DateTime.UtcNow
        };

        _context.Flashcards.Add(card);
        await _context.SaveChangesAsync(ct);

        await _auditLogService.LogAsync("FlashcardCreated", $"Yeni dil kartı eklendi: '{card.FrontWordOrPhrase}'.", "Flashcard", card.Id.ToString(), "Information", performedBy, component: "FlashcardService", ct: ct);
        return (true, "Dil kartı başarıyla eklendi.");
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
            // Günün kelimesi ana sayfadadır: bütün kartlar değil, yalnızca seçilen okunur
            var cards = Visible(_context).Include(f => f.Language).Where(f => f.Language!.Code == langCode);
            var count = await cards.CountAsync(ct);
            if (count == 0) return null;
            var picked = await cards.OrderBy(f => f.Id).Skip(daySeed * 37 % count).FirstAsync(ct);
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
