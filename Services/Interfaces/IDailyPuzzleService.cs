using Nights.Models.Entities;

namespace Nights.Services.Interfaces;

public sealed class PuzzleCardDto
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Img { get; set; } = string.Empty;
    public int Power { get; set; }
    public string Effect { get; set; } = "none"; // none | horn_double | crit_bonus | spy_boost
    public string Description { get; set; } = string.Empty;
}

public sealed class PuzzleCardTemplateDto
{
    public string Key { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string Img { get; init; } = string.Empty;
    public int Power { get; init; }
    public string Effect { get; init; } = "none";
    public string Description { get; init; } = string.Empty;
}

public sealed class DailyPuzzleViewDto
{
    public int Id { get; init; }
    public string Title { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public int EnemyPower { get; init; }
    public int MaxSelectableCards { get; init; } = 3;
    public List<PuzzleCardDto> Cards { get; init; } = new();
    public string? Hint { get; init; }
    public int TodaySolveCount { get; init; }
}

public sealed class PuzzleLeaderboardEntryDto
{
    public int Rank { get; init; }
    public string PlayerName { get; init; } = string.Empty;
    public bool IsGuest { get; init; }
    public int ElapsedMilliseconds { get; init; }
    public string PuzzleTitle { get; init; } = string.Empty;
    public DateTime SolvedAtUtc { get; init; }
}

public sealed class MubarezeWinLeaderboardEntryDto
{
    public int Rank { get; init; }
    public string PlayerName { get; init; } = string.Empty;
    public int Wins { get; init; }
    public int BestScore { get; init; }
}

public interface IDailyPuzzleService
{
    IReadOnlyList<PuzzleCardTemplateDto> GetCardCatalog();
    Task<DailyPuzzleViewDto?> GetTodayPuzzleAsync(CancellationToken ct = default);
    Task<(bool Success, bool IsSolved, string Message, int FinalPower)> SubmitSolutionAsync(
        int puzzleId, int[] playedCardIds, int elapsedMs, string? userId, string playerName, CancellationToken ct = default);
    Task<List<PuzzleLeaderboardEntryDto>> GetFastestSolversAsync(int top = 10, CancellationToken ct = default);
    Task<List<MubarezeWinLeaderboardEntryDto>> GetMubarezeTopWinnersAsync(int top = 10, CancellationToken ct = default);

    // Admin CRUD
    Task<List<DailyPuzzle>> GetAllForAdminAsync(CancellationToken ct = default);
    Task<(bool Success, string Message)> CreatePuzzleFromCardKeysAsync(
        string title, string description, DateTime? puzzleDate, int? customEnemyPower,
        string[] selectedCardKeys, string? hint, string performedBy, CancellationToken ct = default);
    Task<(bool Success, string Message)> ToggleActiveAsync(int id, string performedBy, CancellationToken ct = default);
    Task<(bool Success, string Message)> DeletePuzzleAsync(int id, string performedBy, CancellationToken ct = default);
    Task<int> GetTotalAttemptsCountAsync(CancellationToken ct = default);
}
