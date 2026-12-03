namespace Nights.Services.Games.Modules;

/// <summary>
/// Osmanlı mimarisi estetiğinde fizik tabanlı kule inşa oyunu ("Kule-i Mimar").
/// HTML5 Canvas 2D rijit cisim fiziği, rüzgâr kuvveti ve Mimar Tılsımları ile çalışır.
/// </summary>
public sealed class KuleMimarGameModule : IGameModule
{
    public string Slug => "kule-mimar";
    public string Title => "Kule-i Mimar";
    public string Description => "Osmanlı mimarisi estetiğinde fizik tabanlı kule inşa oyunu! Kesme taş ve İznik çinili blokları rüzgâra karşı dengede tut, tılsımlarla alem seviyesine ulaş.";
    public string IconClass => "icon-kule-mimar";
    public string Category => "Fizik & Denge";
    public bool IsActive => true;
    public int SortOrder => 5;
    public int DefaultTop1Points => 100;
    public ScoreSortOrder SortOrderType => ScoreSortOrder.DescendingByScore;
    public string ScriptPath => "/js/games/kule-mimar.js";
    public string? StylePath => "/css/games/kule-mimar.css";

    public IReadOnlyList<GameDifficultyOption> Difficulties { get; } = new List<GameDifficultyOption>
    {
        new("race", "Kubbe Yüksekliği", 1.15, "Zamana Karşı (Alem Hedefi)"),
        new("survival", "3 Can Denge Sınavı", 1.30, "Hayatta Kalma")
    };

    public bool ValidateSubmission(GameScoreSubmissionDto submission)
    {
        if (submission == null || string.IsNullOrWhiteSpace(submission.Difficulty))
            return false;

        var validDiff = Difficulties.Any(d =>
            string.Equals(d.Key, submission.Difficulty, StringComparison.OrdinalIgnoreCase));

        return validDiff
               && submission.Score >= 50
               && submission.Score <= 25000
               && submission.DurationSeconds >= 3
               && submission.DurationSeconds <= 7200;
    }

    public int CalculateVerifiedScore(GameScoreSubmissionDto submission)
    {
        return Math.Clamp(submission.Score, 0, 25000);
    }
}
