namespace Nights.Models.Entities;

/// <summary>
/// Giriş yapmış kullanıcılar arasında kullanıcı adıyla oynanan 30 saniye hamle süreli
/// sıra tabanlı MÜBAREZE PvP maç oturumu.
/// </summary>
public class MubarezeMatch : ISoftDeletable
{
    public int Id { get; set; }

    public string MatchCode { get; set; } = string.Empty;

    public string ChallengerUserId { get; set; } = string.Empty;
    public string ChallengerUserName { get; set; } = string.Empty;

    public string OpponentUserId { get; set; } = string.Empty;
    public string OpponentUserName { get; set; } = string.Empty;

    /// <summary>
    /// "FixedPerMatch" (Maç Boyu Sabit) veya "DynamicPerRound" (Her Raunt Değişen).
    /// </summary>
    public string GeographyMode { get; set; } = "FixedPerMatch";

    /// <summary>
    /// "MountainPass", "SwampMarsh", "MistyValley" veya "OpenSteppe".
    /// </summary>
    public string CurrentGeography { get; set; } = "OpenSteppe";

    /// <summary>
    /// "Pending", "Active", "Completed", "Declined", "Cancelled".
    /// </summary>
    public string Status { get; set; } = "Pending";

    public int CurrentRound { get; set; } = 1;
    public string CurrentTurnUserId { get; set; } = string.Empty;
    public DateTime TurnStartedAtUtc { get; set; } = DateTime.UtcNow;
    public int TurnTimeoutSeconds { get; set; } = 30;

    /// <summary>
    /// Sunucu otoriteli maç durumu (desteler, eller, şeritler, cooldown'lar, hava durumu, can kristalleri).
    /// İstemciye asla ham olarak dönülmez; rakibin eli maskelenerek DTO projeksiyonu yapılır.
    /// </summary>
    public string StateJson { get; set; } = "{}";

    public int StateVersion { get; set; } = 1;

    public string? WinnerUserId { get; set; }
    public string? WinnerUserName { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? CompletedAtUtc { get; set; }

    public ICollection<MubarezeMatchMove> Moves { get; set; } = new List<MubarezeMatchMove>();

    // ISoftDeletable
    public bool IsDeleted { get; set; }
    public DateTime? DeletedAtUtc { get; set; }
    public string? DeletedBy { get; set; }
}

/// <summary>
/// Sıra tabanlı PvP maçındaki her hamlenin ve 30 sn zaman aşımının denetim kaydı.
/// </summary>
public class MubarezeMatchMove
{
    public int Id { get; set; }

    public int MatchId { get; set; }
    public MubarezeMatch Match { get; set; } = null!;

    public int MoveNumber { get; set; }
    public int RoundNumber { get; set; }

    public string ActorUserId { get; set; } = string.Empty;
    public string ActorUserName { get; set; } = string.Empty;

    /// <summary>
    /// "PlayCard", "ArtilleryFire", "NizamFocus", "Pass", "TurnTimeout".
    /// </summary>
    public string MoveType { get; set; } = string.Empty;

    public string? CardId { get; set; }
    public string? TargetRow { get; set; }
    public string? Summary { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}
