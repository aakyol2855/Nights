namespace Nights.Services.Games;

/// <param name="Players">Kaç kişilik olduğu.</param>
/// <param name="Solo">Tek başına oynanabilir mi.</param>
/// <param name="Ai">Yapay zekâ rakip var mı.</param>
/// <param name="Room">Oda kodunun ne zaman gerektiği.</param>
public sealed record GameFacts(string Players, bool Solo, bool Ai, string Room);

/// <summary>
/// Tak-çıkar (Plugin / Strategy) oyun modülü sözleşmesi.
/// Yeni bir oyun eklemek için yalnızca bu arayüzü implemente edip DI'a kaydetmek yeterlidir;
/// OyunhaneController, veritabanı şeması ve Top-Tier List sistemi otomatik uyum sağlar.
/// </summary>
public interface IGameModule
{
    string Slug { get; }
    string Title { get; }
    string Description { get; }
    string IconClass { get; }
    string Category { get; }

    /// <summary>/images/games/covers altındaki kapağın adı (uzantısız). Oyunhane kartında ve paylaşım görselinde kullanılır.</summary>
    string? Cover => null;

    /// <summary>Oyun kartında tek bakışta gösterilen bilgiler.</summary>
    GameFacts Facts { get; }

    /// <summary>Oyun Projeler'e eklenirken formu dolduran teknoloji listesi ve kaynak adresi.</summary>
    string? TechStack => null;
    string? SourceUrl => null;

    bool IsActive { get; }
    int SortOrder { get; }

    /// <summary>
    /// Veritabanında özel GameSetting kaydı yoksa 1. sıra için kullanılacak varsayılan baz Tier Puanı.
    /// </summary>
    int DefaultTop1Points { get; }

    IReadOnlyList<GameDifficultyOption> Difficulties { get; }

    string ScriptPath { get; }
    string? StylePath { get; }

    ScoreSortOrder SortOrderType { get; }

    /// <summary>
    /// Sunucu tarafında temel mantık ve anti-cheat doğrulaması yapar.
    /// </summary>
    bool ValidateSubmission(GameScoreSubmissionDto submission);

    /// <summary>
    /// İstemciden gelen veriye göre sunucu otoriteli nihai skoru hesaplar / sınırlar.
    /// </summary>
    int CalculateVerifiedScore(GameScoreSubmissionDto submission);
}
