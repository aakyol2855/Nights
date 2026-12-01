using System.Collections.Concurrent;
using System.Security.Claims;
using Microsoft.AspNetCore.SignalR;
using Nights.Services.Interfaces;

namespace Nights.Hubs;

public sealed class SudokuDuelHub : Hub
{
    private sealed class DuelPlayer
    {
        public string ConnectionId { get; set; } = string.Empty;
        public string? UserId { get; set; }
        public string Name { get; set; } = "Oyuncu";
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
    }

    private static readonly ConcurrentDictionary<string, DuelRoom> Rooms = new(StringComparer.OrdinalIgnoreCase);
    private static readonly ConcurrentDictionary<string, string> OnlineUsers = new(StringComparer.OrdinalIgnoreCase);

    private readonly IDailySudokuService _sudokuService;
    private readonly IServiceScopeFactory _scopeFactory;

    public SudokuDuelHub(IDailySudokuService sudokuService, IServiceScopeFactory scopeFactory)
    {
        _sudokuService = sudokuService;
        _scopeFactory = scopeFactory;
    }

    private string CurrentDisplayName()
    {
        var raw = Context.User?.Identity?.Name;
        if (string.IsNullOrWhiteSpace(raw)) return $"Misafir-{Context.ConnectionId[..4]}";
        return raw.Contains('@') ? raw.Split('@')[0] : raw;
    }

    public override Task OnConnectedAsync()
    {
        var name = CurrentDisplayName();
        OnlineUsers[name] = Context.ConnectionId;
        return base.OnConnectedAsync();
    }

    public override Task OnDisconnectedAsync(Exception? exception)
    {
        var name = CurrentDisplayName();
        OnlineUsers.TryRemove(name, out _);
        return base.OnDisconnectedAsync(exception);
    }

    public async Task CreateRoom(string difficulty, string? inviteUsername = null)
    {
        var diff = difficulty is "easy" or "hard" ? difficulty : "medium";
        var code = $"SD-{Guid.NewGuid().ToString("N")[..5].ToUpperInvariant()}";
        var seed = Random.Shared.Next(10_000, 999_999);
        var (puzzle, solution) = _sudokuService.GenerateDeterministicSudoku(diff, seed);

        var room = new DuelRoom
        {
            Code = code,
            Difficulty = diff,
            Puzzle = puzzle,
            Solution = solution,
            Host = new DuelPlayer
            {
                ConnectionId = Context.ConnectionId,
                UserId = Context.User?.FindFirstValue(ClaimTypes.NameIdentifier),
                Name = CurrentDisplayName()
            }
        };

        Rooms[code] = room;
        await Groups.AddToGroupAsync(Context.ConnectionId, code);
        await Clients.Caller.SendAsync("RoomCreated", new { code, difficulty = diff, hostName = room.Host.Name });

        if (!string.IsNullOrWhiteSpace(inviteUsername))
        {
            var cleanTarget = inviteUsername.Trim();
            if (cleanTarget.Contains('@')) cleanTarget = cleanTarget.Split('@')[0];

            if (OnlineUsers.TryGetValue(cleanTarget, out var targetConn))
            {
                await Clients.Client(targetConn).SendAsync("InviteReceived", new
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
        var code = (roomCode ?? string.Empty).Trim().ToUpperInvariant();
        if (!Rooms.TryGetValue(code, out var room))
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
        var code = (roomCode ?? string.Empty).Trim().ToUpperInvariant();
        if (!Rooms.TryGetValue(code, out var room))
        {
            await Clients.Caller.SendAsync("DuelError", "Bu davet koduna ait bir oda bulunamadı.");
            return;
        }

        if (room.IsStarted && room.Guest != null && room.Guest.ConnectionId != Context.ConnectionId)
        {
            await Clients.Caller.SendAsync("DuelError", "Bu oda zaten dolu.");
            return;
        }

        room.Guest = new DuelPlayer
        {
            ConnectionId = Context.ConnectionId,
            UserId = Context.User?.FindFirstValue(ClaimTypes.NameIdentifier),
            Name = CurrentDisplayName()
        };
        room.IsStarted = true;
        room.IsFinished = false;

        await Groups.AddToGroupAsync(Context.ConnectionId, code);
        await BroadcastMatchStartAsync(room);
    }

    public async Task UpdateProgress(string roomCode, int percent, int mistakes)
    {
        var code = (roomCode ?? string.Empty).Trim().ToUpperInvariant();
        if (!Rooms.TryGetValue(code, out var room) || !room.IsStarted || room.IsFinished) return;

        var safePercent = Math.Clamp(percent, 0, 100);
        var safeMistakes = Math.Clamp(mistakes, 0, 3);

        if (room.Host.ConnectionId == Context.ConnectionId)
        {
            room.Host.ProgressPercent = safePercent;
            room.Host.Mistakes = safeMistakes;
        }
        else if (room.Guest?.ConnectionId == Context.ConnectionId)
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
        var code = (roomCode ?? string.Empty).Trim().ToUpperInvariant();
        if (!Rooms.TryGetValue(code, out var room) || room.IsFinished) return;

        room.IsFinished = true;
        var isHostCaller = room.Host.ConnectionId == Context.ConnectionId;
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

        await Clients.Group(code).SendAsync("MatchEnded", new
        {
            winnerName = winner?.Name ?? "Rakip",
            winnerConnectionId = winner?.ConnectionId,
            reason = wonBySolve ? "Tahtayı ilk tamamlayan kazandı!" : "Rakip 3 hata limitine ulaştı!",
            elapsedSeconds
        });
    }

    public async Task RequestRematch(string roomCode)
    {
        var code = (roomCode ?? string.Empty).Trim().ToUpperInvariant();
        if (!Rooms.TryGetValue(code, out var room) || room.Guest == null) return;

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
            hostName = room.Host.Name,
            guestName = room.Guest?.Name ?? "Rakip",
            puzzle = room.Puzzle,
            solution = room.Solution
        });
    }
}
