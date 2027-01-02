using static Nights.Infrastructure.Ui;

namespace Nights.Services.Games.Modules;

public sealed class TabooGameModule : IGameModule
{
    public string Slug => "tabu";
    public string Title => T("Tabu", "Taboo");
    public string Description => T("Yasaklı 5 kelimeyi kullanmadan takımına anlat! Tek cihazı elden ele gezdirin ya da davet kodlu odada birden çok cihazla oynayın.", "Describe the word to your team without using the 5 forbidden ones! Pass one device around, or open a room with an invite code for several devices. The word cards are in Turkish.");
    public string IconClass => "icon-taboo";
    public string Category => T("Parti & Kelime", "Party & Words");
    public string? Cover => "tabu";
    public GameFacts Facts => new(T("2 takım, 4+ kişi", "2 teams, 4+ players"), Solo: false, Ai: false, T("Tek cihazda kod gerekmez", "No code needed on one device"));
    public bool IsActive => true;
    public int SortOrder => 3;
    public int DefaultTop1Points => 80;
    public ScoreSortOrder SortOrderType => ScoreSortOrder.DescendingByScore;
    public string ScriptPath => "/js/games/tabu-game.js";
    public string? StylePath => null;

    public IReadOnlyList<GameDifficultyOption> Difficulties =>
    [
        new("standard", T("Standart", "Standard"), 1.0, T("Tek / Çoklu Cihaz", "One / several devices"))
    ];

    public bool ValidateSubmission(GameScoreSubmissionDto submission) => submission.Score >= 0 && submission.Score <= 200;
    public int CalculateVerifiedScore(GameScoreSubmissionDto submission) => Math.Clamp(submission.Score, 0, 200);
}
