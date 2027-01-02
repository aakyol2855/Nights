using static Nights.Infrastructure.Ui;

namespace Nights.Services.Games.Modules;

public sealed class VampireGameModule : IGameModule
{
    public string Slug => "vampir-koylu";
    public string Title => T("Vampir Köylü", "Vampire Village");
    public string Description => T("4–12 kişilik sosyal çıkarım oyunu! Vampir, Doktor, Gözcü ve Deli gece hamlesini yapar; köy gündüz oylamayla karar verir.", "A social deduction game for 4–12 players! Vampire, Doctor, Seer and Fool act at night, then the village votes by day.");
    public string IconClass => "icon-vampire";
    public string Category => T("Sosyal Çıkarım", "Social Deduction");
    public string? Cover => "vampir-koylu";
    public GameFacts Facts => new(T("4–12 kişi", "4–12 players"), Solo: false, Ai: false, T("Oda kodu veya açık oda", "Room code or open room"));
    public bool IsActive => true;
    public int SortOrder => 4;
    public int DefaultTop1Points => 100;
    public ScoreSortOrder SortOrderType => ScoreSortOrder.DescendingByScore;
    public string ScriptPath => "/js/games/vampir-game.js";
    public string? StylePath => null;

    public IReadOnlyList<GameDifficultyOption> Difficulties =>
    [
        new("standard", T("4-12 Oyuncu", "4-12 players"), 1.0, T("Sosyal Çıkarım", "Social Deduction"))
    ];

    public bool ValidateSubmission(GameScoreSubmissionDto submission) => submission.Score >= 0 && submission.Score <= 500;
    public int CalculateVerifiedScore(GameScoreSubmissionDto submission) => Math.Clamp(submission.Score, 0, 500);
}
