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
    /// <summary>1: A1, 2: A2, 3: B1, 4: B2, 5: C1, 6: C2</summary>
    public int DifficultyLevel { get; set; } = 1;
    public string? ExampleTranslation { get; set; }
    /// <summary>Tek kelime değil, kalıp ya da deyim</summary>
    public bool IsPhrase { get; set; }

    // Paketten gelen kartlar; elle eklenenlerde boştur
    public int? PackId { get; set; }
    public FlashcardPack? Pack { get; set; }
    public string? Key { get; set; }
    public string? ContentHash { get; set; }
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

/// <summary>Yönetim sayfasından yüklenen dil kartı paketi.</summary>
public class FlashcardPack
{
    public int Id { get; set; }
    public string Key { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public bool IsActive { get; set; }
    public DateTime? CompletedAtUtc { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public ICollection<Flashcard> Cards { get; set; } = new List<Flashcard>();
}

/// <summary>Üyenin bir dildeki seviyesi.</summary>
public class UserLanguageLevel
{
    public int Id { get; set; }
    public string UserId { get; set; } = string.Empty;
    public int LanguageId { get; set; }
    public Language? Language { get; set; }
    public int Level { get; set; }
    /// <summary>Sınavla geçilen en yüksek seviye; üye buraya kadar sınavsız dönebilir. 0: hiç sınav geçmedi.</summary>
    public int ProvenLevel { get; set; }
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}

/// <summary>"Kendimi dene" testinin puanı: üyenin kendi seviyesi ve önceki seviyeler ayrı.</summary>
public class UserLanguageTest
{
    public int Id { get; set; }
    public string UserId { get; set; } = string.Empty;
    public int LanguageId { get; set; }
    public Language? Language { get; set; }
    public int Level { get; set; }
    public int OwnCorrect { get; set; }
    public int OwnTotal { get; set; }
    public int LowerCorrect { get; set; }
    public int LowerTotal { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}
