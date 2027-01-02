using static Nights.Infrastructure.Ui;

namespace Nights.Services.Games.Modules;

/// <summary>
/// Runeward: karanlık, sıra tabanlı deste oyunu. Java ile ayrı depoda geliştirilir; tarayıcı için derlenmiş
/// hâli wwwroot/games/runeward altında durur (oyun deposunda: ./gradlew :web:site).
/// </summary>
public sealed class RunewardGameModule : IGameModule
{
    public const string GameSlug = "runeward";

    /// <summary>Oyundaki en derin yer ve bir derinlikte kazanılabilecek en çok savaş (Campaign.MAX_DEPTH, RunMap).</summary>
    private const int MaxDepth = 50, MaxBattlesPerDepth = 10;
    private const int DepthPoints = 1000, BattlePoints = 100;

    public string Slug => GameSlug;
    public string Title => "Runeward";
    public string Description => T("Karanlık, sıra tabanlı bir deste oyunu. Desteni kur, düşmanın hamlesini önceden oku, derine in; ölürsen külle dön ve güçlenip yeniden dene.", "A grim turn-based deckbuilder. Build your deck, read what every enemy is about to do and descend; when you die, return with ash, grow stronger and try again.");
    public string IconClass => "icon-runeward";
    public string Category => T("Deste & Strateji", "Deckbuilder & Strategy");
    public string? Cover => GameSlug;
    public GameFacts Facts => new(T("1 kişi", "1 player"), Solo: true, Ai: true, T("Oda kodu gerekmez", "No room code needed"));
    public string? TechStack => "Java, libGDX, TeaVM";
    public string? SourceUrl => "https://github.com/aakyol2855/Runeward";
    public bool IsActive => true;
    public int SortOrder => 6;
    public int DefaultTop1Points => 100;
    public ScoreSortOrder SortOrderType => ScoreSortOrder.DescendingByScore;
    public string ScriptPath => "/js/games/runeward.js";
    public string? StylePath => "/css/games/game-frame.css";

    public IReadOnlyList<GameDifficultyOption> Difficulties => new List<GameDifficultyOption>
    {
        new("expedition", T("Sefer", "Expedition"), 1.0, T("En derin sefer", "The deepest run"))
    };

    /// <summary>CompletedCells: kazanılan savaş. Puan, geçilen derinlik ve savaş sayısından başka bir şey içeremez.</summary>
    public bool ValidateSubmission(GameScoreSubmissionDto submission)
    {
        if (submission == null || !Difficulties.Any(d =>
                string.Equals(d.Key, submission.Difficulty, StringComparison.OrdinalIgnoreCase)))
            return false;

        var battles = submission.CompletedCells;
        // En yüksek oyun hızında bile bir savaş birkaç saniyeden kısa sürmez
        if (battles is < 1 or > MaxDepth * MaxBattlesPerDepth
            || submission.DurationSeconds is < 5 or > 14400
            || battles > submission.DurationSeconds / 2 + 1
            || submission.Mistakes != 0)
            return false;

        var depthPart = submission.Score - battles * BattlePoints;
        return depthPart is >= 0 and <= MaxDepth * DepthPoints && depthPart % DepthPoints == 0;
    }

    public int CalculateVerifiedScore(GameScoreSubmissionDto submission) => submission.Score;
}
