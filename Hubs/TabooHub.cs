using System.Collections.Concurrent;
using System.Security.Claims;
using Microsoft.AspNetCore.SignalR;
using Nights.Services.Games;
using Nights.Services.Interfaces;
using static Nights.Infrastructure.Ui;

namespace Nights.Hubs;

public sealed class TabooHub : Hub
{
    private const int MaxActiveRooms = 200;
    private static readonly TimeSpan RoomIdleTimeout = TimeSpan.FromMinutes(30);

    private sealed class Seat
    {
        // Sekmeye özel anahtar: bağlantısı kopan cihaz kendi rolüne geri döner, başka cihaz rolü ele geçiremez
        public string? Key { get; set; }
        public string? ConnectionId { get; set; }
        public string? UserId { get; set; }
    }

    private sealed class TabooRoom
    {
        public RoomGate Gate { get; } = new();
        public string Code { get; init; } = string.Empty;
        public bool IsPublic { get; init; }
        public string ListId { get; } = Guid.NewGuid().ToString("N").ToUpperInvariant();
        public string Team1Name { get; set; } = "Takım 1";
        public string Team2Name { get; set; } = "Takım 2";
        public int Team1Score { get; set; }
        public int Team2Score { get; set; }
        public int ActiveTeam { get; set; } = 1;
        public int TurnSeconds { get; set; } = 60;
        public int MaxPasses { get; set; } = 3;
        public int PassesLeft { get; set; } = 3;
        public Seat Narrator { get; } = new();
        public Seat Referee { get; } = new();
        public bool Finished { get; set; }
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
        if (!Rooms.TryGetValue(normalizedCode, out var found))
        {
            // Listeden katılan oyuncu kodu değil, açık odanın liste kimliğini gönderir
            var listId = normalizedCode;
            found = Rooms.Values.FirstOrDefault(r => r.IsPublic && r.ListId == listId);
        }
        if (found != null && (DateTime.UtcNow - found.LastActivityUtc) <= RoomIdleTimeout)
        {
            normalizedCode = found.Code;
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

    public static IReadOnlyList<OpenRoom> ListOpenRooms()
    {
        PruneExpiredRooms();
        return Rooms.Values
            .Where(r => r.IsPublic && !r.Finished && (r.Narrator.ConnectionId == null) != (r.Referee.ConnectionId == null))
            .OrderByDescending(r => r.LastActivityUtc)
            .Select(r => new OpenRoom(r.ListId, $"{r.Team1Name} – {r.Team2Name}", 1, 2, r.Referee.ConnectionId == null ? "referee" : "narrator"))
            .Take(20)
            .ToList();
    }

    private bool IsRoomParticipant(TabooRoom room) =>
        Context.ConnectionId == room.Narrator.ConnectionId ||
        Context.ConnectionId == room.Referee.ConnectionId;

    private void Sit(Seat seat, string seatKey)
    {
        seat.Key = seatKey;
        seat.ConnectionId = Context.ConnectionId;
        seat.UserId = Context.User?.FindFirstValue(ClaimTypes.NameIdentifier);
    }

    private static string Shorten(string name)
    {
        var clean = name.Trim();
        return clean.Length > 30 ? clean[..30] : clean;
    }

    public async Task CreateRoom(string team1, string team2, int turnSeconds, int maxPasses, string seatKey, bool isPublic = false)
    {
        PruneExpiredRooms();
        if (Rooms.Count >= MaxActiveRooms)
        {
            await Clients.Caller.SendAsync("TabooError", T("Sunucudaki maksimum aktif oda kapasitesine ulaşıldı. Lütfen kısa bir süre sonra tekrar deneyin.", "The server has no free rooms right now. Please try again shortly."));
            return;
        }

        if (isPublic && (GuestNickService.IsOffensive(team1 ?? string.Empty) || GuestNickService.IsOffensive(team2 ?? string.Empty)))
        {
            await Clients.Caller.SendAsync("TabooError", T("Takım adı herkese açık oda için uygun değil.", "This team name is not suitable for a public room."));
            return;
        }

        using var scope = _scopeFactory.CreateScope();
        var tabooService = scope.ServiceProvider.GetRequiredService<ITabooService>();
        var deck = await tabooService.GetShuffledDeckAsync(100);

        var code = $"TB-{Guid.NewGuid().ToString("N")[..5].ToUpperInvariant()}";
        var room = new TabooRoom
        {
            Code = code,
            IsPublic = isPublic,
            Team1Name = string.IsNullOrWhiteSpace(team1) ? T("Takım 1", "Team 1") : Shorten(team1),
            Team2Name = string.IsNullOrWhiteSpace(team2) ? T("Takım 2", "Team 2") : Shorten(team2),
            TurnSeconds = Math.Clamp(turnSeconds, 30, 120),
            MaxPasses = Math.Clamp(maxPasses, 1, 5),
            PassesLeft = Math.Clamp(maxPasses, 1, 5),
            Deck = deck,
            LastActivityUtc = DateTime.UtcNow
        };

        Sit(room.Narrator, seatKey);
        Rooms[code] = room;
        await Groups.AddToGroupAsync(Context.ConnectionId, code);
        await BroadcastRoomStateAsync(room);
    }

    public async Task<bool> JoinRoom(string roomCode, string role, string seatKey)
    {
        if (!TryGetActiveRoom(roomCode, out var code, out var room))
        {
            await Clients.Caller.SendAsync("TabooError", T("Oda bulunamadı veya 30 dakikalık hareketsizlik süresi doldu.", "Room not found, or it closed after 30 idle minutes."));
            return false;
        }

        using var gate = await room.Gate.EnterAsync();
        var isNarrator = string.Equals(role, "narrator", StringComparison.OrdinalIgnoreCase);
        var seat = isNarrator ? room.Narrator : room.Referee;
        var other = isNarrator ? room.Referee : room.Narrator;

        if (seat.ConnectionId != null && seat.ConnectionId != Context.ConnectionId && seat.Key != seatKey)
        {
            await Clients.Caller.SendAsync("TabooError", isNarrator
                ? T("Bu odada anlatıcı cihazı zaten bağlı. Hakem olarak katılabilirsiniz.", "A narrator device is already connected. You can join as referee.")
                : T("Bu odada hakem cihazı zaten bağlı. Anlatıcı olarak katılabilirsiniz.", "A referee device is already connected. You can join as narrator."));
            return false;
        }

        if (other.ConnectionId == Context.ConnectionId) other.ConnectionId = null;
        Sit(seat, seatKey);
        await Groups.AddToGroupAsync(Context.ConnectionId, code);
        await BroadcastRoomStateAsync(room);
        return true;
    }

    public async Task LeaveRoom(string roomCode)
    {
        if (!TryGetActiveRoom(roomCode, out var code, out var room)) return;
        using var gate = await room.Gate.EnterAsync();
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, code);
        await FreeSeatAsync(room);
        if (room.Narrator.ConnectionId == null && room.Referee.ConnectionId == null) Rooms.TryRemove(code, out _);
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        foreach (var room in Rooms.Values)
        {
            using var gate = await room.Gate.EnterAsync();
            await FreeSeatAsync(room);
        }
        await base.OnDisconnectedAsync(exception);
    }

    private async Task FreeSeatAsync(TabooRoom room)
    {
        if (!IsRoomParticipant(room)) return;
        var seat = room.Narrator.ConnectionId == Context.ConnectionId ? room.Narrator : room.Referee;
        seat.ConnectionId = null;
        await BroadcastRoomStateAsync(room);
    }

    public async Task StartTurn(string roomCode)
    {
        if (!TryGetActiveRoom(roomCode, out _, out var room)) return;
        using var gate = await room.Gate.EnterAsync();
        if (!IsRoomParticipant(room) || room.Finished) return;
        if (room.TurnRunning && DateTime.UtcNow < room.TurnEndsAtUtc) return;

        room.TurnRunning = true;
        room.TurnEndsAtUtc = DateTime.UtcNow.AddSeconds(room.TurnSeconds);
        room.PassesLeft = room.MaxPasses;
        await BroadcastRoomStateAsync(room);
    }

    public async Task SubmitAction(string roomCode, string action, int cardNo)
    {
        if (!TryGetActiveRoom(roomCode, out _, out var room)) return;
        using var gate = await room.Gate.EnterAsync();
        if (!room.TurnRunning || !IsRoomParticipant(room)) return;

        // Süre dolduktan sonra (küçük ağ gecikmesi payıyla) puan alınamaz
        if (DateTime.UtcNow > room.TurnEndsAtUtc.AddSeconds(1.5))
        {
            await FinishTurnAsync(room);
            return;
        }

        // İki cihaz aynı karta birlikte basarsa yalnızca ilki sayılır
        if (cardNo != room.CardIndex) return;

        switch ((action ?? string.Empty).Trim().ToLowerInvariant())
        {
            case "correct":
                AddScore(room, 1);
                break;
            case "taboo":
                AddScore(room, -1);
                break;
            case "pass" when room.PassesLeft > 0:
                room.PassesLeft--;
                break;
            default:
                return;
        }

        NextCard(room);
        await BroadcastRoomStateAsync(room);
    }

    private static void AddScore(TabooRoom room, int points)
    {
        if (room.ActiveTeam == 1) room.Team1Score += points; else room.Team2Score += points;
    }

    private static void NextCard(TabooRoom room) =>
        room.CardIndex = (room.CardIndex + 1) % Math.Max(1, room.Deck.Count);

    public async Task EndTurn(string roomCode)
    {
        if (!TryGetActiveRoom(roomCode, out _, out var room)) return;
        using var gate = await room.Gate.EnterAsync();
        if (IsRoomParticipant(room)) await FinishTurnAsync(room);
    }

    // Süre dolunca odadaki her cihaz çağırır; turu yalnızca ilk çağrı bitirir
    public async Task TimeUp(string roomCode)
    {
        if (!TryGetActiveRoom(roomCode, out _, out var room)) return;
        using var gate = await room.Gate.EnterAsync();
        if (!IsRoomParticipant(room) || DateTime.UtcNow < room.TurnEndsAtUtc.AddSeconds(-1.5)) return;
        await FinishTurnAsync(room);
    }

    private async Task FinishTurnAsync(TabooRoom room)
    {
        if (!room.TurnRunning) return;
        room.TurnRunning = false;
        room.ActiveTeam = room.ActiveTeam == 1 ? 2 : 1;
        room.PassesLeft = room.MaxPasses;
        NextCard(room);
        await BroadcastRoomStateAsync(room);
    }

    public async Task FinishGame(string roomCode)
    {
        if (!TryGetActiveRoom(roomCode, out _, out var room)) return;
        using var gate = await room.Gate.EnterAsync();
        if (!IsRoomParticipant(room) || room.TurnRunning || room.Finished) return;
        room.Finished = true;

        var userIds = new[] { room.Narrator.UserId, room.Referee.UserId }
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct()
            .ToList();
        if (userIds.Count > 0)
        {
            using var scope = _scopeFactory.CreateScope();
            var prof = scope.ServiceProvider.GetRequiredService<IProfileService>();
            foreach (var id in userIds)
                await prof.RecordRoomStatAsync(id!, "tabu", isWin: room.Team1Score >= room.Team2Score);
        }

        await BroadcastRoomStateAsync(room);
    }

    public async Task NewGame(string roomCode)
    {
        if (!TryGetActiveRoom(roomCode, out _, out var room)) return;
        using var gate = await room.Gate.EnterAsync();
        if (!IsRoomParticipant(room) || !room.Finished) return;

        room.Finished = false;
        room.Team1Score = 0;
        room.Team2Score = 0;
        room.ActiveTeam = 1;
        await BroadcastRoomStateAsync(room);
    }

    private Task BroadcastRoomStateAsync(TabooRoom room)
    {
        var currentCard = room.Deck.Count > 0 ? room.Deck[room.CardIndex % room.Deck.Count] : null;
        return Clients.Group(room.Code).SendAsync("TabooStateUpdated", new
        {
            code = room.Code,
            isPublic = room.IsPublic,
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
            narratorConnected = room.Narrator.ConnectionId != null,
            refereeConnected = room.Referee.ConnectionId != null,
            finished = room.Finished,
            cardNo = room.CardIndex,
            card = room.TurnRunning ? currentCard : null
        });
    }
}
