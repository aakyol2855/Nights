namespace Nights.Services.Games.Modules;

public sealed class TabooGameModule : IGameModule
{
    public string Slug => "tabu";
    public string Title => "Tabu";
    public string Description => "Yasaklı 5 kelimeyi kullanmadan takımına anlat! Tek cihazda Pass & Play veya davet kodlu çoklu cihaz odası.";
    public string IconClass => "icon-taboo";
    public string Category => "Parti & Kelime";
    public string? Cover => "tabu";
    public bool IsActive => true;
    public int SortOrder => 3;
    public int DefaultTop1Points => 80;
    public ScoreSortOrder SortOrderType => ScoreSortOrder.DescendingByScore;
    public string ScriptPath => "/js/games/tabu-game.js";
    public string? StylePath => null;

    public IReadOnlyList<GameDifficultyOption> Difficulties =>
    [
        new("standard", "Standart", 1.0, "Tek / Çoklu Cihaz")
    ];

    public bool ValidateSubmission(GameScoreSubmissionDto submission) => submission.Score >= 0 && submission.Score <= 200;
    public int CalculateVerifiedScore(GameScoreSubmissionDto submission) => Math.Clamp(submission.Score, 0, 200);
}
