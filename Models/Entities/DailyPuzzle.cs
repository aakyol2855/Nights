namespace Nights.Models.Entities;

/// <summary>
/// Mübareze Günlük Zeka Bulmacası (Elindeki 3 kartla tek turda rakibi yen / hedef gücü aş).
/// </summary>
public class DailyPuzzle
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;

    /// <summary>Belirli bir güne sabitlenmişse o gün gösterilir; null ise havuzdan günlük otomatik döner.</summary>
    public DateTime? PuzzleDate { get; set; }

    public int EnemyPower { get; set; } = 20;
    public string CardsJson { get; set; } = "[]";
    public string SolutionOrderCsv { get; set; } = "1,2,3";
    public string? Hint { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public ICollection<DailyPuzzleAttempt> Attempts { get; set; } = new List<DailyPuzzleAttempt>();
}

public class DailyPuzzleAttempt
{
    public int Id { get; set; }
    public int DailyPuzzleId { get; set; }
    public DailyPuzzle? DailyPuzzle { get; set; }

    public string? UserId { get; set; }
    public string PlayerName { get; set; } = "Misafir";
    public int ElapsedMilliseconds { get; set; }
    public DateTime SolvedAtUtc { get; set; } = DateTime.UtcNow;
}
