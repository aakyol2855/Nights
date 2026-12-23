using System.Collections.Concurrent;
using System.Security.Claims;
using Microsoft.AspNetCore.SignalR;
using Nights.Services.Interfaces;

namespace Nights.Hubs;

public sealed class SudokuDuelHub : Hub
{
    private const int MaxActiveRooms = 200;
    private const int MaxOnlineLobbyUsers = 2000;
    private static readonly TimeSpan RoomIdleTimeout = TimeSpan.FromMinutes(30);

    private sealed record OnlineLobbyUser(string ConnectionId, DateTime LastActivityUtc);

    private sealed class DuelPlayer
    {
        // Yalnızca oyuncunun kendisine gönderilir; yeniden bağlanınca koltuğunu geri almasını sağlar
        public string SeatKey { get; } = Guid.NewGuid().ToString("N");
        public string ConnectionId { get; set; } = string.Empty;
        public string? UserId { get; set; }
        public string Name { get; set; } = "Oyuncu";
        public string? AvatarImagePath { get; set; }
        public int ProgressPercent { get; set; }
        public int Mistakes { get; set; }
    }

    private sealed class DuelRoom
    {
        public string Code { get; init; } = string.Empty;
        public string Difficulty { get; set; } = "medium";
        public DuelPlayer Host { get; set; } = new();
        public DuelPlayer? Guest { get; set; }
        public int[] Puzzle { get; set; } = Array.Empty<int>();
        public int[] Solution { get; set; } = Array.Empty<int>();
        public bool IsStarted { get; set; }
        public bool IsFinished { get; set; }
        public object? LastResult { get; set; }
        public DateTime LastActivityUtc { get; set; } = DateTime.UtcNow;
    }

    private static readonly ConcurrentDictionary<string, DuelRoom> Rooms = new(StringComparer.OrdinalIgnoreCase);
    private static readonly ConcurrentDictionary<string, OnlineLobbyUser> OnlineUsers = new(StringComparer.OrdinalIgnoreCase);

    private readonly IDailySudokuService _sudokuService;
    private readonly IServiceScopeFactory _scopeFactory;

    public SudokuDuelHub(IDailySudokuService sudokuService, IServiceScopeFactory scopeFactory)
    {
        _sudokuService = sudokuService;
        _scopeFactory = scopeFactory;
    }

    private static void PruneExpiredState()
    {
        var now = DateTime.UtcNow;
        foreach (var kv in Rooms)
        {
            if ((now - kv.Value.LastActivityUtc) > RoomIdleTimeout)
            {
                Rooms.TryRemove(kv.Key, out _);
            }
        }

        foreach (var kv in OnlineUsers)
        {
            if ((now - kv.Value.LastActivityUtc) > RoomIdleTimeout)
            {
                OnlineUsers.TryRemove(kv.Key, out _);
            }
        }
    }

    private static bool TryGetActiveRoom(string? roomCode, out string normalizedCode, out DuelRoom room)
    {
        PruneExpiredState();
        normalizedCode = (roomCode ?? string.Empty).Trim().ToUpperInvariant();
        if (Rooms.TryGetValue(normalizedCode, out var found) &&
            (DateTime.UtcNow - found.LastActivityUtc) <= RoomIdleTimeout)
        {
            found.LastActivityUtc = DateTime.UtcNow;
            room = found;
            return true;
        }

        if (!string.IsNullOrEmpty(normalizedCode))
        {
            Rooms.TryRemove(normalizedCode, out _);
        }
        room = null!;
        return false;
    }

    private string CurrentDisplayName()
    {
        var raw = Context.User?.Identity?.Name;
        if (string.IsNullOrWhiteSpace(raw)) return $"Misafir-{Context.ConnectionId[..4]}";
        return raw.Contains('@') ? raw.Split('@')[0] : raw;
    }

    public override Task OnConnectedAsync()
    {
        PruneExpiredState();
        if (OnlineUsers.Count < MaxOnlineLobbyUsers)
        {
            var name = CurrentDisplayName();
            OnlineUsers[name] = new OnlineLobbyUser(Context.ConnectionId, DateTime.UtcNow);
        }
        return base.OnConnectedAsync();
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        var name = CurrentDisplayName();
        if (OnlineUsers.TryGetValue(name, out var entry) && entry.ConnectionId == Context.ConnectionId)
        {
            OnlineUsers.TryRemove(name, out _);
        }
        PruneExpiredState();

        foreach (var room in Rooms.Values)
        {
            if (!room.IsStarted || room.IsFinished) continue;
            if (room.Host.ConnectionId == Context.ConnectionId || room.Guest?.ConnectionId == Context.ConnectionId)
            {
                await Clients.OthersInGroup(room.Code).SendAsync("DuelNotice", "Rakibinin bağlantısı koptu. Oynamaya devam edebilirsin; tahtayı bitirirsen düelloyu kazanırsın.");
            }
        }

        await base.OnDisconnectedAsync(exception);
    }

    public async Task ResumeSeat(string roomCode, string seatKey)
    {
        if (!TryGetActiveRoom(roomCode, out var code, out var room)) return;

        var me = room.Host.SeatKey == seatKey ? room.Host : room.Guest?.SeatKey == seatKey ? room.Guest : null;
        if (me == null) return;

        me.ConnectionId = Context.ConnectionId;
        await Groups.AddToGroupAsync(Context.ConnectionId, code);
        if (!room.IsStarted) return;

        var opponent = me == room.Host ? room.Guest : room.Host;
        if (opponent != null)
        {
            await Clients.Caller.SendAsync("OpponentProgress", new { percent = opponent.ProgressPercent, mistakes = opponent.Mistakes });
        }
        if (room.IsFinished && room.LastResult != null)
        {
            await Clients.Caller.SendAsync("MatchEnded", room.LastResult);
        }
        else
        {
            await Clients.OthersInGroup(code).SendAsync("DuelNotice", "Rakibin yeniden bağlandı.");
        }
    }

    private async Task<string?> ResolveCallerAvatarPathAsync(string? userId)
    {
        if (string.IsNullOrWhiteSpace(userId))
            return null;

        using var scope = _scopeFactory.CreateScope();
        var profileService = scope.ServiceProvider.GetRequiredService<IProfileService>();
        var avatarKey = await profileService.GetUserAvatarKeyAsync(userId);
        return profileService.GetAvatarInfo(avatarKey).ImagePath;
    }

    public async Task CreateRoom(string difficulty, string? inviteUsername = null)
    {
        PruneExpiredState();
        if (Rooms.Count >= MaxActiveRooms)
        {
            await Clients.Caller.SendAsync("DuelError", "Sunucudaki maksimum aktif oda kapasitesine ulaşıldı. Lütfen kısa bir süre sonra tekrar deneyin.");
            return;
        }

        var diff = difficulty is "easy" or "hard" ? difficulty : "medium";
        var code = $"SD-{Guid.NewGuid().ToString("N")[..5].ToUpperInvariant()}";
        var seed = Random.Shared.Next(10_000, 999_999);
        var (puzzle, solution) = _sudokuService.GenerateDeterministicSudoku(diff, seed);
        var hostUserId = Context.User?.FindFirstValue(ClaimTypes.NameIdentifier);
        var hostAvatarPath = await ResolveCallerAvatarPathAsync(hostUserId);

        var room = new DuelRoom
        {
            Code = code,
            Difficulty = diff,
            Puzzle = puzzle,
            Solution = solution,
            LastActivityUtc = DateTime.UtcNow,
            Host = new DuelPlayer
            {
                ConnectionId = Context.ConnectionId,
                UserId = hostUserId,
                Name = CurrentDisplayName(),
                AvatarImagePath = hostAvatarPath
            }
        };

        Rooms[code] = room;
        await Groups.AddToGroupAsync(Context.ConnectionId, code);
        await Clients.Caller.SendAsync("SeatAssigned", new { code, key = room.Host.SeatKey });
        await Clients.Caller.SendAsync("RoomCreated", new { code, difficulty = diff, hostName = room.Host.Name });

        if (!string.IsNullOrWhiteSpace(inviteUsername))
        {
            var cleanTarget = inviteUsername.Trim();
            if (cleanTarget.Contains('@')) cleanTarget = cleanTarget.Split('@')[0];

            if (OnlineUsers.TryGetValue(cleanTarget, out var targetUser) &&
                (DateTime.UtcNow - targetUser.LastActivityUtc) <= RoomIdleTimeout)
            {
                await Clients.Client(targetUser.ConnectionId).SendAsync("InviteReceived", new
                {
                    code,
                    fromName = room.Host.Name,
                    difficulty = diff
                });
            }
            else
            {
                await Clients.Caller.SendAsync("DuelNotice", $"'{cleanTarget}' şu an lobide çevrimiçi değil; davet kodunu ({code}) paylaşabilirsiniz.");
            }
        }
    }

    public async Task RespondInvite(string roomCode, bool accept)
    {
        if (!TryGetActiveRoom(roomCode, out var code, out var room))
        {
            await Clients.Caller.SendAsync("DuelError", "Oda bulunamadı veya süresi doldu.");
            return;
        }

        if (!accept)
        {
            await Clients.Client(room.Host.ConnectionId).SendAsync("InviteDeclined", new
            {
                code,
                message = "Rakip daveti reddetti."
            });
            return;
        }

        await JoinRoom(code);
    }

    public async Task JoinRoom(string roomCode)
    {
        if (!TryGetActiveRoom(roomCode, out var code, out var room))
        {
            await Clients.Caller.SendAsync("DuelError", "Bu davet koduna ait bir oda bulunamadı veya süresi doldu.");
            return;
        }

        if (room.Host.ConnectionId == Context.ConnectionId)
        {
            await Clients.Caller.SendAsync("DuelError", "Kendi odana rakip olarak katılamazsın. Kodu rakibinle paylaş.");
            return;
        }

        if (room.IsStarted && room.Guest != null && room.Guest.ConnectionId != Context.ConnectionId)
        {
            await Clients.Caller.SendAsync("DuelError", "Bu oda zaten dolu.");
            return;
        }

        var guestUserId = Context.User?.FindFirstValue(ClaimTypes.NameIdentifier);
        var guestAvatarPath = await ResolveCallerAvatarPathAsync(guestUserId);

        room.Guest = new DuelPlayer
        {
            ConnectionId = Context.ConnectionId,
            UserId = guestUserId,
            Name = CurrentDisplayName(),
            AvatarImagePath = guestAvatarPath
        };
        room.IsStarted = true;
        room.IsFinished = false;
        room.LastActivityUtc = DateTime.UtcNow;

        await Groups.AddToGroupAsync(Context.ConnectionId, code);
        await Clients.Caller.SendAsync("SeatAssigned", new { code, key = room.Guest.SeatKey });
        await BroadcastMatchStartAsync(room);
    }

    public async Task UpdateProgress(string roomCode, int percent, int mistakes)
    {
        if (!TryGetActiveRoom(roomCode, out var code, out var room) || !room.IsStarted || room.IsFinished) return;

        var isHostCaller = room.Host.ConnectionId == Context.ConnectionId;
        var isGuestCaller = room.Guest != null && room.Guest.ConnectionId == Context.ConnectionId;
        if (!isHostCaller && !isGuestCaller) return;

        var safePercent = Math.Clamp(percent, 0, 100);
        var safeMistakes = Math.Clamp(mistakes, 0, 3);

        if (isHostCaller)
        {
            room.Host.ProgressPercent = safePercent;
            room.Host.Mistakes = safeMistakes;
        }
        else if (room.Guest != null)
        {
            room.Guest.ProgressPercent = safePercent;
            room.Guest.Mistakes = safeMistakes;
        }

        await Clients.OthersInGroup(code).SendAsync("OpponentProgress", new
        {
            percent = safePercent,
            mistakes = safeMistakes
        });
    }

    public async Task ReportFinish(string roomCode, bool wonBySolve, int elapsedSeconds, int mistakes)
    {
        if (!TryGetActiveRoom(roomCode, out var code, out var room)) return;

        // SEC-12: Context.ConnectionId sahiplik kontrolü (yalnızca odadaki Host veya Guest maçı sonlandırabilir)
        var isHostCaller = room.Host.ConnectionId == Context.ConnectionId;
        var isGuestCaller = room.Guest != null && room.Guest.ConnectionId == Context.ConnectionId;
        if (!isHostCaller && !isGuestCaller)
        {
            await Clients.Caller.SendAsync("DuelError", "Bu odada maç sonlandırma yetkiniz bulunmuyor.");
            return;
        }

        lock (room)
        {
            if (!room.IsStarted || room.IsFinished)
            {
                return;
            }

            room.IsFinished = true;
            room.LastActivityUtc = DateTime.UtcNow;
        }

        var winner = wonBySolve ? (isHostCaller ? room.Host : room.Guest) : (isHostCaller ? room.Guest : room.Host);
        var loser = winner == room.Host ? room.Guest : room.Host;

        if (winner != null && !string.IsNullOrWhiteSpace(winner.UserId))
        {
            using var scope = _scopeFactory.CreateScope();
            var prof = scope.ServiceProvider.GetRequiredService<IProfileService>();
            await prof.RecordRoomStatAsync(winner.UserId, "sudoku-duel", isWin: true);
        }
        if (loser != null && !string.IsNullOrWhiteSpace(loser.UserId))
        {
            using var scope = _scopeFactory.CreateScope();
            var prof = scope.ServiceProvider.GetRequiredService<IProfileService>();
            await prof.RecordRoomStatAsync(loser.UserId, "sudoku-duel", isWin: false);
        }

        room.LastResult = new
        {
            winnerName = winner?.Name ?? "Rakip",
            winnerConnectionId = winner?.ConnectionId,
            reason = wonBySolve ? "Tahtayı ilk tamamlayan kazandı!" : "Rakip 3 hata limitine ulaştı!",
            elapsedSeconds
        };
        await Clients.Group(code).SendAsync("MatchEnded", room.LastResult);
    }

    public async Task RequestRematch(string roomCode)
    {
        if (!TryGetActiveRoom(roomCode, out _, out var room) || room.Guest == null) return;

        var isHostCaller = room.Host.ConnectionId == Context.ConnectionId;
        var isGuestCaller = room.Guest.ConnectionId == Context.ConnectionId;
        if (!isHostCaller && !isGuestCaller) return;

        var seed = Random.Shared.Next(10_000, 999_999);
        var (puzzle, solution) = _sudokuService.GenerateDeterministicSudoku(room.Difficulty, seed);
        room.Puzzle = puzzle;
        room.Solution = solution;
        room.IsFinished = false;
        room.IsStarted = true;
        room.Host.ProgressPercent = 0;
        room.Host.Mistakes = 0;
        room.Guest.ProgressPercent = 0;
        room.Guest.Mistakes = 0;

        await BroadcastMatchStartAsync(room);
    }

    private Task BroadcastMatchStartAsync(DuelRoom room)
    {
        return Clients.Group(room.Code).SendAsync("MatchStarted", new
        {
            code = room.Code,
            difficulty = room.Difficulty,
            hostConnectionId = room.Host.ConnectionId,
            hostName = room.Host.Name,
            hostAvatarImagePath = room.Host.AvatarImagePath,
            guestName = room.Guest?.Name ?? "Rakip",
            guestAvatarImagePath = room.Guest?.AvatarImagePath,
            puzzle = room.Puzzle,
            solution = room.Solution
        });
    }
}
