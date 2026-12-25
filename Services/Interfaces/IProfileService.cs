using Nights.Models.Entities;
using Nights.Services.Games;

namespace Nights.Services.Interfaces;

public sealed class AvatarCatalogItemDto
{
    public string Key { get; init; } = string.Empty;
    public string Label { get; init; } = string.Empty;
    public string Icon { get; init; } = "🧭";
    public string BgGradient { get; init; } = "linear-gradient(135deg,#1e3a5f,#0f172a)";
    public string ImagePath => $"/images/avatars/{Key}.webp";
    /// <summary>240 piksellik kopya; tam boy resim tek başına 250 KB kadar.</summary>
    public string SmallImagePath => $"/images/avatars/sm/{Key}.webp";
}

/// <summary>Son etkinlikler listesindeki bir satır.</summary>
public sealed record ProfileActivityDto(DateTime AtUtc, string Icon, string Text, string Url);

/// <summary>Bir oyunun bir zorluk veya modundaki en iyi skor.</summary>
public sealed record ProfileRecordDto(string GameSlug, string GameTitle, string DifficultyLabel, int Score, int DurationSeconds, DateTime AchievedAtUtc);

public sealed record WinLossDto(int Wins, int Played);

/// <summary>Hesabım sayfasının verileri. Yalnızca sitenin gerçekten kaydettiği bilgileri içerir.</summary>
public sealed class ProfileDashboardViewModel
{
    public string UserId { get; init; } = string.Empty;
    public string UserName { get; init; } = string.Empty;
    public string Email { get; init; } = string.Empty;
    public string AvatarKey { get; init; } = "seyyah";
    public string? Bio { get; init; }
    public IReadOnlyList<AvatarCatalogItemDto> AvatarCatalog { get; init; } = Array.Empty<AvatarCatalogItemDto>();

    /// <summary>Oyunhane genel sıralamasındaki yeri; ilk 10 dışındaysa null.</summary>
    public GlobalTierEntryDto? Standing { get; set; }
    /// <summary>Hesaptaki en eski kayıt; hesabın açılış tarihi tutulmadığı için bu gösterilir.</summary>
    public DateTime? FirstSeenUtc { get; init; }
    public int MatchesPlayed { get; init; }
    public int MatchesWon { get; init; }

    // Oyunlar
    public IReadOnlyList<ProfileRecordDto> Records { get; init; } = [];
    public WinLossDto SudokuDuel { get; init; } = new(0, 0);
    public WinLossDto Taboo { get; init; } = new(0, 0);
    public WinLossDto Vampire { get; init; } = new(0, 0);
    public WinLossDto MubarezePvp { get; init; } = new(0, 0);
    public int? DailyPuzzleBestMs { get; init; }
    public MinareMysticaStats MinareMystica { get; init; } = MinareMysticaStats.Read(null);
    /// <summary>Minare-Mystica'da ya da yerini aldığı Kule-i Mimar'da skoru var mı?</summary>
    public bool HasTowerScore { get; init; }
    public bool HasFlawlessSudoku { get; init; }

    // Günlük Sudoku
    public int DailySolved { get; init; }
    public int? DailyBestSeconds { get; init; }
    public int DailyStreak { get; init; }
    public int DailyBestStreak { get; init; }
    public List<DailySudokuCalendarDayDto> MonthlyCalendar { get; init; } = new();
    public int CalendarYear { get; init; }
    public int CalendarMonth { get; init; }

    // Oyun dışı
    public int CardsStudied { get; init; }
    public int CardsMastered { get; init; }
    public int CardsDue { get; init; }
    public int TasksOpen { get; init; }
    public int TasksDone { get; init; }
    public int MemoriesShared { get; init; }
    public int CommentsWritten { get; init; }

    // Rozetler
    public IReadOnlyDictionary<string, DateTime> Badges { get; init; } = new Dictionary<string, DateTime>();
    public IReadOnlyList<SeasonBadge> SeasonBadges { get; init; } = [];

    // Etkinlik (Türkiye günü -> kayıt sayısı)
    public DateOnly TodayTr { get; init; }
    public IReadOnlyDictionary<DateOnly, int> ActivityByDay { get; init; } = new Dictionary<DateOnly, int>();
    public IReadOnlyList<ProfileActivityDto> RecentActivity { get; init; } = [];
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
