using Nights.Models.Entities;
using Nights.Services.Games;

namespace Nights.Models.ViewModels;

public sealed class OyunhaneIndexViewModel
{
    public IReadOnlyList<IGameModule> Games { get; init; } = Array.Empty<IGameModule>();
    public IReadOnlyDictionary<string, EffectiveGameSettingDto> GameSettings { get; init; } =
        new Dictionary<string, EffectiveGameSettingDto>(StringComparer.OrdinalIgnoreCase);
    public IReadOnlyList<GlobalTierEntryDto> GlobalTopTier { get; init; } = Array.Empty<GlobalTierEntryDto>();
    public IReadOnlyList<SeasonBadge> RecentSeasonBadges { get; init; } = Array.Empty<SeasonBadge>();
    public IReadOnlyDictionary<string, List<SeasonBadge>> PlayerBadges { get; init; } =
        new Dictionary<string, List<SeasonBadge>>(StringComparer.OrdinalIgnoreCase);
    public bool IsAuthenticated { get; init; }
}

public sealed class OyunhanePlayViewModel
{
    public IGameModule Game { get; init; } = null!;
    public EffectiveGameSettingDto? EffectiveSetting { get; init; }
    public IReadOnlyList<GameLeaderboardEntryDto> InitialLeaderboard { get; init; } = Array.Empty<GameLeaderboardEntryDto>();
    public bool IsAuthenticated { get; init; }
    public string SafeCurrentUserName { get; init; } = string.Empty;
    /// <summary>Oyunun, aynı tarayıcıyı kullanan hesapların verisini ayırması için; kullanıcı kimliğini açık etmez.</summary>
    public string PlayerKey { get; init; } = string.Empty;
    public string? CurrentUserAvatarPath { get; init; }
    public string LocalizedStringsJson { get; init; } = "{}";
}
