namespace Nights.Services.Interfaces;

public sealed class DailySudokuCalendarDayDto
{
    public int Day { get; init; }
    public DateTime Date { get; init; }
    /// <summary>Completed | Failed | None | Future</summary>
    public string Status { get; init; } = "None";
    public string? Difficulty { get; init; }
    public int? ElapsedSeconds { get; init; }
}

public sealed class DailySudokuTodayDto
{
    public DateTime PuzzleDate { get; init; }
    public string Difficulty { get; init; } = "medium";
    public string DifficultyLabel { get; init; } = "Orta";
    public int[] Puzzle { get; init; } = Array.Empty<int>();
    public bool AlreadyPlayed { get; init; }
    public bool IsCompleted { get; init; }
    public bool IsFailed { get; init; }
    public int? ElapsedSeconds { get; init; }
    public int? MistakeCount { get; init; }
    public int? Score { get; init; }
}

public sealed class DailySudokuSubmitResultDto
{
    public bool Success { get; init; }
    public string Message { get; init; } = string.Empty;
    public bool IsCompleted { get; init; }
    public bool IsFailed { get; init; }
    public int MistakeCount { get; init; }
    public int Score { get; init; }
    public bool IsSavedPermanently { get; init; }
}

public sealed class DailySudokuLeaderboardEntryDto
{
    public int Rank { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public string UserId { get; init; } = string.Empty;
    public string PlayerName { get; init; } = string.Empty;
    public string AvatarIcon { get; init; } = "🧭";
    public string AvatarBg { get; init; } = "linear-gradient(135deg,#1e3a5f,#0f172a)";
    public string AvatarImagePath { get; init; } = "/images/avatars/seyyah.webp";
    public string Difficulty { get; init; } = "medium";
    public string DifficultyLabel { get; init; } = "Orta";
    public int MistakeCount { get; init; }
    public int ElapsedSeconds { get; init; }
    public int Score { get; init; }
    public bool IsFlawless => MistakeCount == 0;
    public bool IsCurrentUser { get; init; }
}

public interface IDailySudokuService
{
    DateTime GetTodayTurkeyDate();
    (int[] Puzzle, int[] Solution) GenerateDeterministicSudoku(string difficulty, int seed);
    Task<DailySudokuTodayDto> GetTodayPuzzleAsync(string? userId, CancellationToken ct = default);
    Task<DailySudokuSubmitResultDto> SubmitTodayAttemptAsync(
        string? userId, int[] board, int elapsedSeconds, CancellationToken ct = default);
    Task<List<DailySudokuCalendarDayDto>> GetMonthlyCalendarAsync(string userId, int year, int month, CancellationToken ct = default);
    Task<int> GetCurrentStreakAsync(string userId, CancellationToken ct = default);
    Task<List<DailySudokuLeaderboardEntryDto>> GetTodayLeaderboardAsync(int take = 10, string? currentUserId = null, CancellationToken ct = default);
}
