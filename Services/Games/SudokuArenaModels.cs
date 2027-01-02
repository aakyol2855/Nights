namespace Nights.Services.Games;

public enum SudokuArenaMode
{
    Duel = 0,
    BattleRoyale = 1,
    Coop = 2
}

public sealed record CompletedRegionDto(string Type, int Index);

public sealed class CoopCellOwnerDto
{
    public int CellIndex { get; init; }
    public int SlotIndex { get; init; }
    public string Name { get; init; } = string.Empty;
    public string Color { get; init; } = "#eab308";
    public string? AvatarImagePath { get; init; }
}

public sealed class SudokuArenaPublicRoomDto
{
    /// <summary>Listeden katılmak için kimlik. Davet kodu listede yer almaz.</summary>
    public string Id { get; init; } = string.Empty;
    public string Mode { get; init; } = "Duel";
    public string Difficulty { get; init; } = "medium";
    public int PlayerCount { get; init; }
    public int MaxPlayers { get; init; }
    public string HostName { get; init; } = string.Empty;
    public string? HostAvatarImagePath { get; init; }
    public DateTime CreatedAtUtc { get; init; }
}

/// <summary>
/// İstemciye gönderilen güvenli oyuncu özeti (SEC-12: UserId, PlayerKey veya diğer oyuncuların ConnectionId verisi içermez).
/// </summary>
public sealed class SudokuArenaPlayerDto
{
    public int SlotIndex { get; init; }
    public string Name { get; init; } = string.Empty;
    public string? AvatarImagePath { get; init; }
    public string Color { get; init; } = "#eab308";
    public bool IsHost { get; init; }
    public int Score { get; init; }
    public int ComboStreak { get; init; }
    public double ComboMultiplier { get; init; } = 1.0;
    public int MaxComboStreak { get; init; }
    public double MaxComboMultiplier { get; init; } = 1.0;
    public int CorrectMoves { get; init; }
    public int RegionsCompleted { get; init; }
    public int SynergyCount { get; init; }
    public int FinishBonus { get; init; }
    public int ProgressPercent { get; init; }
    public int Mistakes { get; init; }
    public int LivesRemaining { get; init; } = 3;
    public bool IsEliminated { get; init; }
    public bool IsCompleted { get; init; }
    public bool IsDisconnected { get; init; }
    public int LockRemainingMs { get; init; }
    public bool IsMvp { get; init; }
    public int FinishRank { get; init; }
}

public sealed class SudokuArenaLobbyStateDto
{
    /// <summary>Artan sıra numarası: paketler ters sırayla ulaşırsa istemci eskisini yok sayar.</summary>
    public long Revision { get; init; }
    public string Code { get; init; } = string.Empty;
    public string ListId { get; init; } = string.Empty;
    public string Mode { get; init; } = "Duel";
    public string Difficulty { get; init; } = "medium";
    public bool IsPublic { get; init; }
    public int MaxPlayers { get; init; }
    public int MinPlayers { get; init; }
    public bool CanStart { get; init; }
    public IReadOnlyList<SudokuArenaPlayerDto> Players { get; init; } = Array.Empty<SudokuArenaPlayerDto>();
}

/// <summary>
/// Oyuncuya özel başlangıç tahtası paketi (SEC-12: Solution dizisi kesinlikle dahil edilmez).
/// </summary>
public sealed class SudokuArenaMatchStartDto
{
    public string Code { get; init; } = string.Empty;
    public string MatchId { get; init; } = string.Empty;
    public string Mode { get; init; } = "Duel";
    public string Difficulty { get; init; } = "medium";
    public int MaxPlayers { get; init; }
    public bool IsPublic { get; init; }
    public int YourSlotIndex { get; init; }
    public int[] Puzzle { get; init; } = Array.Empty<int>();
    public int[] CurrentBoard { get; init; } = Array.Empty<int>();
    public IReadOnlyList<CoopCellOwnerDto> CoopCellOwners { get; init; } = Array.Empty<CoopCellOwnerDto>();
    public int TeamScore { get; init; }
    public int ElapsedSeconds { get; init; }
    public int? CountdownRemainingSeconds { get; init; }
    public IReadOnlyList<SudokuArenaPlayerDto> Players { get; init; } = Array.Empty<SudokuArenaPlayerDto>();
}

public sealed class SudokuArenaScoreboardDto
{
    /// <summary>Artan sıra numarası: paketler ters sırayla ulaşırsa istemci eskisini yok sayar.</summary>
    public long Revision { get; init; }
    public string Code { get; init; } = string.Empty;
    public string Mode { get; init; } = "Duel";
    public int TeamScore { get; init; }
    public int TeamProgressPercent { get; init; }
    public int? CountdownRemainingSeconds { get; init; }
    public IReadOnlyList<SudokuArenaPlayerDto> Players { get; init; } = Array.Empty<SudokuArenaPlayerDto>();
}

public sealed class SudokuArenaMatchEndedDto
{
    public string Code { get; init; } = string.Empty;
    public string MatchId { get; init; } = string.Empty;
    public string Mode { get; init; } = "Duel";
    public string Difficulty { get; init; } = "medium";
    public string ReasonCode { get; init; } = string.Empty;
    public string ReasonText { get; init; } = string.Empty;
    public string ReasonTextEn { get; init; } = string.Empty;
    public string WinnerName { get; init; } = string.Empty;
    public string WinnerNameEn { get; init; } = string.Empty;
    public int? WinnerSlotIndex { get; init; }
    public int? MvpSlotIndex { get; init; }
    public string? MvpName { get; init; }
    public int TeamScore { get; init; }
    public bool IsCoopVictory { get; init; }
    public int ElapsedSeconds { get; init; }
    public IReadOnlyList<SudokuArenaPlayerDto> Standings { get; init; } = Array.Empty<SudokuArenaPlayerDto>();
}

public sealed class SudokuArenaScoreClaimInfoDto
{
    public string MatchId { get; init; } = string.Empty;
    public bool Eligible { get; init; }
    public bool IsSavedPermanently { get; init; }
    public bool IsGuestSession { get; init; }
    public bool IsPersonalBest { get; init; }
    public int FinalScore { get; init; }
    public int? CurrentRank { get; init; }
    public int EarnedTierPoints { get; init; }
    public string? ClaimToken { get; init; }
    public string Message { get; init; } = string.Empty;
}

public sealed class SudokuArenaGuestClaimRecord
{
    public string Token { get; init; } = string.Empty;
    public string MatchId { get; init; } = string.Empty;
    public string Difficulty { get; init; } = "medium";
    public int VerifiedScore { get; init; }
    public int DurationSeconds { get; init; }
    public int Mistakes { get; init; }
    public string DefaultDisplayName { get; init; } = "Misafir Oyuncu";
    public DateTime ExpiresAtUtc { get; init; }
}
