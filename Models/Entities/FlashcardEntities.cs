namespace Nights.Models.Entities;

public class Language
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty; // en, fr, de, ar
    public string Name { get; set; } = string.Empty; // İngilizce, Fransızca
    public string FlagIcon { get; set; } = "🌐";
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public ICollection<Flashcard> Flashcards { get; set; } = new List<Flashcard>();
}

public class Flashcard
{
    public int Id { get; set; }
    public int LanguageId { get; set; }
    public Language? Language { get; set; }

    public string Category { get; set; } = "Günlük Konuşma";
    public string FrontWordOrPhrase { get; set; } = string.Empty;
    public string BackMeaning { get; set; } = string.Empty;
    public string? ExampleSentence { get; set; }
    public string? PronunciationHint { get; set; }
    public int DifficultyLevel { get; set; } = 1; // 1: Başlangıç, 2: Orta, 3: İleri
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public ICollection<UserFlashcardProgress> ProgressRecords { get; set; } = new List<UserFlashcardProgress>();
}

public class UserFlashcardProgress
{
    public int Id { get; set; }
    public string UserId { get; set; } = string.Empty;
    public int FlashcardId { get; set; }
    public Flashcard? Flashcard { get; set; }

    /// <summary>Unknown | Hard | Mastered</summary>
    public string Status { get; set; } = "Unknown";
    public DateTime NextReviewDateUtc { get; set; } = DateTime.UtcNow;
    public int ReviewCount { get; set; } = 0;
    public DateTime LastReviewedAtUtc { get; set; } = DateTime.UtcNow;
}
