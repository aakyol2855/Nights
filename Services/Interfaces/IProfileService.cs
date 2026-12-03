using Nights.Models.Entities;

namespace Nights.Services.Interfaces;

public sealed class AvatarCatalogItemDto
{
    public string Key { get; init; } = string.Empty;
    public string Label { get; init; } = string.Empty;
    public string Icon { get; init; } = "🧭";
    public string BgGradient { get; init; } = "linear-gradient(135deg,#1e3a5f,#0f172a)";
    public string ImagePath => $"/images/avatars/{Key}.webp";
}

public sealed class ProfileDashboardViewModel
{
    public string UserId { get; init; } = string.Empty;
    public string UserName { get; init; } = string.Empty;
    public string Email { get; init; } = string.Empty;
    public string AvatarKey { get; init; } = "avatar-seyyah";
    public string? Bio { get; init; }
    public IReadOnlyList<AvatarCatalogItemDto> AvatarCatalog { get; init; } = Array.Empty<AvatarCatalogItemDto>();

    // Sudoku İstatistikleri
    public int SudokuEasyCount { get; init; }
    public int SudokuMediumCount { get; init; }
    public int SudokuHardCount { get; init; }
    public int SudokuImpossibleCount { get; init; }
    public int SudokuTotalMistakes { get; init; }
    public int SudokuFlawlessCount { get; init; }
    public int SudokuDuelWins { get; init; }
    public int SudokuDuelLosses { get; init; }
    public int DailySudokuStreak { get; init; }

    // Mübareze İstatistikleri
    public int MubarezeWins { get; init; }
    public int? DailyPuzzleBestMs { get; init; }

    // Vampir Köylü & Tabu İstatistikleri
    public int VampirePlayed { get; init; }
    public int VampireWins { get; init; }
    public int TabooPlayed { get; init; }
    public int TabooWins { get; init; }

    // Kule-i Mimar & Genel Toplam
    public int KuleMimarBestScore { get; init; }
    public int KuleMimarPlayed { get; init; }
    public int TotalGameScore { get; init; }

    // Başarımlar & Günlük Sudoku Aylık Takvim
    public List<UserAchievement> Achievements { get; init; } = new();
    public List<DailySudokuCalendarDayDto> MonthlyCalendar { get; init; } = new();
    public int CalendarYear { get; init; }
    public int CalendarMonth { get; init; }
}

public interface IProfileService
{
    IReadOnlyList<AvatarCatalogItemDto> GetAvatarCatalog();
    AvatarCatalogItemDto GetAvatarInfo(string? avatarKey);
    Task<string> GetUserAvatarKeyAsync(string userId, CancellationToken ct = default);
    Task<(bool Success, string Message)> UpdateProfileAsync(string userId, string avatarKey, string? bio, CancellationToken ct = default);
    Task<ProfileDashboardViewModel> GetDashboardAsync(string userId, string userName, string email, int? year = null, int? month = null, CancellationToken ct = default);
    Task RecordRoomStatAsync(string userId, string gameSlug, bool isWin, CancellationToken ct = default);
    Task EvaluateAndUnlockAchievementsAsync(string userId, CancellationToken ct = default);
}
