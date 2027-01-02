namespace Nights.Services.Games.Modules;

/// <summary>
/// Minare-Mystica: fizik tabanlı büyücü kulesi oyunu. Oyunun kendisi ayrı depoda geliştirilir ve
/// derlenmiş hâliyle wwwroot/games/minare-mystica altında durur (oyun deposunda: npm run build:divan).
/// </summary>
public sealed class MinareMysticaGameModule : IGameModule
{
    public const string GameSlug = "minare-mystica";
    /// <summary>Bu oyunun yerini aldığı eski oyun; eski bağlantılar ve rozetler için.</summary>
    public const string OldSlug = "kule-mimar";

    public string Slug => GameSlug;
    public string Title => "Minare-Mystica";
    public string Description => "Fizik tabanlı büyücü kulesi oyunu! Blokları rüzgâra karşı dengede tut, büyülerle kuleni sağlamlaştır, lanetlerle rakibini zorla. Beş mod, yapay zekâ rakipler ve arkadaşlarınla çevrimiçi odalar.";
    public string IconClass => "icon-minare-mystica";
    public string Category => "Fizik & Denge";
    public string? Cover => "minare-mystica";
    public bool IsActive => true;
    public int SortOrder => 5;
    public int DefaultTop1Points => 100;
    public ScoreSortOrder SortOrderType => ScoreSortOrder.DescendingByScore;
    public string ScriptPath => "/js/games/minare-mystica.js";
    public string? StylePath => "/css/games/minare-mystica.css";

    public IReadOnlyList<GameDifficultyOption> Difficulties { get; } = new List<GameDifficultyOption>
    {
        new("race", "Yarış", 1.15, "Bitiş çizgisine ilk ulaşan"),
        new("survival", "Hayatta kalma", 1.30, "Üç can, tüm bloklar"),
        new("puzzle", "Bulmaca", 1.20, "15 ada"),
        new("endless", "Sonsuz kule", 1.40, "Tavan yok"),
        new("scales", "Kristal terazisi", 1.30, "Dört aşamalı denge")
    };

    public bool ValidateSubmission(GameScoreSubmissionDto submission)
    {
        if (submission == null || !Difficulties.Any(d =>
                string.Equals(d.Key, submission.Difficulty, StringComparison.OrdinalIgnoreCase)))
            return false;

        // CompletedCells: dizilen blok. Oyunda bir blok yaklaşık bir saniyeden hızlı inmez.
        return submission.Score is > 0 and <= 50000
               && submission.DurationSeconds is >= 5 and <= 14400
               && submission.Mistakes is >= 0 and <= 5000
               && submission.CompletedCells >= 1
               && submission.CompletedCells <= submission.DurationSeconds * 2 + 5;
    }

    public int CalculateVerifiedScore(GameScoreSubmissionDto submission) => Math.Clamp(submission.Score, 0, 50000);
}
