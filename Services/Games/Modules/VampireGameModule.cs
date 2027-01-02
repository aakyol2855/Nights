namespace Nights.Services.Games.Modules;

public sealed class VampireGameModule : IGameModule
{
    public string Slug => "vampir-koylu";
    public string Title => "Vampir Köylü";
    public string Description => "4–12 kişilik sosyal çıkarım oyunu! Vampir, Doktor, Gözcü ve Deli (Feign mekaniği) ile gece aksiyonları ve gündüz oylaması.";
    public string IconClass => "icon-vampire";
    public string Category => "Sosyal Çıkarım";
    public string? Cover => "vampir-koylu";
    public bool IsActive => true;
    public int SortOrder => 4;
    public int DefaultTop1Points => 100;
    public ScoreSortOrder SortOrderType => ScoreSortOrder.DescendingByScore;
    public string ScriptPath => "/js/games/vampir-game.js";
    public string? StylePath => null;

    public IReadOnlyList<GameDifficultyOption> Difficulties =>
    [
        new("standard", "4-12 Oyuncu", 1.0, "Sosyal Çıkarım")
    ];

    public bool ValidateSubmission(GameScoreSubmissionDto submission) => submission.Score >= 0 && submission.Score <= 500;
    public int CalculateVerifiedScore(GameScoreSubmissionDto submission) => Math.Clamp(submission.Score, 0, 500);
}
