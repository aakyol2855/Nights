namespace Nights.Models.Entities;

public class UserProfile
{
    public int Id { get; set; }
    public string UserId { get; set; } = string.Empty;
    public string AvatarKey { get; set; } = "avatar-seyyah";
    public string? Bio { get; set; }
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}

public class UserAchievement
{
    public int Id { get; set; }
    public string UserId { get; set; } = string.Empty;
    public string BadgeKey { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Icon { get; set; } = "🏅";
    public DateTime UnlockedAtUtc { get; set; } = DateTime.UtcNow;
}

public class DailySudokuAttempt
{
    public int Id { get; set; }
    public string UserId { get; set; } = string.Empty;
    public DateTime PuzzleDate { get; set; } // TRT takvim günü (yyyy-MM-dd)
    public string Difficulty { get; set; } = "medium"; // easy | medium | hard
    public bool IsCompleted { get; set; }
    public bool IsFailed { get; set; }
    public int ElapsedSeconds { get; set; }
    public int MistakeCount { get; set; }
    public int Score { get; set; }
    public DateTime PlayedAtUtc { get; set; } = DateTime.UtcNow;
}

public class GameRoomStat
{
    public int Id { get; set; }
    public string UserId { get; set; } = string.Empty;
    public string GameSlug { get; set; } = string.Empty; // sudoku-duel | tabu | vampir-koylu
    public bool IsWin { get; set; }
    public DateTime PlayedAtUtc { get; set; } = DateTime.UtcNow;
}

public class TabooCard
{
    public int Id { get; set; }
    public string Word { get; set; } = string.Empty;
    public string Forbidden1 { get; set; } = string.Empty;
    public string Forbidden2 { get; set; } = string.Empty;
    public string Forbidden3 { get; set; } = string.Empty;
    public string Forbidden4 { get; set; } = string.Empty;
    public string Forbidden5 { get; set; } = string.Empty;
    public string Category { get; set; } = "Genel";
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}
