using static Nights.Infrastructure.Ui;

namespace Nights.Services.Games.Modules;

/// <summary>
/// 4 zorluk seviyeli (Kolay, Orta, Zor, İmkansız) %100 istemci taraflı Sudoku modülü.
/// </summary>
public sealed class SudokuGameModule : IGameModule
{
    public string Slug => "sudoku";
    public string Title => "Divan Sudoku";
    public string Description => T("Tek çözümlü 9x9 klasik mantık bulmacası. Kalem (not) modu, satır/blok aydınlatması ve 4 farklı ustalık derecesi.", "The classic 9x9 logic puzzle with a single solution. Pencil notes, row and box highlighting, and four levels of mastery.");
    public string IconClass => "icon-sudoku";
    public string Category => T("Zeka & Mantık", "Mind & Logic");
    public GameFacts Facts => new(T("1 kişi, Arena'da 2–4", "1 player, 2–4 in Arena"), Solo: true, Ai: false, T("Kod yalnızca Arena özel odasında", "Code only for private Arena rooms"));
    public bool IsActive => true;
    public int SortOrder => 1;
    public int DefaultTop1Points => 60;

    public IReadOnlyList<GameDifficultyOption> Difficulties => new List<GameDifficultyOption>
    {
        new("easy", T("Kolay", "Easy"), 0.70, T("40 İpucu • Başlangıç", "40 clues • Starter")),
        new("medium", T("Orta", "Medium"), 1.00, T("33 İpucu • Dengeli", "33 clues • Balanced")),
        new("hard", T("Zor", "Hard"), 1.30, T("27 İpucu • Üstad", "27 clues • Master")),
        new("impossible", T("İmkansız", "Impossible"), 1.60, T("23 İpucu • Divan Sınavı", "23 clues • The Divan exam"))
    };

    public string ScriptPath => "/js/games/sudoku-game.js";
    public string? StylePath => "/css/games/sudoku.css";
    public ScoreSortOrder SortOrderType => ScoreSortOrder.DescendingByScore;

    public bool ValidateSubmission(GameScoreSubmissionDto submission)
    {
        if (submission == null || string.IsNullOrWhiteSpace(submission.Difficulty))
            return false;

        var diff = Difficulties.FirstOrDefault(d =>
            string.Equals(d.Key, submission.Difficulty, StringComparison.OrdinalIgnoreCase));

        if (diff == null)
            return false;

        // Tamamlanan hücre kontrolü (9x9 = 81 hücre)
        if (submission.CompletedCells != 81)
            return false;

        // Hata sayısı mantık sınırı
        if (submission.Mistakes < 0 || submission.Mistakes > 60)
            return false;

        // Anti-cheat minimum ve maksimum süre sınırları (saniye)
        var minSeconds = diff.Key switch
        {
            "easy" => 15,
            "medium" => 25,
            "hard" => 35,
            "impossible" => 45,
            _ => 15
        };

        if (submission.DurationSeconds < minSeconds || submission.DurationSeconds > 14400)
            return false;

        if (submission.Mistakes >= 3)
            return false;

        return true;
    }

    public int CalculateVerifiedScore(GameScoreSubmissionDto submission)
    {
        var diff = Difficulties.First(d =>
            string.Equals(d.Key, submission.Difficulty, StringComparison.OrdinalIgnoreCase));

        var targetSeconds = diff.Key switch
        {
            "easy" => 360,
            "medium" => 600,
            "hard" => 900,
            "impossible" => 1500,
            _ => 360
        };

        var flawlessBonus = submission.Mistakes == 0
            ? diff.Key switch
            {
                "easy" => 150,
                "medium" => 300,
                "hard" => 500,
                "impossible" => 750,
                _ => 150
            }
            : 0;

        var basePoints = (int)Math.Round(1000 * diff.Multiplier);
        var timeBonus = Math.Max(0, (int)Math.Round((targetSeconds - submission.DurationSeconds) * 1.5 * diff.Multiplier));
        var mistakePenalty = submission.Mistakes * 50;

        return Math.Max(100, basePoints + timeBonus - mistakePenalty + flawlessBonus);
    }
}
