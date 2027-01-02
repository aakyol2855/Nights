using System.Collections.Concurrent;
using System.Security.Claims;
using Microsoft.AspNetCore.SignalR;
using Nights.Services.Games;
using Nights.Services.Implementations;
using Nights.Services.Interfaces;
using static Nights.Infrastructure.Ui;

namespace Nights.Hubs;

public sealed class VampireHub : Hub
{
    private const int MaxActiveRooms = 200;
    private static readonly TimeSpan RoomIdleTimeout = TimeSpan.FromMinutes(30);

    private sealed class VampirePlayer
    {
        // Yalnızca oyuncunun kendisine gönderilir; yeniden bağlanınca koltuğunu geri almasını sağlar
        public string SeatKey { get; } = Guid.NewGuid().ToString("N");
        public bool IsConnected { get; set; } = true;
        public string ConnectionId { get; set; } = string.Empty;
        public string? UserId { get; set; }
        public string Name { get; set; } = "Oyuncu";
        public string? AvatarImagePath { get; set; }
        public bool IsReady { get; set; }
        public bool IsAlive { get; set; } = true;
        public string RealRole { get; set; } = "Koylu"; // Vampir | Koylu | Doktor | Gozcu | Deli
        public string PerceivedRole => RealRole == "Deli" ? "Gozcu" : RealRole; // Feign mekaniği!
        public string? LastProtectedTargetId { get; set; }
    }

    private sealed class VampireRoom
    {
        public RoomGate Gate { get; } = new();
        public string Code { get; init; } = string.Empty;
        public bool IsPublic { get; init; }
        public string ListId { get; } = Guid.NewGuid().ToString("N").ToUpperInvariant();
        public string HostConnectionId { get; set; } = string.Empty;
        public string FounderSeatKey { get; set; } = string.Empty;
        public string Phase { get; set; } = "Lobby"; // Lobby | Night | Day | Ended
        public int DayNumber { get; set; }
        public List<VampirePlayer> Players { get; } = new();
        public Dictionary<string, string> NightActions { get; } = new(); // actorConnId -> targetConnId
        public Dictionary<string, string> DayVotes { get; } = new(); // voterConnId -> targetConnId
        public List<LogLine> Logs { get; } = new();
        public string? WinnerSide { get; set; }
        public DateTime LastActivityUtc { get; set; } = DateTime.UtcNow;

        public void Log(string tr, string en) => Logs.Add(new LogLine(tr, en));
    }

    // Odadakiler farklı dilde olabilir; her satır iki dilde gider, tarayıcı kendi dilini gösterir
    private sealed record LogLine(string Tr, string En);

    private static (string Tr, string En) RoleName(string role) => role switch
    {
        "Vampir" => ("Vampir", "Vampire"),
        "Doktor" => ("Doktor", "Doctor"),
        "Gozcu" => ("Gözcü", "Seer"),
        "Deli" => ("Deli", "Fool"),
        _ => ("Köylü", "Villager")
    };

    private static LogLine SeerReport(string name, bool isVampire) => new(
        $"🔍 Gözcü Raporu: {name} → {(isVampire ? "VAMPİR!" : "Masum (Köy Tarafı)")}",
        $"🔍 Seer report: {name} → {(isVampire ? "VAMPIRE!" : "Innocent (village side)")}");

    private static readonly ConcurrentDictionary<string, VampireRoom> Rooms = new(StringComparer.OrdinalIgnoreCase);
    private readonly IServiceScopeFactory _scopeFactory;

    public VampireHub(IServiceScopeFactory scopeFactory)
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

    private static bool TryGetActiveRoom(string? roomCode, out string normalizedCode, out VampireRoom room)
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
            .Where(r => r.IsPublic && r.Phase == "Lobby")
            .Select(r => new { Room = r, Present = r.Players.ToArray().Where(p => p.IsConnected).ToList() })
            .Where(x => x.Present.Count is > 0 and < 12)
            .OrderByDescending(x => x.Room.LastActivityUtc)
            .Select(x => new OpenRoom(x.Room.ListId,
                (x.Present.FirstOrDefault(p => p.ConnectionId == x.Room.HostConnectionId) ?? x.Present[0]).Name, x.Present.Count, 12))
            .Take(20)
            .ToList();
    }

    private async Task<bool> IsNameAllowedAsync(string? customName)
    {
        if (Context.User?.Identity?.IsAuthenticated == true) return true;
        using var scope = _scopeFactory.CreateScope();
        var error = await scope.ServiceProvider.GetRequiredService<GuestNickService>().ValidateAsync(customName);
        if (error == null) return true;
        await Clients.Caller.SendAsync("VampireError", error);
        return false;
    }

    private string ResolveName(string? customName)
    {
        // Üye kendi adıyla oynar; misafirin rumuzu IsNameAllowedAsync ile denetlenmiştir
        if (Context.User?.Identity is { IsAuthenticated: true, Name: { Length: > 0 } userName })
            return GameScoreService.SanitizeRegisteredUserName(userName);
        if (!string.IsNullOrWhiteSpace(customName)) return customName.Trim();
        return T($"Oyuncu-{Context.ConnectionId[..4]}", $"Player-{Context.ConnectionId[..4]}");
    }

    private async Task<string?> ResolveAvatarPathAsync(string? userId)
    {
        if (string.IsNullOrWhiteSpace(userId)) return null;
        using var scope = _scopeFactory.CreateScope();
        var prof = scope.ServiceProvider.GetRequiredService<IProfileService>();
        var key = await prof.GetUserAvatarKeyAsync(userId);
        return prof.GetAvatarInfo(key).ImagePath;
    }

    public async Task CreateRoom(string? playerName = null, bool isPublic = false)
    {
        PruneExpiredRooms();
        if (Rooms.Count >= MaxActiveRooms)
        {
            await Clients.Caller.SendAsync("VampireError", T("Sunucudaki maksimum aktif oda kapasitesine ulaşıldı. Lütfen kısa bir süre sonra tekrar deneyin.", "The server has no free rooms right now. Please try again shortly."));
            return;
        }

        if (!await IsNameAllowedAsync(playerName)) return;

        var userId = Context.User?.FindFirstValue(ClaimTypes.NameIdentifier);
        var avatarPath = await ResolveAvatarPathAsync(userId);
        var code = $"VK-{Guid.NewGuid().ToString("N")[..5].ToUpperInvariant()}";
        var room = new VampireRoom
        {
            Code = code,
            IsPublic = isPublic,
            HostConnectionId = Context.ConnectionId,
            LastActivityUtc = DateTime.UtcNow
        };
        room.Players.Add(new VampirePlayer
        {
            ConnectionId = Context.ConnectionId,
            UserId = userId,
            Name = ResolveName(playerName),
            AvatarImagePath = avatarPath,
            IsReady = true
        });
        room.FounderSeatKey = room.Players[0].SeatKey;
        room.Log("Oda kuruldu. 4–12 oyuncu katıldığında oyun başlatılabilir.", "The room is open. The game can start with 4–12 players.");

        Rooms[code] = room;
        await Groups.AddToGroupAsync(Context.ConnectionId, code);
        await Clients.Caller.SendAsync("SeatAssigned", new { code, key = room.FounderSeatKey });
        await BroadcastRoomStateAsync(room);
    }

    public async Task JoinRoom(string roomCode, string? playerName = null)
    {
        if (!await IsNameAllowedAsync(playerName)) return;
        if (!TryGetActiveRoom(roomCode, out var code, out var room))
        {
            await Clients.Caller.SendAsync("VampireError", T("Oda bulunamadı veya 30 dakikalık hareketsizlik süresi doldu.", "Room not found, or it closed after 30 idle minutes."));
            return;
        }
        using var gate = await room.Gate.EnterAsync();
        if (room.Phase != "Lobby")
        {
            await Clients.Caller.SendAsync("VampireError", T("Bu odada oyun zaten başlamış.", "The game in this room has already started."));
            return;
        }
        if (room.Players.Count >= 12) room.Players.RemoveAll(p => !p.IsConnected);
        if (room.Players.Count >= 12)
        {
            await Clients.Caller.SendAsync("VampireError", T("Oda dolu (en fazla 12 oyuncu).", "The room is full (12 players at most)."));
            return;
        }
        if (!room.Players.Any(p => p.ConnectionId == Context.ConnectionId))
        {
            var userId = Context.User?.FindFirstValue(ClaimTypes.NameIdentifier);
            var avatarPath = await ResolveAvatarPathAsync(userId);
            var p = new VampirePlayer
            {
                ConnectionId = Context.ConnectionId,
                UserId = userId,
                Name = ResolveName(playerName),
                AvatarImagePath = avatarPath,
                IsReady = false
            };
            room.Players.Add(p);
            room.Log($"{p.Name} odaya katıldı.", $"{p.Name} joined the room.");
            await Clients.Caller.SendAsync("SeatAssigned", new { code, key = p.SeatKey });
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, code);
        await BroadcastRoomStateAsync(room);
    }

    // Telefon ekranı kapanınca ya da sayfa yenilenince bağlantı kimliği değişir; oyuncu aynı rolle devam eder
    public async Task ResumeSeat(string roomCode, string seatKey)
    {
        if (!TryGetActiveRoom(roomCode, out var code, out var room))
        {
            await Clients.Caller.SendAsync("SeatLost");
            return;
        }

        using var gate = await room.Gate.EnterAsync();
        var player = room.Players.FirstOrDefault(p => p.SeatKey == seatKey);
        if (player == null)
        {
            await Clients.Caller.SendAsync("SeatLost");
            return;
        }

        var oldId = player.ConnectionId;
        var newId = Context.ConnectionId;
        player.ConnectionId = newId;
        player.IsConnected = true;

        foreach (var map in new[] { room.NightActions, room.DayVotes })
        {
            if (map.Remove(oldId, out var target)) map[newId] = target;
            foreach (var key in map.Where(kv => kv.Value == oldId).Select(kv => kv.Key).ToList()) map[key] = newId;
        }
        foreach (var p in room.Players.Where(p => p.LastProtectedTargetId == oldId)) p.LastProtectedTargetId = newId;
        // Kurucu da geçici yetkili de bağlı değilse odayı ilk dönen yönetir; yoksa oyun kilitlenir
        var hostIsPresent = room.Players.Any(p => p.IsConnected && p.ConnectionId == room.HostConnectionId);
        if (!hostIsPresent || room.HostConnectionId == oldId || room.FounderSeatKey == seatKey) room.HostConnectionId = newId;

        await Groups.AddToGroupAsync(newId, code);
        if (room.Phase != "Lobby") await SendRoleAsync(player);
        await BroadcastRoomStateAsync(room);
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        foreach (var room in Rooms.Values)
        {
            using var gate = await room.Gate.EnterAsync();
            var player = room.Players.FirstOrDefault(p => p.ConnectionId == Context.ConnectionId);
            if (player == null) continue;

            player.IsConnected = false;
            // Kurucu düşerse oyun kilitlenmesin; geri dönerse yetkisini geri alır
            HandOverHost(room);
            await BroadcastRoomStateAsync(room);
        }
        await base.OnDisconnectedAsync(exception);
    }

    private void HandOverHost(VampireRoom room)
    {
        if (room.HostConnectionId != Context.ConnectionId) return;
        var next = room.Players.FirstOrDefault(p => p.IsConnected && p.ConnectionId != Context.ConnectionId);
        if (next != null) room.HostConnectionId = next.ConnectionId;
    }

    // Kendi isteğiyle ayrılan oyuncu beklenmez: lobiden silinir, oyun sırasında elenmiş sayılır
    public async Task LeaveRoom(string roomCode)
    {
        if (!TryGetActiveRoom(roomCode, out var code, out var room)) return;
        using var gate = await room.Gate.EnterAsync();

        var player = room.Players.FirstOrDefault(p => p.ConnectionId == Context.ConnectionId);
        if (player == null) return;

        await Groups.RemoveFromGroupAsync(Context.ConnectionId, code);
        HandOverHost(room);
        player.IsConnected = false;

        if (room.Players.All(p => !p.IsConnected))
        {
            Rooms.TryRemove(code, out _);
            return;
        }

        if (room.Phase == "Lobby")
        {
            room.Players.Remove(player);
            room.Log($"{player.Name} odadan ayrıldı.", $"{player.Name} left the room.");
        }
        else if (room.Phase != "Ended" && player.IsAlive)
        {
            player.IsAlive = false;
            room.NightActions.Remove(player.ConnectionId);
            room.DayVotes.Remove(player.ConnectionId);
            room.Log($"🚪 {player.Name} köyü terk etti. (Gerçek Rolü: {RoleName(player.RealRole).Tr})", $"🚪 {player.Name} left the village. (Real role: {RoleName(player.RealRole).En})");
            if (await CheckAndFinalizeWinAsync(room)) return;
        }

        await BroadcastRoomStateAsync(room);
    }

    private Task SendRoleAsync(VampirePlayer p) =>
        Clients.Client(p.ConnectionId).SendAsync("RoleAssigned", new
        {
            role = p.PerceivedRole,
            imagePath = $"/images/games/vampir-koylu/{p.PerceivedRole.ToLowerInvariant()}.webp"
        });

    public async Task ToggleReady(string roomCode)
    {
        if (!TryGetActiveRoom(roomCode, out _, out var room)) return;
        using var gate = await room.Gate.EnterAsync();
        if (room.Phase != "Lobby") return;

        var player = room.Players.FirstOrDefault(p => p.ConnectionId == Context.ConnectionId);
        if (player == null) return;
        player.IsReady = !player.IsReady;
        await BroadcastRoomStateAsync(room);
    }

    public async Task StartGame(string roomCode)
    {
        if (!TryGetActiveRoom(roomCode, out _, out var room)) return;
        using var gate = await room.Gate.EnterAsync();

        if (room.HostConnectionId != Context.ConnectionId)
        {
            await Clients.Caller.SendAsync("VampireError", T("Oyunu yalnızca oda kurucusu başlatabilir.", "Only the host can start the game."));
            return;
        }
        if (room.Phase != "Lobby") return;

        room.Players.RemoveAll(p => !p.IsConnected);
        if (room.Players.Count < 4)
        {
            await BroadcastRoomStateAsync(room);
            await Clients.Caller.SendAsync("VampireError", T("Vampir Köylü için en az 4 oyuncu gereklidir.", "Vampire Village needs at least 4 players."));
            return;
        }

        // Rol Dağıtımı (Vampir, Doktor, Gözcü, Deli + Köylüler)
        var roles = new List<string> { "Vampir", "Doktor", "Gozcu", "Deli" };
        if (room.Players.Count >= 7) roles.Add("Vampir");
        while (roles.Count < room.Players.Count) roles.Add("Koylu");

        var rng = Random.Shared;
        roles = roles.OrderBy(_ => rng.Next()).ToList();

        for (int i = 0; i < room.Players.Count; i++)
        {
            room.Players[i].RealRole = roles[i];
            room.Players[i].IsAlive = true;
            room.Players[i].LastProtectedTargetId = null;
        }

        room.DayNumber = 1;
        room.Phase = "Night";
        room.NightActions.Clear();
        room.DayVotes.Clear();
        room.Log("🌙 1. Gece başladı! Gece rolleri gizli hedeflerini seçsin (30 sn).", "🌙 Night 1 begins! Night roles, pick your secret targets (30 s).");

        // Her oyuncuya kendi gördüğü rolü (Deli kendini Gözcü görür!) gizlice gönder
        foreach (var p in room.Players)
        {
            await SendRoleAsync(p);
        }

        await BroadcastRoomStateAsync(room);
    }

    public async Task SubmitNightAction(string roomCode, string targetConnectionId)
    {
        if (!TryGetActiveRoom(roomCode, out _, out var room)) return;
        using var gate = await room.Gate.EnterAsync();
        if (room.Phase != "Night") return;

        var actor = room.Players.FirstOrDefault(p => p.ConnectionId == Context.ConnectionId && p.IsAlive);
        var target = room.Players.FirstOrDefault(p => p.ConnectionId == targetConnectionId && p.IsAlive);
        if (actor == null || target == null) return;

        if (actor.RealRole == "Doktor" && actor.LastProtectedTargetId == target.ConnectionId)
        {
            await Clients.Caller.SendAsync("VampireError", T("Doktor üst üste iki gece aynı kişiyi koruyamaz!", "The Doctor cannot protect the same person two nights in a row!"));
            return;
        }

        room.NightActions[actor.ConnectionId] = target.ConnectionId;
        await Clients.Caller.SendAsync("NightActionConfirmed", T($"Hedef seçildi: {target.Name}", $"Target chosen: {target.Name}"));
    }

    public async Task ResolveNight(string roomCode)
    {
        if (!TryGetActiveRoom(roomCode, out _, out var room)) return;
        using var gate = await room.Gate.EnterAsync();
        if (room.Phase != "Night") return;
        if (room.HostConnectionId != Context.ConnectionId) return;

        string? vampireTargetId = null;
        string? doctorTargetId = null;

        foreach (var kv in room.NightActions)
        {
            var actor = room.Players.FirstOrDefault(p => p.ConnectionId == kv.Key && p.IsAlive);
            var target = room.Players.FirstOrDefault(p => p.ConnectionId == kv.Value && p.IsAlive);
            if (actor == null || target == null) continue;

            if (actor.RealRole == "Vampir")
            {
                vampireTargetId = target.ConnectionId;
            }
            else if (actor.RealRole == "Doktor")
            {
                doctorTargetId = target.ConnectionId;
                actor.LastProtectedTargetId = target.ConnectionId;
            }
            else if (actor.RealRole == "Gozcu")
            {
                var isVamp = target.RealRole == "Vampir";
                await Clients.Client(actor.ConnectionId).SendAsync("InspectionResult",
                    SeerReport(target.Name, isVamp));
            }
            else if (actor.RealRole == "Deli")
            {
                // Feign Mekaniği: Deli kendini Gözcü sanır ama rastgele/yanıltıcı bilgi alır!
                var fakeIsVamp = Random.Shared.Next(2) == 0;
                await Clients.Client(actor.ConnectionId).SendAsync("InspectionResult",
                    SeerReport(target.Name, fakeIsVamp));
            }
        }

        if (!string.IsNullOrEmpty(vampireTargetId) && vampireTargetId != doctorTargetId)
        {
            var victim = room.Players.FirstOrDefault(p => p.ConnectionId == vampireTargetId);
            if (victim != null)
            {
                victim.IsAlive = false;
                room.Log($"☀️ Sabah Raporu: {victim.Name} gece vampir saldırısına uğradı!", $"☀️ Morning report: {victim.Name} was attacked by the vampires!");
            }
        }
        else
        {
            room.Log("☀️ Sabah Raporu: Bu gece kimse hayatını kaybetmedi (Doktor kurtardı veya saldırı olmadı).", "☀️ Morning report: nobody died tonight (the Doctor saved them or there was no attack).");
        }

        room.NightActions.Clear();
        if (await CheckAndFinalizeWinAsync(room)) return;

        room.Phase = "Day";
        room.DayVotes.Clear();
        room.Log($"⚖ {room.DayNumber}. Gündüz Tartışması ve Oylama başladı (60 sn).", $"⚖ Day {room.DayNumber}: discussion and voting begin (60 s).");
        await BroadcastRoomStateAsync(room);
    }

    public async Task SendChat(string roomCode, string message)
    {
        if (!TryGetActiveRoom(roomCode, out var code, out var room)) return;
        using var gate = await room.Gate.EnterAsync();

        var sender = room.Players.FirstOrDefault(p => p.ConnectionId == Context.ConnectionId);
        if (sender == null || (!sender.IsAlive && room.Phase != "Lobby")) return;

        var clean = (message ?? string.Empty).Trim();
        if (clean.Length == 0) return;
        if (clean.Length > 240) clean = clean[..240];

        await Clients.Group(code).SendAsync("ChatReceived", new
        {
            sender = sender.Name,
            text = clean,
            time = AuditLogService.ToTurkeyTime(DateTime.UtcNow).ToString("HH:mm")
        });
    }

    public async Task CastVote(string roomCode, string targetConnectionId)
    {
        if (!TryGetActiveRoom(roomCode, out _, out var room)) return;
        using var gate = await room.Gate.EnterAsync();
        if (room.Phase != "Day") return;

        var voter = room.Players.FirstOrDefault(p => p.ConnectionId == Context.ConnectionId && p.IsAlive);
        var target = room.Players.FirstOrDefault(p => p.ConnectionId == targetConnectionId && p.IsAlive);
        if (voter == null || target == null) return;

        room.DayVotes[voter.ConnectionId] = target.ConnectionId;
        room.Log($"🗳 {voter.Name}, {target.Name} için oy kullandı.", $"🗳 {voter.Name} voted for {target.Name}.");
        await BroadcastRoomStateAsync(room);
    }

    public async Task ResolveDayVote(string roomCode)
    {
        if (!TryGetActiveRoom(roomCode, out _, out var room)) return;
        using var gate = await room.Gate.EnterAsync();
        if (room.Phase != "Day") return;
        if (room.HostConnectionId != Context.ConnectionId) return;

        if (room.DayVotes.Count > 0)
        {
            var tally = room.DayVotes.Values
                .GroupBy(id => id)
                .OrderByDescending(g => g.Count())
                .ToList();
            var isTie = tally.Count > 1 && tally[0].Count() == tally[1].Count();

            var eliminated = isTie ? null : room.Players.FirstOrDefault(p => p.ConnectionId == tally[0].Key);
            if (isTie)
            {
                room.Log("⚖ Oylar eşit çıktı; bu gün kimse asılmadı.", "⚖ The vote was tied; nobody was hanged today.");
            }
            else if (eliminated != null)
            {
                eliminated.IsAlive = false;
                room.Log($"⚖ Köy oylaması sonucu {eliminated.Name} asıldı! (Gerçek Rolü: {RoleName(eliminated.RealRole).Tr})", $"⚖ The village hanged {eliminated.Name}! (Real role: {RoleName(eliminated.RealRole).En})");
            }
        }
        else
        {
            room.Log("⚖ Oylamada kimse asılmadı.", "⚖ Nobody was hanged in the vote.");
        }

        room.DayVotes.Clear();
        if (await CheckAndFinalizeWinAsync(room)) return;

        room.DayNumber++;
        room.Phase = "Night";
        room.NightActions.Clear();
        room.Log($"🌙 {room.DayNumber}. Gece çöktü! Roller aksiyonlarını seçsin.", $"🌙 Night {room.DayNumber} falls! Roles, make your choices.");
        await BroadcastRoomStateAsync(room);
    }

    private async Task<bool> CheckAndFinalizeWinAsync(VampireRoom room)
    {
        var aliveVampires = room.Players.Count(p => p.IsAlive && p.RealRole == "Vampir");
        var aliveOthers = room.Players.Count(p => p.IsAlive && p.RealRole != "Vampir");

        if (aliveVampires == 0)
        {
            room.Phase = "Ended";
            room.WinnerSide = "Köylüler";
            room.Log("🏆 KÖYLÜLER KAZANDI! Tüm vampirler etkisiz hale getirildi.", "🏆 THE VILLAGERS WIN! Every vampire is gone.");
        }
        else if (aliveVampires >= aliveOthers)
        {
            room.Phase = "Ended";
            room.WinnerSide = "Vampirler";
            room.Log("🦇 VAMPİRLER KAZANDI! Köy karanlığa teslim oldu.", "🦇 THE VAMPIRES WIN! The village has fallen to darkness.");
        }
        else
        {
            return false;
        }

        using (var scope = _scopeFactory.CreateScope())
        {
            var prof = scope.ServiceProvider.GetRequiredService<IProfileService>();
            foreach (var p in room.Players.Where(x => !string.IsNullOrWhiteSpace(x.UserId)))
            {
                var won = (room.WinnerSide == "Vampirler" && p.RealRole == "Vampir") ||
                          (room.WinnerSide == "Köylüler" && p.RealRole != "Vampir");
                await prof.RecordRoomStatAsync(p.UserId!, "vampir-koylu", won);
            }
        }

        await BroadcastRoomStateAsync(room);
        return true;
    }

    private Task BroadcastRoomStateAsync(VampireRoom room)
    {
        return Clients.Group(room.Code).SendAsync("VampireStateUpdated", new
        {
            code = room.Code,
            hostConnectionId = room.HostConnectionId,
            phase = room.Phase,
            dayNumber = room.DayNumber,
            winnerSide = room.WinnerSide,
            players = room.Players.Select(p => new
            {
                connectionId = p.ConnectionId,
                name = p.Name,
                avatarImagePath = p.AvatarImagePath,
                isReady = p.IsReady,
                isAlive = p.IsAlive,
                isConnected = p.IsConnected,
                revealedRole = room.Phase == "Ended" || !p.IsAlive ? p.RealRole : null
            }).ToList(),
            logs = room.Logs.TakeLast(12).ToList()
        });
    }
}
