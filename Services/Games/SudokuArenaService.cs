using System.Collections.Concurrent;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Nights.Hubs;
using Nights.Services.Interfaces;
using static Nights.Infrastructure.Ui;

namespace Nights.Services.Games;

public interface ISudokuArenaService
{
    void RegisterOnlineUser(string displayName, string connectionId);
    void UnregisterOnlineUser(string displayName, string connectionId);
    IReadOnlyList<SudokuArenaPublicRoomDto> GetPublicLobbyRooms();
    Task CreateRoomAsync(
        string connectionId,
        string? userId,
        string displayName,
        string? modeRaw,
        string? difficultyRaw,
        int maxPlayers,
        bool isPublic,
        string? inviteUsername);
    Task RespondInviteAsync(string connectionId, string? userId, string displayName, string? roomCode, bool accept);
    Task JoinRoomAsync(string connectionId, string? userId, string displayName, string? roomCode);
    Task LeaveRoomAsync(string connectionId, string? roomCode);
    Task HandleDisconnectAsync(string connectionId, string displayName);
    Task StartMatchByHostAsync(string connectionId, string? roomCode);
    Task SubmitCellMoveAsync(string connectionId, string? roomCode, int cellIndex, int value);
    Task BroadcastCursorAsync(string connectionId, string? roomCode, int cellIndex);
    Task RequestRematchAsync(string connectionId, string? roomCode);
    bool TryConsumeGuestClaimToken(string? token, out SudokuArenaGuestClaimRecord record);

    /// <summary>Kopan veya sayfası yenilenen oyuncuyu kendi koltuğuna, kaldığı tahtayla geri oturtur.</summary>
    Task<bool> ResumeSeatAsync(string connectionId, string? roomCode, string? seatKey);
}

public sealed class SudokuArenaService : ISudokuArenaService
{
    public const string LobbyGroupName = "SudokuLobby";
    private const int MaxActiveRooms = 200;
    private const int MaxOnlineLobbyUsers = 2000;
    private const int MaxGuestClaimTokens = 1000;
    private const int BattleRoyaleCountdownSeconds = 45;
    /// <summary>Bağlantısı kopan oyuncunun koltuğu bu süre boyunca tutulur (telefon kilidi, sayfa yenileme, zayıf ağ).</summary>
    private static readonly TimeSpan MatchSeatGrace = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan LobbySeatGrace = TimeSpan.FromSeconds(150);
    private static readonly TimeSpan RoomIdleTimeout = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan GuestClaimTimeout = TimeSpan.FromMinutes(20);

    private static readonly string[] SlotPalette =
    [
        "#eab308", // 0: Divan Altını
        "#10b981", // 1: Zümrüt Yeşili
        "#38bdf8", // 2: Safir Mavisi
        "#c084fc"  // 3: Eflatun / Ametist
    ];

    private sealed record OnlineLobbyUser(string ConnectionId, DateTime LastActivityUtc);

    private readonly record struct RegionPassToken(string ConnectionId, DateTime TimestampUtc, int CellIndex);

    private sealed class ArenaPlayer
    {
        public string ConnectionId { get; set; } = string.Empty;
        public string SeatKey { get; } = Guid.NewGuid().ToString("N");
        public bool IsAway { get; set; }
        public string? UserId { get; set; }
        public int SlotIndex { get; set; }
        public string Name { get; set; } = "Oyuncu";
        public string? AvatarImagePath { get; set; }
        public string Color { get; set; } = SlotPalette[0];
        public bool IsHost { get; set; }
        public int Score { get; set; }
        public int ComboStreak { get; set; }
        public int MaxComboStreak { get; set; }
        public int CorrectMoves { get; set; }
        public int RegionsCompleted { get; set; }
        public int SynergyCount { get; set; }
        public int FinishBonus { get; set; }
        public int ProgressPercent { get; set; }
        public int Mistakes { get; set; }
        public DateTime? LockedUntilUtc { get; set; }
        public bool IsEliminated { get; set; }
        public DateTime? EliminatedAtUtc { get; set; }
        public bool IsCompleted { get; set; }
        public DateTime? CompletedAtUtc { get; set; }
        public bool IsDisconnected { get; set; }
        public int CursorCellIndex { get; set; } = -1;
        public DateTime LastCursorUtc { get; set; } = DateTime.MinValue;
        public HashSet<string> AwardedRegions { get; } = new(StringComparer.Ordinal);
        public bool IsMvp { get; set; }
        public int FinishRank { get; set; }
    }

    private sealed class ArenaRoom
    {
        public object SyncRoot { get; } = new();
        public string Code { get; init; } = string.Empty;
        public string MatchId { get; set; } = Guid.NewGuid().ToString("N");
        public SudokuArenaMode Mode { get; set; } = SudokuArenaMode.Duel;
        public string Difficulty { get; set; } = "medium";
        public int MaxPlayers { get; set; } = 2;
        public int MinPlayers { get; set; } = 2;
        public bool IsPublic { get; set; }
        public string ListId { get; } = Guid.NewGuid().ToString("N").ToUpperInvariant();
        public string HostConnectionId { get; set; } = string.Empty;
        public List<ArenaPlayer> Players { get; } = new();
        public int[] Puzzle { get; set; } = Array.Empty<int>();
        public int[] Solution { get; set; } = Array.Empty<int>();
        public int TotalEmptyCells { get; set; } = 1;
        public int[] SharedBoard { get; set; } = Array.Empty<int>();
        public Dictionary<int, int> CoopCellOwnerSlots { get; } = new();
        public HashSet<string> SharedAwardedRegions { get; } = new(StringComparer.Ordinal);
        public RegionPassToken?[] CoopRowPasses { get; } = new RegionPassToken?[9];
        public RegionPassToken?[] CoopColPasses { get; } = new RegionPassToken?[9];
        public RegionPassToken?[] CoopBoxPasses { get; } = new RegionPassToken?[9];
        public Dictionary<string, int[]> PlayerBoards { get; } = new(StringComparer.Ordinal);
        public int TeamScore { get; set; }
        public int TeamProgressPercent { get; set; }
        public bool IsStarted { get; set; }
        public bool IsFinished { get; set; }
        public bool ScoresPersisted { get; set; }
        public long Revision { get; set; }
        public SudokuArenaMatchEndedDto? LastResult { get; set; }
        public DateTime CreatedAtUtc { get; init; } = DateTime.UtcNow;
        public DateTime? StartedAtUtc { get; set; }
        public DateTime? CountdownEndsAtUtc { get; set; }
        public string? FirstFinisherConnectionId { get; set; }
        public CancellationTokenSource? CountdownCts { get; set; }
        public DateTime LastActivityUtc { get; set; } = DateTime.UtcNow;
    }

    private readonly ConcurrentDictionary<string, ArenaRoom> _rooms = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, OnlineLobbyUser> _onlineUsers = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, SudokuArenaGuestClaimRecord> _guestClaims = new(StringComparer.Ordinal);

    private readonly IHubContext<SudokuDuelHub> _hubContext;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<SudokuArenaService> _logger;

    public SudokuArenaService(
        IHubContext<SudokuDuelHub> hubContext,
        IServiceScopeFactory scopeFactory,
        ILogger<SudokuArenaService> logger)
    {
        _hubContext = hubContext;
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    public static double GetComboMultiplier(int streak) => streak switch
    {
        >= 10 => 2.0,
        >= 6 => 1.5,
        >= 3 => 1.2,
        _ => 1.0
    };

    private static SudokuArenaMode ParseMode(string? modeRaw)
    {
        var clean = (modeRaw ?? string.Empty).Trim();
        if (clean.Equals("BattleRoyale", StringComparison.OrdinalIgnoreCase) ||
            clean.Equals("FFA", StringComparison.OrdinalIgnoreCase) ||
            clean.Equals("br", StringComparison.OrdinalIgnoreCase))
        {
            return SudokuArenaMode.BattleRoyale;
        }

        if (clean.Equals("Coop", StringComparison.OrdinalIgnoreCase) ||
            clean.Equals("Co-op", StringComparison.OrdinalIgnoreCase))
        {
            return SudokuArenaMode.Coop;
        }

        return SudokuArenaMode.Duel;
    }

    private static string NormalizeDifficulty(string? difficultyRaw)
    {
        var clean = (difficultyRaw ?? string.Empty).Trim().ToLowerInvariant();
        return clean is "easy" or "hard" ? clean : "medium";
    }

    private static (int MinPlayers, int ClampedMaxPlayers) NormalizePlayerBounds(SudokuArenaMode mode, int requestedMax) => mode switch
    {
        SudokuArenaMode.Duel => (2, 2),
        SudokuArenaMode.BattleRoyale => (3, Math.Clamp(requestedMax, 3, 4)),
        SudokuArenaMode.Coop => (2, Math.Clamp(requestedMax, 2, 4)),
        _ => (2, 2)
    };

    private void PruneExpiredState()
    {
        var now = DateTime.UtcNow;

        foreach (var kv in _rooms)
        {
            if ((now - kv.Value.LastActivityUtc) > RoomIdleTimeout)
            {
                if (_rooms.TryRemove(kv.Key, out var removed))
                {
                    lock (removed.SyncRoot)
                    {
                        CancelCountdownUnsafe(removed);
                    }
                }
            }
        }

        foreach (var kv in _onlineUsers)
        {
            if ((now - kv.Value.LastActivityUtc) > RoomIdleTimeout)
            {
                _onlineUsers.TryRemove(kv.Key, out _);
            }
        }

        foreach (var kv in _guestClaims)
        {
            if (kv.Value.ExpiresAtUtc <= now)
            {
                _guestClaims.TryRemove(kv.Key, out _);
            }
        }
    }

    private bool TryGetActiveRoom(string? roomCode, out string normalizedCode, out ArenaRoom room)
    {
        PruneExpiredState();
        normalizedCode = (roomCode ?? string.Empty).Trim().ToUpperInvariant();
        if (string.IsNullOrEmpty(normalizedCode))
        {
            room = null!;
            return false;
        }

        if (!_rooms.TryGetValue(normalizedCode, out var found))
        {
            // Listeden katılan oyuncu kodu değil, açık odanın liste kimliğini gönderir
            var listId = normalizedCode;
            found = _rooms.Values.FirstOrDefault(r => r.IsPublic && r.ListId == listId);
            if (found != null) normalizedCode = found.Code;
        }

        if (found != null &&
            (DateTime.UtcNow - found.LastActivityUtc) <= RoomIdleTimeout)
        {
            found.LastActivityUtc = DateTime.UtcNow;
            room = found;
            return true;
        }

        if (_rooms.TryRemove(normalizedCode, out var expired))
        {
            lock (expired.SyncRoot)
            {
                CancelCountdownUnsafe(expired);
            }
        }

        room = null!;
        return false;
    }

    public void RegisterOnlineUser(string displayName, string connectionId)
    {
        PruneExpiredState();
        if (_onlineUsers.Count < MaxOnlineLobbyUsers && !string.IsNullOrWhiteSpace(displayName))
        {
            _onlineUsers[displayName] = new OnlineLobbyUser(connectionId, DateTime.UtcNow);
        }
    }

    public void UnregisterOnlineUser(string displayName, string connectionId)
    {
        if (!string.IsNullOrWhiteSpace(displayName) &&
            _onlineUsers.TryGetValue(displayName, out var entry) &&
            entry.ConnectionId == connectionId)
        {
            _onlineUsers.TryRemove(displayName, out _);
        }
    }

    public IReadOnlyList<SudokuArenaPublicRoomDto> GetPublicLobbyRooms()
    {
        PruneExpiredState();
        var list = new List<SudokuArenaPublicRoomDto>();

        foreach (var kv in _rooms)
        {
            var room = kv.Value;
            lock (room.SyncRoot)
            {
                if (!room.IsPublic || room.IsStarted || room.IsFinished)
                    continue;

                var activePlayers = room.Players.Where(p => !p.IsDisconnected).ToList();
                if (activePlayers.All(p => p.IsAway) || activePlayers.Count >= room.MaxPlayers)
                    continue;

                var host = activePlayers.FirstOrDefault(p => p.IsHost) ?? activePlayers[0];
                list.Add(new SudokuArenaPublicRoomDto
                {
                    Id = room.ListId,
                    Mode = room.Mode.ToString(),
                    Difficulty = room.Difficulty,
                    PlayerCount = activePlayers.Count,
                    MaxPlayers = room.MaxPlayers,
                    HostName = host.Name,
                    HostAvatarImagePath = host.AvatarImagePath,
                    CreatedAtUtc = room.CreatedAtUtc
                });
            }
        }

        return list
            .OrderByDescending(r => r.CreatedAtUtc)
            .Take(40)
            .ToList();
    }

    private Task BroadcastPublicRoomsAsync()
    {
        var rooms = GetPublicLobbyRooms();
        return _hubContext.Clients.Group(LobbyGroupName).SendAsync("PublicRoomsUpdated", rooms);
    }

    private async Task<string?> ResolveAvatarPathAsync(string? userId)
    {
        if (string.IsNullOrWhiteSpace(userId))
            return null;

        using var scope = _scopeFactory.CreateScope();
        var profileService = scope.ServiceProvider.GetRequiredService<IProfileService>();
        var avatarKey = await profileService.GetUserAvatarKeyAsync(userId);
        return profileService.GetAvatarInfo(avatarKey).ImagePath;
    }

    private (int[] Puzzle, int[] Solution) GenerateSudokuBoard(string difficulty)
    {
        using var scope = _scopeFactory.CreateScope();
        var sudokuService = scope.ServiceProvider.GetRequiredService<IDailySudokuService>();
        var seed = Random.Shared.Next(10_000, 9_999_999);
        return sudokuService.GenerateDeterministicSudoku(difficulty, seed);
    }

    public async Task CreateRoomAsync(
        string connectionId,
        string? userId,
        string displayName,
        string? modeRaw,
        string? difficultyRaw,
        int maxPlayers,
        bool isPublic,
        string? inviteUsername)
    {
        PruneExpiredState();

        // Kullanıcının daha önce açık bıraktığı lobi odası varsa temizle
        await LeaveAllRoomsForConnectionAsync(connectionId);

        if (_rooms.Count >= MaxActiveRooms)
        {
            await _hubContext.Clients.Client(connectionId).SendAsync(
                "DuelError",
                T("Sunucudaki maksimum aktif oda kapasitesine ulaşıldı. Lütfen kısa bir süre sonra tekrar deneyin.", "The server has no free rooms right now. Please try again shortly."));
            return;
        }

        var mode = ParseMode(modeRaw);
        var diff = NormalizeDifficulty(difficultyRaw);
        var (minPlayers, clampedMax) = NormalizePlayerBounds(mode, maxPlayers);
        var avatarPath = await ResolveAvatarPathAsync(userId);
        var (puzzle, solution) = GenerateSudokuBoard(diff);

        string code;
        do
        {
            code = $"SD-{Guid.NewGuid().ToString("N")[..5].ToUpperInvariant()}";
        } while (_rooms.ContainsKey(code));

        var hostPlayer = new ArenaPlayer
        {
            ConnectionId = connectionId,
            UserId = userId,
            SlotIndex = 0,
            Name = displayName,
            AvatarImagePath = avatarPath,
            Color = SlotPalette[0],
            IsHost = true
        };

        var room = new ArenaRoom
        {
            Code = code,
            Mode = mode,
            Difficulty = diff,
            MinPlayers = minPlayers,
            MaxPlayers = clampedMax,
            IsPublic = isPublic,
            HostConnectionId = connectionId,
            Puzzle = puzzle,
            Solution = solution,
            TotalEmptyCells = Math.Max(1, puzzle.Count(v => v == 0)),
            SharedBoard = (int[])puzzle.Clone(),
            LastActivityUtc = DateTime.UtcNow
        };
        room.Players.Add(hostPlayer);
        room.PlayerBoards[connectionId] = (int[])puzzle.Clone();

        _rooms[code] = room;
        await _hubContext.Groups.AddToGroupAsync(connectionId, code);

        SudokuArenaLobbyStateDto lobbySnapshot;
        lock (room.SyncRoot)
        {
            lobbySnapshot = BuildLobbyStateUnsafe(room);
        }

        await SendSeatAsync(connectionId, code, hostPlayer.SeatKey);
        await _hubContext.Clients.Client(connectionId).SendAsync("RoomCreated", new
        {
            code,
            mode = mode.ToString(),
            difficulty = diff,
            maxPlayers = clampedMax,
            minPlayers,
            isPublic,
            yourSlotIndex = 0,
            hostName = hostPlayer.Name,
            lobby = lobbySnapshot
        });

        await _hubContext.Clients.Group(code).SendAsync("RoomLobbyUpdated", lobbySnapshot);

        if (isPublic)
        {
            await BroadcastPublicRoomsAsync();
        }

        if (!string.IsNullOrWhiteSpace(inviteUsername))
        {
            var cleanTarget = inviteUsername.Trim();
            if (cleanTarget.Contains('@'))
                cleanTarget = cleanTarget.Split('@')[0];

            if (_onlineUsers.TryGetValue(cleanTarget, out var targetUser) &&
                targetUser.ConnectionId != connectionId &&
                (DateTime.UtcNow - targetUser.LastActivityUtc) <= RoomIdleTimeout)
            {
                await _hubContext.Clients.Client(targetUser.ConnectionId).SendAsync("InviteReceived", new
                {
                    code,
                    fromName = hostPlayer.Name,
                    mode = mode.ToString(),
                    difficulty = diff,
                    maxPlayers = clampedMax
                });
            }
            else
            {
                await _hubContext.Clients.Client(connectionId).SendAsync(
                    "DuelNotice",
                    new { tr = $"'{cleanTarget}' şu an lobide çevrimiçi değil; davet kodunu ({code}) paylaşabilirsiniz.", en = $"'{cleanTarget}' is not in the lobby right now; you can share the invite code ({code})." });
            }
        }
    }

    public async Task RespondInviteAsync(
        string connectionId,
        string? userId,
        string displayName,
        string? roomCode,
        bool accept)
    {
        if (!TryGetActiveRoom(roomCode, out var code, out var room))
        {
            await _hubContext.Clients.Client(connectionId).SendAsync("DuelError", T("Oda bulunamadı veya süresi doldu.", "Room not found or expired."));
            return;
        }

        if (!accept)
        {
            string hostConnId;
            lock (room.SyncRoot)
            {
                hostConnId = room.HostConnectionId;
            }

            if (!string.IsNullOrEmpty(hostConnId))
            {
                await _hubContext.Clients.Client(hostConnId).SendAsync("InviteDeclined", new
                {
                    code,
                    message = new { tr = $"{displayName} daveti reddetti.", en = $"{displayName} declined the invitation." }
                });
            }
            return;
        }

        await JoinRoomAsync(connectionId, userId, displayName, code);
    }

    public async Task JoinRoomAsync(
        string connectionId,
        string? userId,
        string displayName,
        string? roomCode)
    {
        if (!TryGetActiveRoom(roomCode, out var code, out var room))
        {
            await _hubContext.Clients.Client(connectionId).SendAsync(
                "DuelError",
                T("Bu davet koduna ait aktif bir oda bulunamadı veya süresi doldu.", "No active room matches this invite code, or it expired."));
            return;
        }

        var avatarPath = await ResolveAvatarPathAsync(userId);

        // Başka bir odadaysa önce oradan ayrıl
        await LeaveAllRoomsForConnectionAsync(connectionId, exceptRoomCode: code);

        // Aynı üye kopan koltuğuna oda koduyla geri dönüyorsa koltuğunu geri ver
        string? ownSeatKey = null;
        if (!string.IsNullOrEmpty(userId))
        {
            lock (room.SyncRoot)
            {
                ownSeatKey = room.Players
                    .FirstOrDefault(p => p.UserId == userId && p.IsAway && !p.IsDisconnected)?.SeatKey;
            }
        }
        if (ownSeatKey != null && await ResumeSeatAsync(connectionId, code, ownSeatKey))
            return;

        bool shouldAutoStart = false;
        string? seatKey = null;
        int assignedSlot;
        string? errorMsg = null;
        SudokuArenaLobbyStateDto? lobbySnapshot = null;

        lock (room.SyncRoot)
        {
            var existing = room.Players.FirstOrDefault(p => p.ConnectionId == connectionId);
            if (existing != null)
            {
                existing.IsDisconnected = false;
                assignedSlot = existing.SlotIndex;
                lobbySnapshot = BuildLobbyStateUnsafe(room);
            }
            else if (room.IsStarted || room.IsFinished)
            {
                errorMsg = T("Bu odada maç zaten başlamış veya tamamlanmış.", "The match in this room has already started or finished.");
                assignedSlot = -1;
            }
            else
            {
                room.Players.RemoveAll(p => p.IsDisconnected);
                if (room.Players.Count >= room.MaxPlayers)
                {
                    errorMsg = T("Bu oda maksimum oyuncu kapasitesine ulaştı.", "This room is full.");
                    assignedSlot = -1;
                }
                else
                {
                    var usedSlots = room.Players.Select(p => p.SlotIndex).ToHashSet();
                    assignedSlot = Enumerable.Range(0, 4).FirstOrDefault(s => !usedSlots.Contains(s));

                    var player = new ArenaPlayer
                    {
                        ConnectionId = connectionId,
                        UserId = userId,
                        SlotIndex = assignedSlot,
                        Name = displayName,
                        AvatarImagePath = avatarPath,
                        Color = SlotPalette[assignedSlot % SlotPalette.Length],
                        IsHost = false
                    };

                    room.Players.Add(player);
                    seatKey = player.SeatKey;
                    room.PlayerBoards[connectionId] = (int[])room.Puzzle.Clone();
                    room.LastActivityUtc = DateTime.UtcNow;

                    if (room.Players.Count >= room.MaxPlayers)
                    {
                        StartMatchUnsafe(room);
                        shouldAutoStart = true;
                    }
                    else
                    {
                        lobbySnapshot = BuildLobbyStateUnsafe(room);
                    }
                }
            }
        }

        if (errorMsg != null)
        {
            await _hubContext.Clients.Client(connectionId).SendAsync("DuelError", errorMsg);
            return;
        }

        // Önce koltuk: istemci hangi odada olduğunu bilmeden gelen oda paketlerini yok sayar
        if (seatKey != null)
            await SendSeatAsync(connectionId, code, seatKey);
        await _hubContext.Groups.AddToGroupAsync(connectionId, code);

        if (shouldAutoStart)
        {
            await BroadcastMatchStartToPlayersAsync(room);
            if (room.IsPublic)
            {
                await BroadcastPublicRoomsAsync();
            }
            return;
        }

        if (lobbySnapshot != null)
        {
            await _hubContext.Clients.Client(connectionId).SendAsync("RoomJoined", new
            {
                code,
                yourSlotIndex = assignedSlot,
                lobby = lobbySnapshot
            });
            await _hubContext.Clients.Group(code).SendAsync("RoomLobbyUpdated", lobbySnapshot);
        }

        if (room.IsPublic)
        {
            await BroadcastPublicRoomsAsync();
        }
    }

    public async Task StartMatchByHostAsync(string connectionId, string? roomCode)
    {
        if (!TryGetActiveRoom(roomCode, out _, out var room))
        {
            await _hubContext.Clients.Client(connectionId).SendAsync("DuelError", T("Oda bulunamadı veya süresi doldu.", "Room not found or expired."));
            return;
        }

        string? errorMsg = null;
        lock (room.SyncRoot)
        {
            if (room.HostConnectionId != connectionId)
            {
                errorMsg = T("Maçı yalnızca oda kurucusu başlatabilir.", "Only the host can start the match.");
            }
            else if (room.IsStarted)
            {
                errorMsg = T("Maç zaten başlamış durumda.", "The match has already started.");
            }
            else
            {
                room.Players.RemoveAll(p => p.IsDisconnected);
                if (room.Players.Count < room.MinPlayers)
                {
                    errorMsg = T($"Bu mod için en az {room.MinPlayers} oyuncu gereklidir.", $"This mode needs at least {room.MinPlayers} players.");
                }
                else
                {
                    StartMatchUnsafe(room);
                }
            }
        }

        if (errorMsg != null)
        {
            await _hubContext.Clients.Client(connectionId).SendAsync("DuelError", errorMsg);
            return;
        }

        await BroadcastMatchStartToPlayersAsync(room);
        if (room.IsPublic)
        {
            await BroadcastPublicRoomsAsync();
        }
    }

    private static void StartMatchUnsafe(ArenaRoom room)
    {
        var now = DateTime.UtcNow;
        CancelCountdownUnsafe(room);

        room.IsStarted = true;
        room.IsFinished = false;
        room.ScoresPersisted = false;
        room.LastResult = null;
        room.StartedAtUtc = now;
        room.LastActivityUtc = now;
        room.CountdownEndsAtUtc = null;
        room.FirstFinisherConnectionId = null;
        room.TeamScore = 0;
        room.TeamProgressPercent = 0;
        room.SharedBoard = (int[])room.Puzzle.Clone();
        room.CoopCellOwnerSlots.Clear();
        room.SharedAwardedRegions.Clear();
        Array.Clear(room.CoopRowPasses);
        Array.Clear(room.CoopColPasses);
        Array.Clear(room.CoopBoxPasses);
        room.PlayerBoards.Clear();

        foreach (var p in room.Players)
        {
            p.Score = 0;
            p.ComboStreak = 0;
            p.MaxComboStreak = 0;
            p.CorrectMoves = 0;
            p.RegionsCompleted = 0;
            p.SynergyCount = 0;
            p.FinishBonus = 0;
            p.ProgressPercent = 0;
            p.Mistakes = 0;
            p.LockedUntilUtc = null;
            p.IsEliminated = false;
            p.EliminatedAtUtc = null;
            p.IsCompleted = false;
            p.CompletedAtUtc = null;
            p.CursorCellIndex = -1;
            p.AwardedRegions.Clear();
            p.IsMvp = false;
            p.FinishRank = 0;
            room.PlayerBoards[p.ConnectionId] = (int[])room.Puzzle.Clone();
        }
    }

    public async Task SubmitCellMoveAsync(string connectionId, string? roomCode, int cellIndex, int value)
    {
        if (!TryGetActiveRoom(roomCode, out var code, out var room))
        {
            await _hubContext.Clients.Client(connectionId).SendAsync("DuelError", T("Oda bulunamadı veya süresi doldu.", "Room not found or expired."));
            return;
        }

        if (cellIndex is < 0 or >= 81 || value is < 1 or > 9)
        {
            return;
        }

        object? callerMoveResult = null;
        object? coopGroupBroadcast = null;
        object? coopSynergyTeammateNotice = null;
        string? synergyAssisterConnectionId = null;
        object? finalCountdownEvent = null;
        SudokuArenaScoreboardDto? scoreboardDto = null;
        string? finalizeReasonCode = null;
        bool startBrCountdown = false;
        string matchIdSnapshot = string.Empty;
        CancellationToken countdownToken = CancellationToken.None;

        var now = DateTime.UtcNow;

        lock (room.SyncRoot)
        {
            if (!room.IsStarted || room.IsFinished)
            {
                return;
            }

            var player = room.Players.FirstOrDefault(p => p.ConnectionId == connectionId && !p.IsDisconnected);
            if (player == null)
            {
                callerMoveResult = new { rejected = true, reason = "unauthorized" };
            }
            else if (player.IsEliminated)
            {
                callerMoveResult = new { rejected = true, reason = "eliminated" };
            }
            else if (player.IsCompleted)
            {
                callerMoveResult = new { rejected = true, reason = "completed" };
            }
            else if (player.LockedUntilUtc.HasValue && player.LockedUntilUtc.Value > now)
            {
                var remMs = (int)Math.Ceiling((player.LockedUntilUtc.Value - now).TotalMilliseconds);
                callerMoveResult = new { rejected = true, reason = "locked", lockRemainingMs = remMs };
            }
            else if (room.Puzzle[cellIndex] != 0)
            {
                callerMoveResult = new { rejected = true, reason = "given" };
            }
            else
            {
                int[] targetBoard;
                if (room.Mode == SudokuArenaMode.Coop)
                {
                    targetBoard = room.SharedBoard;
                }
                else
                {
                    if (!room.PlayerBoards.TryGetValue(connectionId, out var isolatedBoard))
                    {
                        isolatedBoard = (int[])room.Puzzle.Clone();
                        room.PlayerBoards[connectionId] = isolatedBoard;
                    }
                    targetBoard = isolatedBoard;
                }

                if (targetBoard[cellIndex] != 0)
                {
                    callerMoveResult = new { rejected = true, reason = "already_filled", cellIndex };
                }
                else
                {
                    room.LastActivityUtc = now;
                    var isCorrect = room.Solution[cellIndex] == value;

                    if (isCorrect)
                    {
                        targetBoard[cellIndex] = value;
                        player.CorrectMoves++;
                        player.ComboStreak++;
                        if (player.ComboStreak > player.MaxComboStreak)
                        {
                            player.MaxComboStreak = player.ComboStreak;
                        }

                        var comboMult = GetComboMultiplier(player.ComboStreak);
                        var teamMult = room.Mode == SudokuArenaMode.Coop ? 1.5 : 1.0;
                        var movePoints = (int)Math.Round(100 * comboMult * teamMult);

                        // Satır / Sütun / 3x3 Kutu tamamlama tespiti
                        var row = cellIndex / 9;
                        var col = cellIndex % 9;
                        var box = (row / 3) * 3 + (col / 3);
                        var awardedSet = room.Mode == SudokuArenaMode.Coop
                            ? room.SharedAwardedRegions
                            : player.AwardedRegions;

                        var completedRegions = DetectNewlyCompletedRegions(targetBoard, row, col, box, awardedSet);
                        var perRegionBonus = (int)Math.Round(250 * teamMult);
                        var regionBonusTotal = perRegionBonus * completedRegions.Count;
                        player.RegionsCompleted += completedRegions.Count;

                        // Co-op Paslaşma Sinerjisi (12 saniye içinde farklı takım arkadaşı aynı satır/sütun/kutuda tamamlarsa)
                        int synergyBonus = 0;
                        string? synergyPartnerName = null;
                        int? synergyPartnerSlot = null;

                        if (room.Mode == SudokuArenaMode.Coop)
                        {
                            room.CoopCellOwnerSlots[cellIndex] = player.SlotIndex;

                            var candidates = new[] { room.CoopRowPasses[row], room.CoopColPasses[col], room.CoopBoxPasses[box] }
                                .Where(t => t.HasValue &&
                                            t.Value.ConnectionId != player.ConnectionId &&
                                            (now - t.Value.TimestampUtc).TotalSeconds <= 12.0)
                                .Select(t => t!.Value)
                                .OrderByDescending(t => t.TimestampUtc)
                                .ToList();

                            foreach (var cand in candidates)
                            {
                                var assister = room.Players.FirstOrDefault(p => p.ConnectionId == cand.ConnectionId);
                                if (assister != null)
                                {
                                    synergyBonus = (int)Math.Round(150 * teamMult);
                                    player.SynergyCount++;
                                    assister.SynergyCount++;
                                    player.Score += synergyBonus;
                                    assister.Score += synergyBonus;
                                    room.TeamScore += synergyBonus * 2;
                                    synergyPartnerName = assister.Name;
                                    synergyPartnerSlot = assister.SlotIndex;
                                    synergyAssisterConnectionId = assister.ConnectionId;
                                    coopSynergyTeammateNotice = new
                                    {
                                        cellIndex,
                                        bonus = synergyBonus,
                                        scorerName = player.Name,
                                        scorerSlot = player.SlotIndex
                                    };
                                    break;
                                }
                            }

                            var nextToken = new RegionPassToken(player.ConnectionId, now, cellIndex);
                            room.CoopRowPasses[row] = nextToken;
                            room.CoopColPasses[col] = nextToken;
                            room.CoopBoxPasses[box] = nextToken;
                        }

                        var totalMoveGain = movePoints + regionBonusTotal;
                        player.Score += totalMoveGain;
                        if (room.Mode == SudokuArenaMode.Coop)
                        {
                            room.TeamScore += totalMoveGain;
                        }

                        // İlerleme yüzdesi hesaplama
                        var filledNonGiven = 0;
                        for (int i = 0; i < 81; i++)
                        {
                            if (room.Puzzle[i] == 0 && targetBoard[i] != 0)
                            {
                                filledNonGiven++;
                            }
                        }

                        var pct = Math.Min(100, (int)Math.Round(filledNonGiven * 100.0 / room.TotalEmptyCells));
                        if (room.Mode == SudokuArenaMode.Coop)
                        {
                            room.TeamProgressPercent = pct;
                            foreach (var tp in room.Players)
                            {
                                tp.ProgressPercent = pct;
                            }
                        }
                        else
                        {
                            player.ProgressPercent = pct;
                        }

                        var boardSolved = filledNonGiven >= room.TotalEmptyCells;
                        int finishBonusAwarded = 0;

                        if (boardSolved)
                        {
                            player.IsCompleted = true;
                            player.CompletedAtUtc = now;

                            if (room.Mode == SudokuArenaMode.Coop)
                            {
                                foreach (var tp in room.Players.Where(x => !x.IsDisconnected))
                                {
                                    tp.IsCompleted = true;
                                    tp.CompletedAtUtc = now;
                                }
                                finalizeReasonCode = "CoopVictory";
                            }
                            else if (room.Mode == SudokuArenaMode.Duel)
                            {
                                finishBonusAwarded = 500;
                                player.FinishBonus = 500;
                                player.Score += 500;
                                room.FirstFinisherConnectionId = player.ConnectionId;
                                finalizeReasonCode = "DuelSolved";
                            }
                            else if (room.Mode == SudokuArenaMode.BattleRoyale)
                            {
                                if (room.FirstFinisherConnectionId == null)
                                {
                                    room.FirstFinisherConnectionId = player.ConnectionId;
                                    finishBonusAwarded = 500;
                                    player.FinishBonus = 500;
                                    player.Score += 500;

                                    var othersStillPlaying = room.Players.Any(p =>
                                        !p.IsCompleted && !p.IsEliminated && !p.IsDisconnected);

                                    if (othersStillPlaying)
                                    {
                                        room.CountdownEndsAtUtc = now.AddSeconds(BattleRoyaleCountdownSeconds);
                                        CancelCountdownUnsafe(room);
                                        room.CountdownCts = new CancellationTokenSource();
                                        countdownToken = room.CountdownCts.Token;
                                        matchIdSnapshot = room.MatchId;
                                        startBrCountdown = true;

                                        finalCountdownEvent = new
                                        {
                                            firstFinisherName = player.Name,
                                            firstFinisherSlot = player.SlotIndex,
                                            finishBonus = 500,
                                            remainingSeconds = BattleRoyaleCountdownSeconds
                                        };
                                    }
                                    else
                                    {
                                        finalizeReasonCode = "BattleRoyaleCompleted";
                                    }
                                }
                                else
                                {
                                    var othersStillPlaying = room.Players.Any(p =>
                                        !p.IsCompleted && !p.IsEliminated && !p.IsDisconnected);
                                    if (!othersStillPlaying)
                                    {
                                        finalizeReasonCode = "BattleRoyaleCompleted";
                                    }
                                }
                            }
                        }

                        var totalDeltaForCaller = totalMoveGain + synergyBonus + finishBonusAwarded;

                        if (room.Mode == SudokuArenaMode.Coop)
                        {
                            coopGroupBroadcast = new
                            {
                                cellIndex,
                                value,
                                ownerSlot = player.SlotIndex,
                                ownerName = player.Name,
                                ownerColor = player.Color,
                                ownerAvatarImagePath = player.AvatarImagePath,
                                movePoints,
                                comboStreak = player.ComboStreak,
                                comboMultiplier = comboMult,
                                regionBonus = regionBonusTotal,
                                completedRegions,
                                synergyBonus,
                                synergyPartnerName,
                                synergyPartnerSlot,
                                teamScore = room.TeamScore,
                                progressPercent = pct
                            };
                        }

                        callerMoveResult = new
                        {
                            rejected = false,
                            isCorrect = true,
                            cellIndex,
                            value,
                            movePoints,
                            regionBonus = regionBonusTotal,
                            synergyBonus,
                            synergyPartnerName,
                            finishBonus = finishBonusAwarded,
                            totalDelta = totalDeltaForCaller,
                            newScore = player.Score,
                            teamScore = room.TeamScore,
                            comboStreak = player.ComboStreak,
                            comboMultiplier = comboMult,
                            completedRegions,
                            progressPercent = pct,
                            isCompleted = player.IsCompleted
                        };
                    }
                    else
                    {
                        // Hatalı Rakam: Tahtaya yazılmaz, kritik ceza ve kilit/elenme uygulanır
                        player.Mistakes++;
                        player.ComboStreak = 0;

                        int penalty;
                        int lockSeconds = 0;

                        if (player.Mistakes == 1)
                        {
                            penalty = -300;
                        }
                        else if (player.Mistakes == 2)
                        {
                            penalty = -600;
                            lockSeconds = 5;
                            player.LockedUntilUtc = now.AddSeconds(5);
                        }
                        else
                        {
                            if (room.Mode == SudokuArenaMode.Coop)
                            {
                                penalty = -1500;
                                lockSeconds = 10;
                                player.LockedUntilUtc = now.AddSeconds(10);
                                player.IsEliminated = false;
                            }
                            else
                            {
                                penalty = -1200;
                                player.IsEliminated = true;
                                player.EliminatedAtUtc = now;
                            }
                        }

                        player.Score += penalty;
                        if (room.Mode == SudokuArenaMode.Coop)
                        {
                            room.TeamScore += penalty;
                            coopGroupBroadcast = new
                            {
                                isPenalty = true,
                                cellIndex,
                                playerSlot = player.SlotIndex,
                                playerName = player.Name,
                                mistakeNumber = player.Mistakes,
                                penalty,
                                lockSeconds,
                                teamScore = room.TeamScore
                            };
                        }

                        callerMoveResult = new
                        {
                            rejected = false,
                            isCorrect = false,
                            cellIndex,
                            penalty,
                            totalDelta = penalty,
                            newScore = player.Score,
                            teamScore = room.TeamScore,
                            mistakes = player.Mistakes,
                            livesRemaining = room.Mode == SudokuArenaMode.Coop ? Math.Max(0, 3 - Math.Min(3, player.Mistakes)) : Math.Max(0, 3 - player.Mistakes),
                            comboStreak = 0,
                            comboMultiplier = 1.0,
                            lockSeconds,
                            lockRemainingMs = lockSeconds * 1000,
                            isEliminated = player.IsEliminated
                        };

                        if (room.Mode == SudokuArenaMode.Duel && player.IsEliminated)
                        {
                            finalizeReasonCode = "DuelOpponentEliminated";
                        }
                        else if (room.Mode == SudokuArenaMode.BattleRoyale && player.IsEliminated)
                        {
                            var anyRemaining = room.Players.Any(p =>
                                !p.IsCompleted && !p.IsEliminated && !p.IsDisconnected);
                            if (!anyRemaining)
                            {
                                finalizeReasonCode = "BattleRoyaleAllDone";
                            }
                        }
                    }

                    scoreboardDto = BuildScoreboardUnsafe(room, now);
                }
            }
        }

        if (callerMoveResult != null)
        {
            await _hubContext.Clients.Client(connectionId).SendAsync("MoveResult", callerMoveResult);
        }

        if (coopGroupBroadcast != null)
        {
            await _hubContext.Clients.Group(code).SendAsync("CoopBoardEvent", coopGroupBroadcast);
        }

        if (coopSynergyTeammateNotice != null && !string.IsNullOrEmpty(synergyAssisterConnectionId))
        {
            await _hubContext.Clients.Client(synergyAssisterConnectionId).SendAsync("SynergyAssistEarned", coopSynergyTeammateNotice);
        }

        if (scoreboardDto != null)
        {
            await _hubContext.Clients.Group(code).SendAsync("ScoreboardUpdated", scoreboardDto);
        }

        if (finalCountdownEvent != null)
        {
            await _hubContext.Clients.Group(code).SendAsync("FinalCountdownStarted", finalCountdownEvent);
        }

        if (startBrCountdown)
        {
            _ = RunBattleRoyaleFinalCountdownAsync(code, matchIdSnapshot, countdownToken);
        }

        if (finalizeReasonCode != null)
        {
            await FinalizeMatchIfActiveAsync(room, finalizeReasonCode);
        }
    }

    private static List<CompletedRegionDto> DetectNewlyCompletedRegions(
        int[] board,
        int row,
        int col,
        int box,
        HashSet<string> awardedRegions)
    {
        var completed = new List<CompletedRegionDto>(3);

        var rowDone = true;
        for (int c = 0; c < 9; c++)
        {
            if (board[row * 9 + c] == 0)
            {
                rowDone = false;
                break;
            }
        }
        if (rowDone && awardedRegions.Add($"row:{row}"))
        {
            completed.Add(new CompletedRegionDto("row", row));
        }

        var colDone = true;
        for (int r = 0; r < 9; r++)
        {
            if (board[r * 9 + col] == 0)
            {
                colDone = false;
                break;
            }
        }
        if (colDone && awardedRegions.Add($"col:{col}"))
        {
            completed.Add(new CompletedRegionDto("col", col));
        }

        var br = (row / 3) * 3;
        var bc = (col / 3) * 3;
        var boxDone = true;
        for (int r = 0; r < 3 && boxDone; r++)
        {
            for (int c = 0; c < 3; c++)
            {
                if (board[(br + r) * 9 + (bc + c)] == 0)
                {
                    boxDone = false;
                    break;
                }
            }
        }
        if (boxDone && awardedRegions.Add($"box:{box}"))
        {
            completed.Add(new CompletedRegionDto("box", box));
        }

        return completed;
    }

    private async Task RunBattleRoyaleFinalCountdownAsync(string roomCode, string matchId, CancellationToken ct)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(BattleRoyaleCountdownSeconds), ct);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (!_rooms.TryGetValue(roomCode, out var room))
            return;

        bool matchesRound;
        lock (room.SyncRoot)
        {
            matchesRound = room.IsStarted && !room.IsFinished && string.Equals(room.MatchId, matchId, StringComparison.Ordinal);
        }

        if (matchesRound)
        {
            await FinalizeMatchIfActiveAsync(room, "BattleRoyaleTimeout");
        }
    }

    public async Task BroadcastCursorAsync(string connectionId, string? roomCode, int cellIndex)
    {
        if (!TryGetActiveRoom(roomCode, out var code, out var room))
            return;

        if (cellIndex is < -1 or >= 81)
            return;

        object? cursorPayload = null;
        var now = DateTime.UtcNow;

        lock (room.SyncRoot)
        {
            if (!room.IsStarted || room.IsFinished || room.Mode != SudokuArenaMode.Coop)
                return;

            var player = room.Players.FirstOrDefault(p => p.ConnectionId == connectionId && !p.IsDisconnected);
            if (player == null)
                return;

            if ((now - player.LastCursorUtc).TotalMilliseconds < 40 && cellIndex != -1)
                return;

            player.LastCursorUtc = now;
            player.CursorCellIndex = cellIndex;

            cursorPayload = new
            {
                slotIndex = player.SlotIndex,
                name = player.Name,
                color = player.Color,
                avatarImagePath = player.AvatarImagePath,
                cellIndex
            };
        }

        if (cursorPayload != null)
        {
            await _hubContext.Clients.GroupExcept(code, connectionId).SendAsync("CursorUpdated", cursorPayload);
        }
    }

    public async Task RequestRematchAsync(string connectionId, string? roomCode)
    {
        if (!TryGetActiveRoom(roomCode, out var code, out var room))
        {
            await _hubContext.Clients.Client(connectionId).SendAsync("DuelError", T("Oda bulunamadı veya süresi doldu.", "Room not found or expired."));
            return;
        }

        string diff;
        lock (room.SyncRoot)
        {
            diff = room.Difficulty;
        }

        var (puzzle, solution) = GenerateSudokuBoard(diff);
        bool startedNewMatch = false;
        bool returnedToLobby = false;
        SudokuArenaLobbyStateDto? lobbySnapshot = null;
        string? errorMsg = null;

        lock (room.SyncRoot)
        {
            var caller = room.Players.FirstOrDefault(p => p.ConnectionId == connectionId && !p.IsDisconnected);
            if (caller == null)
            {
                errorMsg = T("Bu odada rövanş başlatma yetkiniz bulunmuyor.", "You cannot start a rematch in this room.");
            }
            else if (!room.IsFinished)
            {
                errorMsg = T("Aktif devam eden bir maçta rövanş başlatılamaz.", "A rematch cannot start while a match is running.");
            }
            else
            {
                room.Players.RemoveAll(p => p.IsDisconnected);
                if (!room.Players.Any(p => p.ConnectionId == room.HostConnectionId) && room.Players.Count > 0)
                {
                    room.HostConnectionId = room.Players[0].ConnectionId;
                    room.Players[0].IsHost = true;
                }

                room.MatchId = Guid.NewGuid().ToString("N");
                room.Puzzle = puzzle;
                room.Solution = solution;
                room.TotalEmptyCells = Math.Max(1, puzzle.Count(v => v == 0));

                if (room.Players.Count >= room.MinPlayers)
                {
                    StartMatchUnsafe(room);
                    startedNewMatch = true;
                }
                else
                {
                    CancelCountdownUnsafe(room);
                    room.IsStarted = false;
                    room.IsFinished = false;
                    room.ScoresPersisted = false;
                    lobbySnapshot = BuildLobbyStateUnsafe(room);
                    returnedToLobby = true;
                }
            }
        }

        if (errorMsg != null)
        {
            await _hubContext.Clients.Client(connectionId).SendAsync("DuelError", errorMsg);
            return;
        }

        if (startedNewMatch)
        {
            await BroadcastMatchStartToPlayersAsync(room);
        }
        else if (returnedToLobby && lobbySnapshot != null)
        {
            await _hubContext.Clients.Group(code).SendAsync("ReturnedToLobby", lobbySnapshot);
            if (room.IsPublic)
            {
                await BroadcastPublicRoomsAsync();
            }
        }
    }

    public async Task LeaveRoomAsync(string connectionId, string? roomCode)
    {
        if (!TryGetActiveRoom(roomCode, out _, out var room))
            return;

        await RemoveOrDisconnectPlayerFromRoomAsync(room, connectionId);
    }

    public async Task HandleDisconnectAsync(string connectionId, string displayName)
    {
        UnregisterOnlineUser(displayName, connectionId);

        foreach (var kv in _rooms)
        {
            var room = kv.Value;
            string? awayName = null;
            var inMatch = false;
            SudokuArenaLobbyStateDto? lobby = null;
            SudokuArenaScoreboardDto? scoreboard = null;

            lock (room.SyncRoot)
            {
                var player = room.Players.FirstOrDefault(p => p.ConnectionId == connectionId && !p.IsDisconnected);
                if (player == null)
                    continue;

                player.IsAway = true;
                player.CursorCellIndex = -1;
                awayName = player.Name;
                inMatch = room.IsStarted && !room.IsFinished;
                if (inMatch) scoreboard = BuildScoreboardUnsafe(room, DateTime.UtcNow);
                else if (!room.IsFinished) lobby = BuildLobbyStateUnsafe(room);
            }

            var grace = inMatch ? MatchSeatGrace : LobbySeatGrace;
            if (scoreboard != null)
            {
                await _hubContext.Clients.Group(room.Code).SendAsync("ScoreboardUpdated", scoreboard);
                await _hubContext.Clients.Group(room.Code).SendAsync(
                    "DuelNotice",
                    new { tr = $"{awayName} bağlantısını kaybetti; dönmesi için {(int)grace.TotalSeconds} saniye bekleniyor.", en = $"{awayName} lost the connection; waiting {(int)grace.TotalSeconds} seconds for them to return." });
            }
            else if (lobby != null)
            {
                await _hubContext.Clients.Group(room.Code).SendAsync("RoomLobbyUpdated", lobby);
            }

            _ = ReleaseSeatAfterGraceAsync(room, connectionId, grace);
        }

        PruneExpiredState();
    }

    private Task SendSeatAsync(string connectionId, string code, string seatKey) =>
        _hubContext.Clients.Client(connectionId).SendAsync("SeatAssigned", new { code, seatKey });

    private async Task ReleaseSeatAfterGraceAsync(ArenaRoom room, string connectionId, TimeSpan grace)
    {
        try
        {
            await Task.Delay(grace);

            lock (room.SyncRoot)
            {
                // Geri dönen oyuncunun bağlantı kimliği değişmiştir; eski kimlik artık koltukta değildir
                if (!room.Players.Any(p => p.ConnectionId == connectionId && p.IsAway && !p.IsDisconnected))
                    return;
            }

            await RemoveOrDisconnectPlayerFromRoomAsync(room, connectionId);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "[SudokuArena] Boş kalan koltuk bırakılamadı. Oda={Code}", room.Code);
        }
    }

    public async Task<bool> ResumeSeatAsync(string connectionId, string? roomCode, string? seatKey)
    {
        if (string.IsNullOrEmpty(seatKey) || !TryGetActiveRoom(roomCode, out var code, out var room))
            return false;

        string oldConnectionId;
        string name;
        int slot;
        bool started;
        bool wasAway;
        SudokuArenaLobbyStateDto lobby;
        SudokuArenaScoreboardDto scoreboard;
        SudokuArenaMatchEndedDto? result;

        lock (room.SyncRoot)
        {
            var player = room.Players.FirstOrDefault(p => p.SeatKey == seatKey && !p.IsDisconnected);
            if (player == null)
                return false;

            oldConnectionId = player.ConnectionId;
            wasAway = player.IsAway;
            player.ConnectionId = connectionId;
            player.IsAway = false;

            if (oldConnectionId != connectionId)
            {
                if (room.HostConnectionId == oldConnectionId) room.HostConnectionId = connectionId;
                if (room.FirstFinisherConnectionId == oldConnectionId) room.FirstFinisherConnectionId = connectionId;
                if (room.PlayerBoards.Remove(oldConnectionId, out var ownBoard)) room.PlayerBoards[connectionId] = ownBoard;
                foreach (var passes in new[] { room.CoopRowPasses, room.CoopColPasses, room.CoopBoxPasses })
                {
                    for (var i = 0; i < passes.Length; i++)
                    {
                        if (passes[i] is { } pass && pass.ConnectionId == oldConnectionId)
                            passes[i] = pass with { ConnectionId = connectionId };
                    }
                }
            }

            name = player.Name;
            slot = player.SlotIndex;
            started = room.IsStarted;
            result = room.IsFinished ? room.LastResult : null;
            lobby = BuildLobbyStateUnsafe(room);
            scoreboard = BuildScoreboardUnsafe(room, DateTime.UtcNow);
        }

        if (oldConnectionId != connectionId)
            await _hubContext.Groups.RemoveFromGroupAsync(oldConnectionId, code);
        await SendSeatAsync(connectionId, code, seatKey);
        await _hubContext.Groups.AddToGroupAsync(connectionId, code);

        if (!started)
        {
            await _hubContext.Clients.Client(connectionId).SendAsync("RoomJoined", new { code, yourSlotIndex = slot, lobby });
            await _hubContext.Clients.Group(code).SendAsync("RoomLobbyUpdated", lobby);
            if (room.IsPublic) await BroadcastPublicRoomsAsync();
            return true;
        }

        await BroadcastMatchStartToPlayersAsync(room, connectionId);
        if (result != null)
        {
            await _hubContext.Clients.Client(connectionId).SendAsync("MatchEnded", result);
            return true;
        }

        await _hubContext.Clients.Group(code).SendAsync("ScoreboardUpdated", scoreboard);
        if (wasAway)
            await _hubContext.Clients.GroupExcept(code, connectionId).SendAsync("DuelNotice", new { tr = $"{name} geri döndü.", en = $"{name} is back." });
        return true;
    }

    private async Task LeaveAllRoomsForConnectionAsync(string connectionId, string? exceptRoomCode = null)
    {
        foreach (var kv in _rooms)
        {
            if (!string.IsNullOrEmpty(exceptRoomCode) &&
                string.Equals(kv.Key, exceptRoomCode, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var room = kv.Value;
            bool inRoom;
            lock (room.SyncRoot)
            {
                inRoom = room.Players.Any(p => p.ConnectionId == connectionId && !p.IsDisconnected);
            }

            if (inRoom)
            {
                await RemoveOrDisconnectPlayerFromRoomAsync(room, connectionId);
            }
        }
    }

    private async Task RemoveOrDisconnectPlayerFromRoomAsync(ArenaRoom room, string connectionId)
    {
        bool roomRemoved = false;
        bool wasPublic = false;
        bool clearCursor = false;
        int clearedSlot = -1;
        string? leftPlayerName = null;
        string? finalizeReason = null;
        SudokuArenaLobbyStateDto? lobbySnapshot = null;
        SudokuArenaScoreboardDto? scoreboardDto = null;
        var now = DateTime.UtcNow;

        lock (room.SyncRoot)
        {
            wasPublic = room.IsPublic;
            var player = room.Players.FirstOrDefault(p => p.ConnectionId == connectionId);
            if (player == null)
                return;

            leftPlayerName = player.Name;

            if (!room.IsStarted || room.IsFinished)
            {
                room.Players.Remove(player);
                room.PlayerBoards.Remove(connectionId);

                var remaining = room.Players.Where(p => !p.IsDisconnected).ToList();
                if (remaining.Count == 0)
                {
                    CancelCountdownUnsafe(room);
                    _rooms.TryRemove(room.Code, out _);
                    roomRemoved = true;
                }
                else
                {
                    if (room.HostConnectionId == connectionId)
                    {
                        foreach (var p in room.Players) p.IsHost = false;
                        remaining[0].IsHost = true;
                        room.HostConnectionId = remaining[0].ConnectionId;
                    }
                    lobbySnapshot = BuildLobbyStateUnsafe(room);
                }
            }
            else
            {
                player.IsDisconnected = true;
                if (player.CursorCellIndex != -1)
                {
                    player.CursorCellIndex = -1;
                    clearedSlot = player.SlotIndex;
                    clearCursor = true;
                }

                var connectedRemaining = room.Players.Where(p => !p.IsDisconnected).ToList();
                if (connectedRemaining.Count == 0)
                {
                    CancelCountdownUnsafe(room);
                    _rooms.TryRemove(room.Code, out _);
                    roomRemoved = true;
                }
                else
                {
                    if (room.HostConnectionId == connectionId)
                    {
                        foreach (var p in room.Players) p.IsHost = false;
                        connectedRemaining[0].IsHost = true;
                        room.HostConnectionId = connectedRemaining[0].ConnectionId;
                    }

                    if (room.Mode == SudokuArenaMode.Duel && connectedRemaining.Count < 2)
                    {
                        finalizeReason = "OpponentDisconnected";
                    }
                    else if (room.Mode == SudokuArenaMode.BattleRoyale)
                    {
                        var anyStillActive = room.Players.Any(p => !p.IsCompleted && !p.IsEliminated && !p.IsDisconnected);
                        if (!anyStillActive)
                        {
                            finalizeReason = "BattleRoyaleAllDone";
                        }
                    }

                    scoreboardDto = BuildScoreboardUnsafe(room, now);
                }
            }
        }

        try
        {
            await _hubContext.Groups.RemoveFromGroupAsync(connectionId, room.Code);
        }
        catch
        {
            // Kopmuş bağlantı için grup silme hatası yoksayılır
        }

        if (!roomRemoved)
        {
            if (clearCursor)
            {
                await _hubContext.Clients.Group(room.Code).SendAsync("CursorUpdated", new
                {
                    slotIndex = clearedSlot,
                    name = leftPlayerName ?? string.Empty,
                    color = SlotPalette[Math.Max(0, clearedSlot) % SlotPalette.Length],
                    avatarImagePath = (string?)null,
                    cellIndex = -1
                });
            }

            if (lobbySnapshot != null)
            {
                await _hubContext.Clients.Group(room.Code).SendAsync("RoomLobbyUpdated", lobbySnapshot);
            }

            if (scoreboardDto != null)
            {
                await _hubContext.Clients.Group(room.Code).SendAsync("ScoreboardUpdated", scoreboardDto);
                if (!string.IsNullOrEmpty(leftPlayerName))
                {
                    await _hubContext.Clients.Group(room.Code).SendAsync("DuelNotice", new { tr = $"{leftPlayerName} odadan ayrıldı.", en = $"{leftPlayerName} left the room." });
                }
            }

            if (finalizeReason != null)
            {
                await FinalizeMatchIfActiveAsync(room, finalizeReason);
            }
        }

        if (wasPublic)
        {
            await BroadcastPublicRoomsAsync();
        }
    }

    private sealed record PlayerPersistWorkItem(
        string ConnectionId,
        string? UserId,
        string Name,
        int SlotIndex,
        int Score,
        int CorrectMoves,
        int Mistakes,
        bool IsEliminated,
        bool IsDisconnected,
        int FinishRank);

    private async Task FinalizeMatchIfActiveAsync(ArenaRoom room, string reasonCode)
    {
        SudokuArenaMatchEndedDto? endedDto = null;
        List<PlayerPersistWorkItem>? persistItems = null;
        SudokuArenaMode mode;
        string difficulty;
        string matchId;
        int elapsedSeconds;
        bool isCoopVictory = false;
        var now = DateTime.UtcNow;

        lock (room.SyncRoot)
        {
            if (!room.IsStarted || room.IsFinished || room.ScoresPersisted)
            {
                return;
            }

            room.IsFinished = true;
            room.ScoresPersisted = true;
            room.LastActivityUtc = now;
            CancelCountdownUnsafe(room);

            mode = room.Mode;
            difficulty = room.Difficulty;
            matchId = room.MatchId;
            elapsedSeconds = room.StartedAtUtc.HasValue
                ? Math.Max(1, (int)Math.Round((now - room.StartedAtUtc.Value).TotalSeconds))
                : 1;

            List<ArenaPlayer> ordered;
            if (mode == SudokuArenaMode.Coop)
            {
                isCoopVictory = string.Equals(reasonCode, "CoopVictory", StringComparison.Ordinal);
                ordered = room.Players
                    .OrderByDescending(p => p.Score)
                    .ThenByDescending(p => p.CorrectMoves)
                    .ThenByDescending(p => p.SynergyCount)
                    .ThenBy(p => p.Mistakes)
                    .ThenBy(p => p.SlotIndex)
                    .ToList();
            }
            else if (mode == SudokuArenaMode.Duel)
            {
                ordered = room.Players
                    .OrderByDescending(p => p.IsCompleted)
                    .ThenBy(p => p.IsEliminated || p.IsDisconnected)
                    .ThenByDescending(p => p.Score)
                    .ThenByDescending(p => p.CorrectMoves)
                    .ThenBy(p => p.Mistakes)
                    .ToList();
            }
            else
            {
                // BattleRoyale: Nihai sıralama toplam puana göre belirlenir
                ordered = room.Players
                    .OrderByDescending(p => p.Score)
                    .ThenBy(p => p.IsEliminated)
                    .ThenByDescending(p => p.IsCompleted)
                    .ThenBy(p => p.CompletedAtUtc ?? DateTime.MaxValue)
                    .ThenByDescending(p => p.CorrectMoves)
                    .ThenBy(p => p.Mistakes)
                    .ToList();
            }

            for (int i = 0; i < ordered.Count; i++)
            {
                ordered[i].FinishRank = i + 1;
                ordered[i].IsMvp = i == 0 && (mode != SudokuArenaMode.Coop || ordered[i].CorrectMoves > 0);
            }

            var topPlayer = ordered.FirstOrDefault();
            var mvpPlayer = ordered.FirstOrDefault(p => p.IsMvp) ?? topPlayer;
            var standingsDtos = ordered.Select(p => MapPlayerUnsafe(p, now)).ToList();

            var reasonText = BuildFinishReasonText(mode, reasonCode, topPlayer?.Name);
            var winnerDisplay = mode == SudokuArenaMode.Coop
                ? (isCoopVictory ? "Ortak Takım Zaferi" : "Takım Mücadelesi Sona Erdi")
                : (topPlayer?.Name ?? "Oyuncu");
            var winnerDisplayEn = mode == SudokuArenaMode.Coop
                ? (isCoopVictory ? "Team Victory" : "The Team Challenge Is Over")
                : (topPlayer?.Name ?? "Player");

            endedDto = new SudokuArenaMatchEndedDto
            {
                Code = room.Code,
                MatchId = matchId,
                Mode = mode.ToString(),
                Difficulty = difficulty,
                ReasonCode = reasonCode,
                ReasonText = reasonText,
                ReasonTextEn = BuildFinishReasonTextEn(mode, reasonCode, topPlayer?.Name),
                WinnerName = winnerDisplay,
                WinnerNameEn = winnerDisplayEn,
                WinnerSlotIndex = topPlayer?.SlotIndex,
                MvpSlotIndex = mvpPlayer?.SlotIndex,
                MvpName = mvpPlayer?.Name,
                TeamScore = room.TeamScore,
                IsCoopVictory = isCoopVictory,
                ElapsedSeconds = elapsedSeconds,
                Standings = standingsDtos
            };
            room.LastResult = endedDto;

            persistItems = ordered
                .Select(p => new PlayerPersistWorkItem(
                    p.ConnectionId,
                    p.UserId,
                    p.Name,
                    p.SlotIndex,
                    p.Score,
                    p.CorrectMoves,
                    p.Mistakes,
                    p.IsEliminated,
                    p.IsDisconnected,
                    p.FinishRank))
                .ToList();
        }

        if (endedDto == null || persistItems == null)
            return;

        await _hubContext.Clients.Group(room.Code).SendAsync("MatchEnded", endedDto);

        await PersistMatchResultsAsync(mode, difficulty, matchId, elapsedSeconds, isCoopVictory, persistItems);
    }

    private async Task PersistMatchResultsAsync(
        SudokuArenaMode mode,
        string difficulty,
        string matchId,
        int elapsedSeconds,
        bool isCoopVictory,
        List<PlayerPersistWorkItem> players)
    {
        try
        {
            var distinctParticipants = players
                .Select(p => !string.IsNullOrWhiteSpace(p.UserId) ? $"u:{p.UserId}" : $"c:{p.ConnectionId}")
                .Distinct(StringComparer.Ordinal)
                .Count();

            var processedUserIds = new HashSet<string>(StringComparer.Ordinal);

            using var scope = _scopeFactory.CreateScope();
            var profileService = scope.ServiceProvider.GetRequiredService<IProfileService>();
            var scoreService = scope.ServiceProvider.GetRequiredService<IGameScoreService>();

            foreach (var p in players)
            {
                var isWin = mode == SudokuArenaMode.Coop
                    ? (isCoopVictory && p.CorrectMoves >= 1)
                    : (p.FinishRank == 1 && !p.IsEliminated && !p.IsDisconnected && distinctParticipants >= 2);

                if (!string.IsNullOrWhiteSpace(p.UserId) && processedUserIds.Add(p.UserId) && distinctParticipants >= 2)
                {
                    await profileService.RecordRoomStatAsync(p.UserId, "sudoku-duel", isWin);
                }

                var minMovesRequired = mode == SudokuArenaMode.Coop ? 2 : 3;
                var scoreEligible = elapsedSeconds >= 5 &&
                                    distinctParticipants >= 2 &&
                                    p.Score > 0 &&
                                    p.CorrectMoves >= minMovesRequired &&
                                    (mode == SudokuArenaMode.Coop ? isCoopVictory : !p.IsEliminated);

                if (!scoreEligible || p.IsDisconnected)
                    continue;

                if (!string.IsNullOrWhiteSpace(p.UserId))
                {
                    var saveResult = await scoreService.RecordServerVerifiedScoreAsync(
                        "sudoku",
                        difficulty,
                        p.Score,
                        elapsedSeconds,
                        p.Mistakes,
                        p.UserId,
                        p.Name,
                        session: null);

                    if (saveResult.Success)
                    {
                        await profileService.EvaluateAndUnlockAchievementsAsync(p.UserId);
                    }

                    await _hubContext.Clients.Client(p.ConnectionId).SendAsync("ArenaScoreSaved", new SudokuArenaScoreClaimInfoDto
                    {
                        MatchId = matchId,
                        Eligible = saveResult.Success,
                        IsSavedPermanently = saveResult.IsSavedPermanently,
                        IsGuestSession = false,
                        IsPersonalBest = saveResult.IsPersonalBest,
                        FinalScore = p.Score,
                        CurrentRank = saveResult.CurrentRank,
                        EarnedTierPoints = saveResult.EarnedTierPoints,
                        Message = saveResult.Message
                    });
                }
                else
                {
                    PruneExpiredState();
                    if (_guestClaims.Count < MaxGuestClaimTokens)
                    {
                        var token = Guid.NewGuid().ToString("N");
                        _guestClaims[token] = new SudokuArenaGuestClaimRecord
                        {
                            Token = token,
                            MatchId = matchId,
                            Difficulty = difficulty,
                            VerifiedScore = p.Score,
                            DurationSeconds = elapsedSeconds,
                            Mistakes = p.Mistakes,
                            DefaultDisplayName = p.Name,
                            ExpiresAtUtc = DateTime.UtcNow.Add(GuestClaimTimeout)
                        };

                        await _hubContext.Clients.Client(p.ConnectionId).SendAsync("ArenaScoreSaved", new SudokuArenaScoreClaimInfoDto
                        {
                            MatchId = matchId,
                            Eligible = true,
                            IsSavedPermanently = false,
                            IsGuestSession = true,
                            FinalScore = p.Score,
                            ClaimToken = token,
                            Message = string.Empty
                        });
                    }
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[SudokuArenaService] Maç sonu skor ve istatistik kaydı sırasında hata oluştu. MatchId={MatchId}", matchId);
        }
    }

    public bool TryConsumeGuestClaimToken(string? token, out SudokuArenaGuestClaimRecord record)
    {
        PruneExpiredState();
        var clean = (token ?? string.Empty).Trim();
        if (!string.IsNullOrEmpty(clean) &&
            _guestClaims.TryRemove(clean, out var found) &&
            found.ExpiresAtUtc > DateTime.UtcNow)
        {
            record = found;
            return true;
        }

        record = null!;
        return false;
    }

    private static string BuildFinishReasonTextEn(SudokuArenaMode mode, string reasonCode, string? topPlayerName) => reasonCode switch
    {
        "CoopVictory" => "The shared Sudoku board was completed by teamwork!",
        "DuelSolved" => $"{topPlayerName ?? "The winner"} finished the board first and won with the +500 bonus!",
        "DuelOpponentEliminated" => "The opponent was eliminated after 3 critical mistakes!",
        "OpponentDisconnected" => "The match was decided because the opponent left.",
        "BattleRoyaleTimeout" => "The 45-second countdown is over! The final ranking is by total score.",
        "BattleRoyaleCompleted" => "All active players finished the board! The final ranking is by total score.",
        "BattleRoyaleAllDone" => "No active players are left. The final ranking is by total score.",
        _ => mode == SudokuArenaMode.Coop ? "The shared board session is over." : "The Arena match is over."
    };

    private static string BuildFinishReasonText(SudokuArenaMode mode, string reasonCode, string? topPlayerName) => reasonCode switch
    {
        "CoopVictory" => "Ortak Sudoku tahtası takım işbirliğiyle eksiksiz tamamlandı!",
        "DuelSolved" => $"{topPlayerName ?? "Kazanan"} tahtayı ilk tamamlayarak +500 bitiriş bonusuyla zafere ulaştı!",
        "DuelOpponentEliminated" => "Rakip 3 kritik hata limitine ulaşarak elendi!",
        "OpponentDisconnected" => "Rakip oyundan ayrıldığı için maç hükmen sonuçlandı.",
        "BattleRoyaleTimeout" => "45 saniyelik son geri sayım tamamlandı! Nihai sıralama toplam puana göre belirlendi.",
        "BattleRoyaleCompleted" => "Tüm aktif yarışmacılar tahtayı tamamladı! Nihai sıralama toplam puana göre belirlendi.",
        "BattleRoyaleAllDone" => "Aktif yarışmacı kalmadı. Nihai sıralama toplam puana göre belirlendi.",
        _ => mode == SudokuArenaMode.Coop ? "Ortak tahta oturumu sona erdi." : "Arena mücadelesi sona erdi."
    };

    private async Task BroadcastMatchStartToPlayersAsync(ArenaRoom room, string? onlyConnectionId = null)
    {
        List<(string ConnectionId, SudokuArenaMatchStartDto Payload)> deliveries;
        var now = DateTime.UtcNow;

        lock (room.SyncRoot)
        {
            var playersDto = room.Players
                .Where(p => !p.IsDisconnected)
                .OrderBy(p => p.SlotIndex)
                .Select(p => MapPlayerUnsafe(p, now))
                .ToList();

            var coopOwners = BuildCoopCellOwnersUnsafe(room);
            var elapsed = room.StartedAtUtc.HasValue
                ? Math.Max(0, (int)Math.Round((now - room.StartedAtUtc.Value).TotalSeconds))
                : 0;
            int? countdownSec = room.CountdownEndsAtUtc.HasValue && room.CountdownEndsAtUtc.Value > now
                ? (int)Math.Ceiling((room.CountdownEndsAtUtc.Value - now).TotalSeconds)
                : null;

            deliveries = new List<(string, SudokuArenaMatchStartDto)>();
            foreach (var p in room.Players.Where(x => !x.IsDisconnected && (onlyConnectionId == null || x.ConnectionId == onlyConnectionId)))
            {
                var boardCopy = room.Mode == SudokuArenaMode.Coop
                    ? (int[])room.SharedBoard.Clone()
                    : (room.PlayerBoards.TryGetValue(p.ConnectionId, out var pb) ? (int[])pb.Clone() : (int[])room.Puzzle.Clone());

                deliveries.Add((p.ConnectionId, new SudokuArenaMatchStartDto
                {
                    Code = room.Code,
                    MatchId = room.MatchId,
                    Mode = room.Mode.ToString(),
                    Difficulty = room.Difficulty,
                    MaxPlayers = room.MaxPlayers,
                    IsPublic = room.IsPublic,
                    YourSlotIndex = p.SlotIndex,
                    Puzzle = (int[])room.Puzzle.Clone(),
                    CurrentBoard = boardCopy,
                    CoopCellOwners = coopOwners,
                    TeamScore = room.TeamScore,
                    ElapsedSeconds = elapsed,
                    CountdownRemainingSeconds = countdownSec,
                    Players = playersDto
                }));
            }
        }

        foreach (var (connId, payload) in deliveries)
        {
            await _hubContext.Clients.Client(connId).SendAsync("MatchStarted", payload);
        }
    }

    private static List<CoopCellOwnerDto> BuildCoopCellOwnersUnsafe(ArenaRoom room)
    {
        if (room.Mode != SudokuArenaMode.Coop || room.CoopCellOwnerSlots.Count == 0)
            return new List<CoopCellOwnerDto>();

        var bySlot = room.Players.ToDictionary(p => p.SlotIndex, p => p);
        var list = new List<CoopCellOwnerDto>(room.CoopCellOwnerSlots.Count);
        foreach (var kv in room.CoopCellOwnerSlots)
        {
            if (bySlot.TryGetValue(kv.Value, out var owner))
            {
                list.Add(new CoopCellOwnerDto
                {
                    CellIndex = kv.Key,
                    SlotIndex = owner.SlotIndex,
                    Name = owner.Name,
                    Color = owner.Color,
                    AvatarImagePath = owner.AvatarImagePath
                });
            }
        }
        return list;
    }

    private static SudokuArenaLobbyStateDto BuildLobbyStateUnsafe(ArenaRoom room)
    {
        var now = DateTime.UtcNow;
        var active = room.Players
            .Where(p => !p.IsDisconnected)
            .OrderBy(p => p.SlotIndex)
            .Select(p => MapPlayerUnsafe(p, now))
            .ToList();

        return new SudokuArenaLobbyStateDto
        {
            Revision = ++room.Revision,
            Code = room.Code,
            ListId = room.ListId,
            Mode = room.Mode.ToString(),
            Difficulty = room.Difficulty,
            IsPublic = room.IsPublic,
            MaxPlayers = room.MaxPlayers,
            MinPlayers = room.MinPlayers,
            CanStart = active.Count >= room.MinPlayers,
            Players = active
        };
    }

    private static SudokuArenaScoreboardDto BuildScoreboardUnsafe(ArenaRoom room, DateTime now)
    {
        int? countdownRem = room.CountdownEndsAtUtc.HasValue && room.CountdownEndsAtUtc.Value > now
            ? (int)Math.Ceiling((room.CountdownEndsAtUtc.Value - now).TotalSeconds)
            : null;

        var list = room.Players
            .OrderBy(p => p.SlotIndex)
            .Select(p => MapPlayerUnsafe(p, now))
            .ToList();

        return new SudokuArenaScoreboardDto
        {
            Revision = ++room.Revision,
            Code = room.Code,
            Mode = room.Mode.ToString(),
            TeamScore = room.TeamScore,
            TeamProgressPercent = room.TeamProgressPercent,
            CountdownRemainingSeconds = countdownRem,
            Players = list
        };
    }

    private static SudokuArenaPlayerDto MapPlayerUnsafe(ArenaPlayer p, DateTime now)
    {
        var lockMs = p.LockedUntilUtc.HasValue && p.LockedUntilUtc.Value > now
            ? (int)Math.Ceiling((p.LockedUntilUtc.Value - now).TotalMilliseconds)
            : 0;

        var lives = p.IsEliminated ? 0 : Math.Max(0, 3 - Math.Min(3, p.Mistakes));

        return new SudokuArenaPlayerDto
        {
            SlotIndex = p.SlotIndex,
            Name = p.Name,
            AvatarImagePath = p.AvatarImagePath,
            Color = p.Color,
            IsHost = p.IsHost,
            Score = p.Score,
            ComboStreak = p.ComboStreak,
            ComboMultiplier = GetComboMultiplier(p.ComboStreak),
            MaxComboStreak = p.MaxComboStreak,
            MaxComboMultiplier = GetComboMultiplier(p.MaxComboStreak),
            CorrectMoves = p.CorrectMoves,
            RegionsCompleted = p.RegionsCompleted,
            SynergyCount = p.SynergyCount,
            FinishBonus = p.FinishBonus,
            ProgressPercent = p.ProgressPercent,
            Mistakes = p.Mistakes,
            LivesRemaining = lives,
            IsEliminated = p.IsEliminated,
            IsCompleted = p.IsCompleted,
            IsDisconnected = p.IsDisconnected || p.IsAway,
            LockRemainingMs = lockMs,
            IsMvp = p.IsMvp,
            FinishRank = p.FinishRank
        };
    }

    private static void CancelCountdownUnsafe(ArenaRoom room)
    {
        if (room.CountdownCts != null)
        {
            try
            {
                room.CountdownCts.Cancel();
                room.CountdownCts.Dispose();
            }
            catch
            {
                // Dispose yarış koşulu güvenle yoksayılır
            }
            room.CountdownCts = null;
        }
    }
}
