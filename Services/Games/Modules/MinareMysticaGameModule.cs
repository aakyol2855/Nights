using static Nights.Infrastructure.Ui;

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
    public string Description => T("Fizik tabanlı büyücü kulesi oyunu! Blokları rüzgâra karşı dengede tut, büyülerle kuleni sağlamlaştır, lanetlerle rakibini zorla. Beş mod, yapay zekâ rakipler ve arkadaşlarınla çevrimiçi odalar.", "A physics-based wizard tower game! Balance your blocks against the wind, strengthen your tower with spells and trouble your rival with curses. Five modes, AI opponents and online rooms with friends.");
    public string IconClass => "icon-minare-mystica";
    public string Category => T("Fizik & Denge", "Physics & Balance");
    public string? Cover => "minare-mystica";
    public GameFacts Facts => new(T("1–4 kişi", "1–4 players"), Solo: true, Ai: true, T("Kod yalnızca çevrimiçi özel odada", "Code only for private online rooms"));
    public bool IsActive => true;
    public int SortOrder => 5;
    public int DefaultTop1Points => 100;
    public ScoreSortOrder SortOrderType => ScoreSortOrder.DescendingByScore;
    public string ScriptPath => "/js/games/minare-mystica.js";
    public string? StylePath => "/css/games/game-frame.css";
    public string? TechStack => "TypeScript, Planck.js, WebSocket";
    public string? SourceUrl => "https://github.com/aakyol2855/Minare-Mystica";

    public IReadOnlyList<GameDifficultyOption> Difficulties => new List<GameDifficultyOption>
    {
        new("race", T("Yarış", "Race"), 1.15, T("Bitiş çizgisine ilk ulaşan", "First to the finish line")),
        new("survival", T("Hayatta kalma", "Survival"), 1.30, T("Üç can, tüm bloklar", "Three lives, every block")),
        new("puzzle", T("Bulmaca", "Puzzle"), 1.20, T("15 ada", "15 islands")),
        new("endless", T("Sonsuz kule", "Endless tower"), 1.40, T("Tavan yok", "No ceiling")),
        new("scales", T("Kristal terazisi", "Crystal scales"), 1.30, T("Dört aşamalı denge", "Four-stage balance"))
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
