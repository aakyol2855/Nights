using System.Collections.Concurrent;
using System.Security.Claims;
using Microsoft.AspNetCore.SignalR;
using Nights.Services.Interfaces;

namespace Nights.Hubs;

public sealed class TabooHub : Hub
{
    private const int MaxActiveRooms = 200;
    private static readonly TimeSpan RoomIdleTimeout = TimeSpan.FromMinutes(30);

    private sealed class TabooRoom
    {
        public string Code { get; init; } = string.Empty;
        public string Team1Name { get; set; } = "Takım 1";
        public string Team2Name { get; set; } = "Takım 2";
        public int Team1Score { get; set; }
        public int Team2Score { get; set; }
        public int ActiveTeam { get; set; } = 1;
        public int TurnSeconds { get; set; } = 60;
        public int MaxPasses { get; set; } = 3;
        public int PassesLeft { get; set; } = 3;
        public string? NarratorConnectionId { get; set; }
        public string? RefereeConnectionId { get; set; }
        public List<TabooCardDto> Deck { get; set; } = new();
        public int CardIndex { get; set; }
        public bool TurnRunning { get; set; }
        public DateTime TurnEndsAtUtc { get; set; }
        public DateTime LastActivityUtc { get; set; } = DateTime.UtcNow;
    }

    private static readonly ConcurrentDictionary<string, TabooRoom> Rooms = new(StringComparer.OrdinalIgnoreCase);
    private readonly IServiceScopeFactory _scopeFactory;

    public TabooHub(IServiceScopeFactory scopeFactory)
    {
        _scopeFactory = scopeFactory;
    }

    private static void PruneExpiredRooms()
    {
        var now = DateTime.UtcNow;
        foreach (var kv in Rooms)
        {
            if ((now - kv.Value.LastActivityUtc) > RoomIdleTimeout)
            {
                Rooms.TryRemove(kv.Key, out _);
            }
        }
    }

    private static bool TryGetActiveRoom(string? roomCode, out string normalizedCode, out TabooRoom room)
    {
        PruneExpiredRooms();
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

    private bool IsRoomParticipant(TabooRoom room) =>
        Context.ConnectionId == room.NarratorConnectionId ||
        Context.ConnectionId == room.RefereeConnectionId;

    private static string Shorten(string name)
    {
        var clean = name.Trim();
        return clean.Length > 30 ? clean[..30] : clean;
    }

    public async Task CreateRoom(string team1, string team2, int turnSeconds, int maxPasses)
    {
        PruneExpiredRooms();
        if (Rooms.Count >= MaxActiveRooms)
        {
            await Clients.Caller.SendAsync("TabooError", "Sunucudaki maksimum aktif oda kapasitesine ulaşıldı. Lütfen kısa bir süre sonra tekrar deneyin.");
            return;
        }

        using var scope = _scopeFactory.CreateScope();
        var tabooService = scope.ServiceProvider.GetRequiredService<ITabooService>();
        var deck = await tabooService.GetShuffledDeckAsync(100);

        var code = $"TB-{Guid.NewGuid().ToString("N")[..5].ToUpperInvariant()}";
        var room = new TabooRoom
        {
            Code = code,
            Team1Name = string.IsNullOrWhiteSpace(team1) ? "Takım 1" : Shorten(team1),
            Team2Name = string.IsNullOrWhiteSpace(team2) ? "Takım 2" : Shorten(team2),
            TurnSeconds = Math.Clamp(turnSeconds, 30, 120),
            MaxPasses = Math.Clamp(maxPasses, 1, 5),
            PassesLeft = Math.Clamp(maxPasses, 1, 5),
            NarratorConnectionId = Context.ConnectionId,
            Deck = deck,
            LastActivityUtc = DateTime.UtcNow
        };

        Rooms[code] = room;
        await Groups.AddToGroupAsync(Context.ConnectionId, code);
        await BroadcastRoomStateAsync(room);
    }

    public async Task JoinRoom(string roomCode, string role)
    {
        if (!TryGetActiveRoom(roomCode, out var code, out var room))
        {
            await Clients.Caller.SendAsync("TabooError", "Oda bulunamadı veya 30 dakikalık hareketsizlik süresi doldu.");
            return;
        }

        if (string.Equals(role, "referee", StringComparison.OrdinalIgnoreCase))
        {
            room.RefereeConnectionId = Context.ConnectionId;
        }
        else if (string.Equals(role, "narrator", StringComparison.OrdinalIgnoreCase))
        {
            room.NarratorConnectionId = Context.ConnectionId;
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, code);
        await BroadcastRoomStateAsync(room);
    }

    public async Task StartTurn(string roomCode)
    {
        if (!TryGetActiveRoom(roomCode, out _, out var room) || !IsRoomParticipant(room)) return;

        if (room.TurnRunning && DateTime.UtcNow < room.TurnEndsAtUtc) return;

        room.TurnRunning = true;
        room.TurnEndsAtUtc = DateTime.UtcNow.AddSeconds(room.TurnSeconds);
        room.PassesLeft = room.MaxPasses;
        await BroadcastRoomStateAsync(room);
    }

    public async Task SubmitAction(string roomCode, string action)
    {
        if (!TryGetActiveRoom(roomCode, out _, out var room) || !room.TurnRunning || !IsRoomParticipant(room)) return;

        // Süre dolduktan sonra (küçük ağ gecikmesi payıyla) puan alınamaz
        if (DateTime.UtcNow > room.TurnEndsAtUtc.AddSeconds(1.5))
        {
            await FinishTurnAsync(room);
            return;
        }

        var act = (action ?? string.Empty).Trim().ToLowerInvariant();
        if (act == "correct")
        {
            if (room.ActiveTeam == 1) room.Team1Score++; else room.Team2Score++;
            room.CardIndex = (room.CardIndex + 1) % Math.Max(1, room.Deck.Count);
        }
        else if (act == "taboo")
        {
            if (room.ActiveTeam == 1) room.Team1Score--; else room.Team2Score--;
            room.CardIndex = (room.CardIndex + 1) % Math.Max(1, room.Deck.Count);
        }
        else if (act == "pass" && room.PassesLeft > 0)
        {
            room.PassesLeft--;
            room.CardIndex = (room.CardIndex + 1) % Math.Max(1, room.Deck.Count);
        }

        await BroadcastRoomStateAsync(room);
    }

    public async Task EndTurn(string roomCode)
    {
        if (!TryGetActiveRoom(roomCode, out _, out var room) || !IsRoomParticipant(room)) return;
        await FinishTurnAsync(room);
    }

    // Süre dolunca odadaki her cihaz çağırır; turu yalnızca ilk çağrı bitirir
    public async Task TimeUp(string roomCode)
    {
        if (!TryGetActiveRoom(roomCode, out _, out var room) || !IsRoomParticipant(room)) return;
        if (DateTime.UtcNow < room.TurnEndsAtUtc.AddSeconds(-1.5)) return;
        await FinishTurnAsync(room);
    }

    private async Task FinishTurnAsync(TabooRoom room)
    {
        lock (room)
        {
            if (!room.TurnRunning) return;
            room.TurnRunning = false;
        }

        room.ActiveTeam = room.ActiveTeam == 1 ? 2 : 1;
        room.PassesLeft = room.MaxPasses;
        room.CardIndex = (room.CardIndex + 1) % Math.Max(1, room.Deck.Count);

        var userId = Context.User?.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!string.IsNullOrWhiteSpace(userId))
        {
            using var scope = _scopeFactory.CreateScope();
            var prof = scope.ServiceProvider.GetRequiredService<IProfileService>();
            await prof.RecordRoomStatAsync(userId, "tabu", isWin: room.Team1Score >= room.Team2Score);
        }

        await BroadcastRoomStateAsync(room);
    }

    private Task BroadcastRoomStateAsync(TabooRoom room)
    {
        var currentCard = room.Deck.Count > 0 ? room.Deck[room.CardIndex % room.Deck.Count] : null;
        return Clients.Group(room.Code).SendAsync("TabooStateUpdated", new
        {
            code = room.Code,
            team1Name = room.Team1Name,
            team2Name = room.Team2Name,
            team1Score = room.Team1Score,
            team2Score = room.Team2Score,
            activeTeam = room.ActiveTeam,
            turnSeconds = room.TurnSeconds,
            passesLeft = room.PassesLeft,
            turnRunning = room.TurnRunning,
            remainingSeconds = room.TurnRunning
                ? Math.Max(0, (int)Math.Ceiling((room.TurnEndsAtUtc - DateTime.UtcNow).TotalSeconds))
                : room.TurnSeconds,
            narratorConnectionId = room.NarratorConnectionId,
            refereeConnectionId = room.RefereeConnectionId,
            card = room.TurnRunning ? currentCard : null
        });
    }
}
