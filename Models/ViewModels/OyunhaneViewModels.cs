using Nights.Services.Games;

namespace Nights.Models.ViewModels;

public sealed class OyunhaneIndexViewModel
{
    public IReadOnlyList<IGameModule> Games { get; init; } = Array.Empty<IGameModule>();
    public IReadOnlyDictionary<string, EffectiveGameSettingDto> GameSettings { get; init; } =
        new Dictionary<string, EffectiveGameSettingDto>(StringComparer.OrdinalIgnoreCase);
    public IReadOnlyList<GlobalTierEntryDto> GlobalTopTier { get; init; } = Array.Empty<GlobalTierEntryDto>();
    public bool IsAuthenticated { get; init; }
}

public sealed class OyunhanePlayViewModel
{
    public IGameModule Game { get; init; } = null!;
    public EffectiveGameSettingDto? EffectiveSetting { get; init; }
    public IReadOnlyList<GameLeaderboardEntryDto> InitialLeaderboard { get; init; } = Array.Empty<GameLeaderboardEntryDto>();
    public bool IsAuthenticated { get; init; }
    public string SafeCurrentUserName { get; init; } = string.Empty;
    public string LocalizedStringsJson { get; init; } = "{}";
}
