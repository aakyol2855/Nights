using static Nights.Infrastructure.Ui;

namespace Nights.Services.Games.Modules;

/// <summary>
/// Osmanlı-Türk temalı, 3 şeritli (Piyade, Okçu, Topçu) Best-of-3 taktik kart savaş oyunu ("MÜBAREZE").
/// %100 istemci tarafında (Vanilla JS) çalışır.
/// </summary>
public sealed class MubarezeGameModule : IGameModule
{
    public string Slug => "mubareze";
    public string Title => T("Mübareze", "Mubareze");
    public string Description => T("Osmanlı-Türk ordusuyla 3 savaş hattında (Piyade, Okçu, Topçu) 3 turluk taktik kart savaşı. Casus, Hekim, Mehter ve İklim kartlarıyla rakibi alt edin.", "A three-round tactical card battle with the Ottoman-Turkish army across three lines (infantry, archers, artillery). Outplay your rival with spy, medic, band and weather cards.");
    public string IconClass => "icon-mubareze";
    public string Category => T("Taktik Kart", "Tactical Cards");
    public GameFacts Facts => new(T("1–2 kişi", "1–2 players"), Solo: true, Ai: true, T("Kod yalnızca arkadaşla oynarken", "Code only to play a friend"));
    public bool IsActive => true;
    public int SortOrder => 2;
    public int DefaultTop1Points => 100;

    public IReadOnlyList<GameDifficultyOption> Difficulties => new List<GameDifficultyOption>
    {
        new("apprentice", T("Acemi", "Apprentice"), 0.85, T("Acemi / Apprentice", "Apprentice")),
        new("tactician", T("Serdar", "Tactician"), 1.15, T("Serdar / Tactician", "Tactician")),
        new("grandmaster", T("Veziriazam", "Grandmaster"), 1.50, T("Veziriazam / Grandmaster", "Grandmaster"))
    };

    public string ScriptPath => "/js/games/mubareze-game.js";
    public string? StylePath => "/css/games/mubareze.css";
    public ScoreSortOrder SortOrderType => ScoreSortOrder.DescendingByScore;

    public bool ValidateSubmission(GameScoreSubmissionDto submission)
    {
        if (submission == null || string.IsNullOrWhiteSpace(submission.Difficulty))
            return false;

        var diff = Difficulties.FirstOrDefault(d =>
            string.Equals(d.Key, submission.Difficulty, StringComparison.OrdinalIgnoreCase));

        if (diff == null)
            return false;

        // Mistakes alanı Mübareze'de kaybedilen tur sayısını (0 veya 1) temsil eder (Best-of-3 galibiyet)
        if (submission.Mistakes < 0 || submission.Mistakes > 1)
            return false;

        // CompletedCells alanı maç boyu oyuncunun topladığı toplam savaş gücünü temsil eder
        if (submission.CompletedCells < 10 || submission.CompletedCells > 600)
            return false;

        // Minimum gerçekçi maç süresi (15 sn) ve üst sınır (2 saat)
        if (submission.DurationSeconds < 15 || submission.DurationSeconds > 7200)
            return false;

        return true;
    }

    public int CalculateVerifiedScore(GameScoreSubmissionDto submission)
    {
        var diff = Difficulties.First(d =>
            string.Equals(d.Key, submission.Difficulty, StringComparison.OrdinalIgnoreCase));

        var baseVictory = 1200.0;
        var flawlessBonus = submission.Mistakes == 0 ? 350.0 : 0.0;
        var powerBonus = Math.Min(400.0, submission.CompletedCells * 3.0);
        var speedBonus = Math.Max(0.0, (600 - submission.DurationSeconds) * 0.8);

        var raw = (baseVictory + flawlessBonus + powerBonus + speedBonus) * diff.Multiplier;
        return Math.Max(200, (int)Math.Round(raw));
    }
}
