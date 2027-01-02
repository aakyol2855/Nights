using System.Security.Claims;
using Microsoft.AspNetCore.SignalR;
using Nights.Security;
using Nights.Services.Games;
using static Nights.Infrastructure.Ui;

namespace Nights.Hubs;

/// <summary>
/// DİVAN Oyunhane — Tam Sunucu Otoriteli (SEC-12) Çok Oyunculu Sudoku Arena SignalR Hub'ı.
/// Desteklenen Modlar: 1v1 Düello (Duel), 3-4 Kişilik Kapışma (BattleRoyale) ve 2-4 Kişilik Ortak Tahta (Coop).
/// </summary>
public sealed class SudokuDuelHub : Hub
{
    private readonly ISudokuArenaService _arenaService;

    public SudokuDuelHub(ISudokuArenaService arenaService)
    {
        _arenaService = arenaService;
    }

    private static bool CanCurrentUserPlay(ClaimsPrincipal? user)
    {
        if (user?.Identity?.IsAuthenticated != true)
            return true;

        return Permissions.HasPermission(user, Permissions.Oyunhane.Play);
    }

    private async Task<bool> EnsureCanPlayAsync()
    {
        if (CanCurrentUserPlay(Context.User))
            return true;

        await Clients.Caller.SendAsync("DuelError", T("Oyunhane oynama yetkiniz kısıtlanmıştır.", "Your account is not allowed to play right now."));
        return false;
    }

    private string? CurrentUserId() =>
        Context.User?.Identity?.IsAuthenticated == true
            ? Context.User.FindFirstValue(ClaimTypes.NameIdentifier)
            : null;

    private string CurrentDisplayName()
    {
        if (Context.User?.Identity?.IsAuthenticated == true)
        {
            return GameScoreService.SanitizeRegisteredUserName(Context.User.Identity.Name);
        }

        var conn = Context.ConnectionId ?? string.Empty;
        var suffix = conn.Length >= 4 ? conn[..4].ToUpperInvariant() : conn.ToUpperInvariant();
        return T($"Misafir-{suffix}", $"Guest-{suffix}");
    }

    public override async Task OnConnectedAsync()
    {
        await Groups.AddToGroupAsync(Context.ConnectionId, SudokuArenaService.LobbyGroupName);

        if (CanCurrentUserPlay(Context.User))
        {
            _arenaService.RegisterOnlineUser(CurrentDisplayName(), Context.ConnectionId);
            await Clients.Caller.SendAsync("PublicRoomsUpdated", _arenaService.GetPublicLobbyRooms());
        }

        await base.OnConnectedAsync();
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        await _arenaService.HandleDisconnectAsync(Context.ConnectionId, CurrentDisplayName());
        await base.OnDisconnectedAsync(exception);
    }

    public async Task<IReadOnlyList<SudokuArenaPublicRoomDto>> GetPublicRooms()
    {
        var rooms = _arenaService.GetPublicLobbyRooms();
        await Clients.Caller.SendAsync("PublicRoomsUpdated", rooms);
        return rooms;
    }

    public async Task CreateArenaRoom(
        string mode,
        string difficulty,
        int maxPlayers,
        bool isPublic,
        string? inviteUsername = null)
    {
        if (!await EnsureCanPlayAsync())
            return;

        await _arenaService.CreateRoomAsync(
            Context.ConnectionId,
            CurrentUserId(),
            CurrentDisplayName(),
            mode,
            difficulty,
            maxPlayers,
            isPublic,
            inviteUsername);
    }

    /// <summary>
    /// Geriye dönük 1v1 Düello oda kurma uyumluluğu.
    /// </summary>
    public Task CreateRoom(string difficulty, string? inviteUsername = null) =>
        CreateArenaRoom("Duel", difficulty, maxPlayers: 2, isPublic: false, inviteUsername);

    public async Task RespondInvite(string roomCode, bool accept)
    {
        if (!await EnsureCanPlayAsync())
            return;

        await _arenaService.RespondInviteAsync(
            Context.ConnectionId,
            CurrentUserId(),
            CurrentDisplayName(),
            roomCode,
            accept);
    }

    public async Task JoinRoom(string roomCode)
    {
        if (!await EnsureCanPlayAsync())
            return;

        await _arenaService.JoinRoomAsync(
            Context.ConnectionId,
            CurrentUserId(),
            CurrentDisplayName(),
            roomCode);
    }

    public async Task<bool> ResumeSeat(string roomCode, string seatKey)
    {
        if (!await EnsureCanPlayAsync())
            return false;

        return await _arenaService.ResumeSeatAsync(Context.ConnectionId, roomCode, seatKey);
    }

    public Task LeaveRoom(string roomCode) =>
        _arenaService.LeaveRoomAsync(Context.ConnectionId, roomCode);

    public async Task StartMatch(string roomCode)
    {
        if (!await EnsureCanPlayAsync())
            return;

        await _arenaService.StartMatchByHostAsync(Context.ConnectionId, roomCode);
    }

    public async Task SubmitCellMove(string roomCode, int cellIndex, int value)
    {
        if (!await EnsureCanPlayAsync())
            return;

        await _arenaService.SubmitCellMoveAsync(Context.ConnectionId, roomCode, cellIndex, value);
    }

    public Task BroadcastCursor(string roomCode, int cellIndex)
    {
        if (!CanCurrentUserPlay(Context.User))
            return Task.CompletedTask;

        return _arenaService.BroadcastCursorAsync(Context.ConnectionId, roomCode, cellIndex);
    }

    public async Task RequestRematch(string roomCode)
    {
        if (!await EnsureCanPlayAsync())
            return;

        await _arenaService.RequestRematchAsync(Context.ConnectionId, roomCode);
    }
}
