using System.ComponentModel.DataAnnotations;

namespace Nights.Services.Games;

public sealed class CreatePvpChallengeRequest
{
    [Required]
    [StringLength(64)]
    public string OpponentUsername { get; set; } = string.Empty;

    [StringLength(32)]
    public string GeographyMode { get; set; } = "FixedPerMatch";

    [StringLength(32)]
    public string? PreferredGeography { get; set; }
}

public sealed class JoinPvpByCodeRequest
{
    [Required]
    [StringLength(32)]
    public string MatchCode { get; set; } = string.Empty;
}

public sealed class SubmitPvpMoveRequest
{
    [Required]
    [StringLength(32)]
    public string MoveType { get; set; } = "PlayCard"; // PlayCard, ArtilleryFire, NizamFocus, Pass

    public int? CardUid { get; set; }
    public string? TargetRow { get; set; }
    public int? ReviveCardUid { get; set; }
    public int? ExpectedStateVersion { get; set; }
}

public sealed class PvpCardInstance
{
    public int Uid { get; set; }
    public string Id { get; set; } = string.Empty;
    public string Img { get; set; } = string.Empty;
    public string Row { get; set; } = "melee";
    public string Role { get; set; } = "infantry"; // infantry, cavalry, ranged, siege, support
    public int Power { get; set; }
    public int DamageTaken { get; set; }
    public int MoraleBonus { get; set; }
    public string Ability { get; set; } = "none";
    public bool IsHero { get; set; }
    public int CritChance { get; set; }
    public int CritDamage { get; set; }
    public int MaxCooldown { get; set; }
    public int CooldownLeft { get; set; }
}

public sealed class PvpSideState
{
    public List<PvpCardInstance> Deck { get; set; } = new();
    public List<PvpCardInstance> Hand { get; set; } = new();
    public List<PvpCardInstance> Graveyard { get; set; } = new();
    public Dictionary<string, List<PvpCardInstance>> Rows { get; set; } = new()
    {
        ["melee"] = new(),
        ["ranged"] = new(),
        ["siege"] = new()
    };
    public Dictionary<string, bool> Horns { get; set; } = new()
    {
        ["melee"] = false,
        ["ranged"] = false,
        ["siege"] = false
    };
    public int Gems { get; set; } = 2;
    public bool Passed { get; set; }
    public bool NizamUsedThisRound { get; set; }
    public bool NizamActive { get; set; }
    public int TotalMatchPower { get; set; }
    public int RoundsLost { get; set; }
}

public sealed class PvpMatchInternalState
{
    public PvpSideState Challenger { get; set; } = new();
    public PvpSideState Opponent { get; set; } = new();
    public Dictionary<string, bool> Weather { get; set; } = new()
    {
        ["melee"] = false,
        ["ranged"] = false,
        ["siege"] = false
    };
    public List<string> BattleLog { get; set; } = new();
    public int MoveCounter { get; set; }
}

public sealed class PvpLobbyMatchSummaryDto
{
    public int MatchId { get; set; }
    public string MatchCode { get; set; } = string.Empty;
    public string ChallengerUserName { get; set; } = string.Empty;
    public string OpponentUserName { get; set; } = string.Empty;
    public string GeographyMode { get; set; } = string.Empty;
    public string CurrentGeography { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public int CurrentRound { get; set; }
    public bool IsMyTurn { get; set; }
    public bool IsIncomingInvite { get; set; }
    public bool IsOutgoingInvite { get; set; }
    public string? WinnerUserName { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
}

public sealed class PvpClientStateDto
{
    public int MatchId { get; set; }
    public string MatchCode { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public string GeographyMode { get; set; } = string.Empty;
    public string CurrentGeography { get; set; } = string.Empty;
    public int CurrentRound { get; set; }
    public int StateVersion { get; set; }
    public bool IsMyTurn { get; set; }
    public int TurnRemainingSeconds { get; set; }
    public int TurnTimeoutSeconds { get; set; }
    public string MyUserName { get; set; } = string.Empty;
    public string? MyAvatarImagePath { get; set; }
    public string OpponentUserName { get; set; } = string.Empty;
    public string? OpponentAvatarImagePath { get; set; }
    public string? WinnerUserName { get; set; }
    public bool? DidIWin { get; set; }
    public bool IsDraw { get; set; }

    public Dictionary<string, bool> Weather { get; set; } = new();
    public List<string> BattleLog { get; set; } = new();

    // Kendi tam görünümüm
    public List<PvpCardInstance> MyHand { get; set; } = new();
    public List<PvpCardInstance> MyGraveyard { get; set; } = new();
    public int MyDeckCount { get; set; }
    public Dictionary<string, List<PvpCardInstance>> MyRows { get; set; } = new();
    public Dictionary<string, bool> MyHorns { get; set; } = new();
    public int MyGems { get; set; }
    public bool MyPassed { get; set; }
    public bool MyNizamUsedThisRound { get; set; }
    public bool MyNizamActive { get; set; }

    // Rakibin maskelenmiş görünümü (Rakip eli asla gönderilmez!)
    public int OpponentHandCount { get; set; }
    public int OpponentDeckCount { get; set; }
    public int OpponentGraveyardCount { get; set; }
    public Dictionary<string, List<PvpCardInstance>> OpponentRows { get; set; } = new();
    public Dictionary<string, bool> OpponentHorns { get; set; } = new();
    public int OpponentGems { get; set; }
    public bool OpponentPassed { get; set; }
    public bool OpponentNizamActive { get; set; }
}
