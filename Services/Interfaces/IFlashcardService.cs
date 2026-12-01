using Nights.Models.Entities;

namespace Nights.Services.Interfaces;

public sealed class FlashcardStudyItemDto
{
    public int Id { get; init; }
    public int LanguageId { get; init; }
    public string LanguageCode { get; init; } = string.Empty;
    public string LanguageName { get; init; } = string.Empty;
    public string FlagIcon { get; init; } = "🌐";
    public string Category { get; init; } = string.Empty;
    public string FrontWordOrPhrase { get; init; } = string.Empty;
    public string BackMeaning { get; init; } = string.Empty;
    public string? ExampleSentence { get; init; }
    public string? PronunciationHint { get; init; }
    public int DifficultyLevel { get; init; } = 1;
    public string UserStatus { get; init; } = "Unknown";
    public int ReviewCount { get; init; }
}

public sealed class DailyPhrasesShowcaseDto
{
    public FlashcardStudyItemDto? EnglishPhrase { get; init; }
    public FlashcardStudyItemDto? FrenchPhrase { get; init; }
}

public interface IFlashcardService
{
    Task<List<Language>> GetActiveLanguagesAsync(CancellationToken ct = default);
    Task<List<Language>> GetAllLanguagesAsync(CancellationToken ct = default);
    Task<(bool Success, string Message)> CreateLanguageAsync(string code, string name, string flagIcon, string performedBy, CancellationToken ct = default);
    Task<(bool Success, string Message)> ToggleLanguageAsync(int id, string performedBy, CancellationToken ct = default);

    Task<List<FlashcardStudyItemDto>> GetStudyDeckAsync(int? languageId, string? category, string? userId, CancellationToken ct = default);
    Task<List<string>> GetCategoriesAsync(int? languageId, CancellationToken ct = default);
    Task<(bool Success, string Message, string Status, DateTime NextReviewUtc)> RecordProgressAsync(string userId, int flashcardId, string status, CancellationToken ct = default);

    Task<List<Flashcard>> GetAllForAdminAsync(int? languageId = null, CancellationToken ct = default);
    Task<(bool Success, string Message)> CreateFlashcardAsync(int languageId, string category, string front, string back, string? example, string? pronunciation, int difficulty, string performedBy, CancellationToken ct = default);
    Task<(bool Success, string Message)> UpdateFlashcardAsync(int id, int languageId, string category, string front, string back, string? example, string? pronunciation, int difficulty, string performedBy, CancellationToken ct = default);
    Task<(bool Success, string Message)> DeleteFlashcardAsync(int id, string performedBy, CancellationToken ct = default);

    Task<DailyPhrasesShowcaseDto> GetDailyPhrasesAsync(CancellationToken ct = default);
    Task<int> GetTotalCountAsync(CancellationToken ct = default);
}
