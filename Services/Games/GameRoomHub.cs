using System.Buffers;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Channels;

namespace Nights.Services.Games;

/// <summary>
/// Gerçek zamanlı oyunlar için oyundan bağımsız odalar (şu an Minare-Mystica kullanır).
/// Kimin hangi odada olduğunu, oda sahibini ve şifreyi bilir, mesajları iletir; oyun içeriğine bakmaz.
/// Her şey bellekte durur ve kimse oynamıyorken işlemci kullanmaz. Mesaj biçimi, oyunun
/// deposundaki online/rooms.mjs ile aynıdır; biri değişirse diğeri de değişmelidir.
/// </summary>
public sealed class GameRoomHub
{
    private const string CodeChars = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
    // Sunucu eski bir laptop: 4'er kişilik dört dolu oda, güncel bir işlemcide bile bir çekirdeğin dörtte birini kullanıyor
    private const int MaxRooms = 10;
    private const int MaxPeers = 48;
    private const int MaxPeersPerIp = 20;
    private const int MaxMessageBytes = 64 * 1024;
    /// <summary>Bu kadar geride kalan oyuncuya canlı konumlar atlanır; bir sonraki zaten yenisini getirir.</summary>
    private const int SlowBytes = 64 * 1024;
    private const int MaxBacklogBytes = 1024 * 1024;
    private static readonly TimeSpan IdleWithoutRoom = TimeSpan.FromMinutes(2);

    private sealed class Peer(string ip, CancellationTokenSource stop)
    {
        public readonly string Id = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(6));
        public readonly string Ip = ip;
        public readonly CancellationTokenSource Stop = stop;
        public readonly Channel<byte[]> Outbox = Channel.CreateUnbounded<byte[]>(new() { SingleReader = true });
        public int Backlog;
        public string Game = string.Empty;
        public string Name = "Oyuncu";
        /// <summary>Üyeler odada site adlarıyla görünür; istemcinin gönderdiği ad yok sayılır.</summary>
        public bool IsMember;
        public bool Ready;
        public JsonNode? Meta;
        public Room? Room;
        public double Budget = 400;
        public long LastMs = Environment.TickCount64;
        public long WithoutRoomSinceMs = Environment.TickCount64;
    }

    private sealed class Room
    {
        public required string Code { get; init; }
        public required string Game { get; init; }
        public required string Title { get; set; }
        public required Peer Host { get; set; }
        public int Max { get; init; }
        public byte[]? Password { get; set; }
        public bool Listed { get; set; }
        public bool Playing { get; set; }
        public JsonNode? Settings { get; set; }
        public JsonNode? State { get; set; }
        public List<Peer> Members { get; } = [];
    }

    private readonly IGameRegistryService _registry;
    private readonly ILogger<GameRoomHub> _logger;
    private readonly CancellationToken _appStopping;
    /// <summary>Odalarla ilgili her değişiklik bu kilit altında yapılır; içeride hiçbir şey beklenmez.</summary>
    private readonly Lock _gate = new();
    private readonly Dictionary<string, Room> _rooms = new(StringComparer.Ordinal);
    private readonly HashSet<Peer> _peers = [];
    private readonly Dictionary<string, (int Count, long UntilMs)> _wrongPasswords = new(StringComparer.Ordinal);

    public GameRoomHub(IGameRegistryService registry, IHostApplicationLifetime lifetime, ILogger<GameRoomHub> logger)
    {
        _registry = registry;
        _logger = logger;
        _appStopping = lifetime.ApplicationStopping;
    }

    /// <summary>Oda listesi ekranı için, o an listede görünen odalar.</summary>
    public IReadOnlyList<object> List(string game)
    {
        lock (_gate)
        {
            return _rooms.Values
                .Where(r => r.Listed && string.Equals(r.Game, game, StringComparison.OrdinalIgnoreCase))
                .Select(r => (object)new
                {
                    code = r.Code,
                    title = r.Title,
                    host = r.Host.Name,
                    players = r.Members.Count,
                    max = r.Max,
                    locked = r.Password != null,
                    playing = r.Playing,
                    // Yanıt kilit dışında yazıldığı için kopyası verilir
                    settings = r.Settings?.DeepClone()
                })
                .ToList();
        }
    }

    public async Task AcceptAsync(HttpContext context)
    {
        if (!context.WebSockets.IsWebSocketRequest)
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        // Başka sitelerin ziyaretçi adına bağlantı açmasını engeller
        if (!Uri.TryCreate(context.Request.Headers.Origin, UriKind.Absolute, out var origin) ||
            !string.Equals(origin.Authority, context.Request.Host.Value, StringComparison.OrdinalIgnoreCase))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }

        using var stop = CancellationTokenSource.CreateLinkedTokenSource(_appStopping, context.RequestAborted);
        var peer = new Peer(context.Connection.RemoteIpAddress?.ToString() ?? "?", stop);
        if (context.User.Identity is { IsAuthenticated: true, Name: { Length: > 0 } userName })
        {
            var name = GameScoreService.SanitizeRegisteredUserName(userName);
            peer.Name = name.Length > 18 ? name[..18] : name;
            peer.IsMember = true;
        }
        bool accepted;
        lock (_gate)
        {
            accepted = _peers.Count < MaxPeers && _peers.Count(p => p.Ip == peer.Ip) < MaxPeersPerIp;
            if (accepted) _peers.Add(peer);
        }
        if (!accepted)
        {
            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            return;
        }

        try
        {
            using var socket = await context.WebSockets.AcceptWebSocketAsync(new WebSocketAcceptContext
            {
                // Canlı konumlar birbirine çok benzer; sıkıştırma ev bağlantısının yükünü belirgin azaltır.
                // Küçük pencere bağlantı başına belleği düşük tutar. Kanaldan gizli bilgi geçmez.
                DangerousEnableCompression = true,
                ServerMaxWindowBits = 12,
                KeepAliveInterval = TimeSpan.FromSeconds(15),
                KeepAliveTimeout = TimeSpan.FromSeconds(20)
            });
            var writer = WriteAsync(peer, socket);
            try
            {
                await ReadAsync(peer, socket);
            }
            finally
            {
                lock (_gate) Drop(peer);
                peer.Outbox.Writer.TryComplete();
                await stop.CancelAsync();
                await writer;
                socket.Abort();
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or WebSocketException or IOException)
        {
            // Kapanan sekme veya kopan bağlantı: olağan durum
        }
        finally
        {
            lock (_gate) Drop(peer);
        }
    }

    // ---------------------------------------------------------------- Bağlantı

    private async Task ReadAsync(Peer peer, WebSocket socket)
    {
        var buffer = ArrayPool<byte>.Shared.Rent(MaxMessageBytes);
        try
        {
            while (true)
            {
                var length = 0;
                ValueWebSocketReceiveResult part;
                do
                {
                    if (length >= MaxMessageBytes) return;
                    part = await socket.ReceiveAsync(buffer.AsMemory(length, MaxMessageBytes - length), peer.Stop.Token);
                    if (part.MessageType != WebSocketMessageType.Text) return;
                    length += part.Count;
                } while (!part.EndOfMessage);

                if (!Receive(peer, buffer.AsSpan(0, length))) return;
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    private static async Task WriteAsync(Peer peer, WebSocket socket)
    {
        try
        {
            await foreach (var packet in peer.Outbox.Reader.ReadAllAsync(peer.Stop.Token))
            {
                await socket.SendAsync(packet, WebSocketMessageType.Text, true, peer.Stop.Token);
                Interlocked.Add(ref peer.Backlog, -packet.Length);
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or WebSocketException or IOException or ObjectDisposedException)
        {
            Abort(peer);
        }
    }

    private static void Abort(Peer peer)
    {
        try
        {
            peer.Stop.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // zaten kapandı
        }
    }

    private static void Write(Peer peer, byte[] packet)
    {
        if (Interlocked.Add(ref peer.Backlog, packet.Length) > MaxBacklogBytes)
        {
            // İptal, okuma döngüsünü bu kilidin dışında uyandırsın
            ThreadPool.UnsafeQueueUserWorkItem(static p => Abort(p), peer, preferLocal: false);
            return;
        }
        peer.Outbox.Writer.TryWrite(packet);
    }

    private static byte[] Encode(JsonNode message) => JsonSerializer.SerializeToUtf8Bytes(message);
    private static void Tell(Peer peer, JsonNode message) => Write(peer, Encode(message));
    private static void Fail(Peer peer, string code) => Tell(peer, new JsonObject { ["t"] = "error", ["code"] = code });

    private static void ToRoom(Room room, JsonNode message, Peer? except = null)
    {
        var packet = Encode(message);
        foreach (var m in room.Members)
        {
            if (m != except) Write(m, packet);
        }
    }

    // ---------------------------------------------------------------- Mesajlar

    /// <summary>false: bağlantı kapatılmalı.</summary>
    private bool Receive(Peer peer, ReadOnlySpan<byte> raw)
    {
        // Saniyede 200 mesaj, anlık en çok 400
        var now = Environment.TickCount64;
        peer.Budget = Math.Min(400, peer.Budget + (now - peer.LastMs) / 1000.0 * 200) - 1;
        peer.LastMs = now;
        if (peer.Budget < 0) return false;
        if (raw.IsEmpty) return true;

        if (raw[0] == (byte)'!')
        {
            // Canlı konumlar için hızlı yol: içeriğe bakılmadan iletilir
            var packet = new byte[raw.Length + peer.Id.Length];
            packet[0] = (byte)'!';
            Encoding.ASCII.GetBytes(peer.Id, packet.AsSpan(1));
            raw[1..].CopyTo(packet.AsSpan(1 + peer.Id.Length));
            lock (_gate)
            {
                if (peer.Room == null) return true;
                foreach (var m in peer.Room.Members)
                {
                    if (m != peer && Volatile.Read(ref m.Backlog) < SlowBytes) Write(m, packet);
                }
            }
            return true;
        }

        JsonObject? msg;
        try
        {
            msg = JsonNode.Parse(raw) as JsonObject;
            // Yinelenen anahtar gibi bozukluklar ilk erişimde ortaya çıkar
            _ = msg?.Count;
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException)
        {
            return true;
        }
        if (msg == null) return true;

        lock (_gate)
        {
            // Bağlanıp hiçbir odaya girmeyenler yer tutmasın (oyun 2,5 saniyede bir ping gönderir)
            if (peer.Room == null && now - peer.WithoutRoomSinceMs > IdleWithoutRoom.TotalMilliseconds) return false;
            try
            {
                Handle(peer, msg);
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or JsonException)
            {
                _logger.LogDebug(ex, "[GameRoomHub] Beklenmeyen biçimde mesaj yok sayıldı.");
            }
        }
        return true;
    }

    private void Handle(Peer peer, JsonObject msg)
    {
        var type = Text(msg["t"], 16);
        if (type == "ping")
        {
            Tell(peer, new JsonObject { ["t"] = "pong", ["c"] = Limited(msg["c"], 64) });
            return;
        }
        if (type == "hello")
        {
            var game = _registry.GetBySlug(Text(msg["game"], 32))?.Slug;
            if (peer.Game.Length > 0 || game == null)
            {
                Fail(peer, "bad_request");
                return;
            }
            peer.Game = game;
            if (!peer.IsMember && Text(msg["name"], 24) is { Length: > 0 } name) peer.Name = name;
            peer.Meta = Limited(msg["meta"], 1000);
            Tell(peer, new JsonObject { ["t"] = "welcome", ["id"] = peer.Id, ["user"] = null });
            return;
        }
        if (peer.Game.Length == 0)
        {
            Fail(peer, "bad_request");
            return;
        }

        switch (type)
        {
            case "create":
                Create(peer, msg);
                return;
            case "join":
                Join(peer, msg);
                return;
            case "peek":
                if (Admit(peer, msg) is { } found) Tell(peer, new JsonObject { ["t"] = "peek", ["room"] = Describe(found) });
                return;
        }

        var room = peer.Room;
        if (room == null) return;
        switch (type)
        {
            case "leave":
                Leave(peer);
                break;
            case "me":
                if (Flag(msg["ready"]) is { } ready) peer.Ready = ready;
                if (!peer.IsMember && Text(msg["name"], 24) is { Length: > 0 } name) peer.Name = name;
                if (Limited(msg["meta"], 1000) is { } meta) peer.Meta = meta;
                Publish(room);
                break;
            case "room":
                if (room.Host == peer) Update(room, msg);
                else Fail(peer, "not_host");
                break;
            case "kick":
                if (room.Host != peer)
                {
                    Fail(peer, "not_host");
                    break;
                }
                var kicked = Member(room, msg["id"]);
                if (kicked == null || kicked == peer) break;
                Leave(kicked);
                Tell(kicked, new JsonObject { ["t"] = "kicked" });
                break;
            case "send":
                var message = new JsonObject { ["t"] = "msg", ["from"] = peer.Id, ["data"] = msg["data"]?.DeepClone() };
                if (msg["to"] == null) ToRoom(room, message, peer);
                else if (Member(room, msg["to"]) is { } target) Tell(target, message);
                break;
            case "event":
                // Gönderene de döner; böylece bütün ekranlar olayları aynı sırayla görür
                ToRoom(room, new JsonObject { ["t"] = "event", ["from"] = peer.Id, ["data"] = msg["data"]?.DeepClone() });
                break;
        }
    }

    private void Update(Room room, JsonObject msg)
    {
        if (Text(msg["title"], 32) is { Length: > 0 } title) room.Title = title;
        if (Limited(msg["settings"], 2000) is { } settings) room.Settings = settings;
        if (Flag(msg["listed"]) is { } listed) room.Listed = listed;
        if (msg.ContainsKey("password")) room.Password = Digest(Text(msg["password"], 64));
        if (Flag(msg["playing"]) is { } playing && playing != room.Playing)
        {
            room.Playing = playing;
            if (!playing) room.Members.ForEach(m => m.Ready = false);
        }
        if (Limited(msg["state"], 32000) is { } state)
        {
            room.State = state;
            ToRoom(room, new JsonObject { ["t"] = "state", ["state"] = state.DeepClone() });
        }
        Publish(room);
    }

    // ---------------------------------------------------------------- Odalar

    private void Create(Peer peer, JsonObject msg)
    {
        if (_rooms.Count >= MaxRooms)
        {
            Fail(peer, "busy");
            return;
        }
        Leave(peer);
        string code;
        do
        {
            code = RandomNumberGenerator.GetString(CodeChars, 4);
        } while (_rooms.ContainsKey(code));

        var room = new Room
        {
            Code = code,
            Game = peer.Game,
            Title = Text(msg["title"], 32) is { Length: > 0 } title ? title : peer.Name,
            Host = peer,
            Max = msg["max"] is JsonValue v && v.TryGetValue<int>(out var max) ? Math.Clamp(max, 2, 16) : 4,
            Password = Digest(Text(msg["password"], 64)),
            Listed = Flag(msg["listed"]) ?? true,
            Settings = Limited(msg["settings"], 2000)
        };
        room.Members.Add(peer);
        _rooms.Add(code, room);
        peer.Room = room;
        peer.Ready = false;
        Publish(room);
    }

    /// <summary>Oyuncunun girebileceği oda; giremiyorsa nedenini ona söyler ve null döner.</summary>
    private Room? Admit(Peer peer, JsonObject msg)
    {
        Room? Refuse(string code)
        {
            Fail(peer, code);
            return null;
        }

        if (!_rooms.TryGetValue(Text(msg["code"], 8).ToUpperInvariant(), out var room) || room.Game != peer.Game)
            return Refuse("not_found");
        if (room == peer.Room) return room;
        if (room.Password != null)
        {
            var attempt = Digest(Text(msg["password"], 64));
            if (attempt == null) return Refuse("password");
            var now = Environment.TickCount64;
            foreach (var old in _wrongPasswords.Where(w => now > w.Value.UntilMs).Select(w => w.Key).ToList())
                _wrongPasswords.Remove(old);
            var key = $"{peer.Ip} {room.Code}";
            var count = _wrongPasswords.TryGetValue(key, out var wrong) ? wrong.Count : 0;
            if (count >= 8) return Refuse("too_many");
            if (!CryptographicOperations.FixedTimeEquals(room.Password, attempt))
            {
                _wrongPasswords[key] = (count + 1, now + 5 * 60000);
                return Refuse("wrong_password");
            }
        }
        return room.Members.Count >= room.Max ? Refuse("full") : room;
    }

    private void Join(Peer peer, JsonObject msg)
    {
        var room = Admit(peer, msg);
        if (room == null || room == peer.Room) return;
        Leave(peer);
        peer.Room = room;
        peer.Ready = false;
        room.Members.Add(peer);
        Publish(room);
        if (room.State != null) Tell(peer, new JsonObject { ["t"] = "state", ["state"] = room.State.DeepClone() });
    }

    private void Leave(Peer peer)
    {
        var room = peer.Room;
        if (room == null) return;
        peer.Room = null;
        peer.WithoutRoomSinceMs = Environment.TickCount64;
        room.Members.Remove(peer);
        if (room.Members.Count == 0)
        {
            _rooms.Remove(room.Code);
            return;
        }
        if (room.Host == peer) room.Host = room.Members[0];
        ToRoom(room, new JsonObject { ["t"] = "left", ["id"] = peer.Id });
        Publish(room);
    }

    private void Drop(Peer peer)
    {
        if (_peers.Remove(peer)) Leave(peer);
    }

    private static void Publish(Room room) => ToRoom(room, new JsonObject { ["t"] = "room", ["room"] = Describe(room) });

    private static JsonObject Describe(Room room) => new()
    {
        ["code"] = room.Code,
        ["title"] = room.Title,
        ["host"] = room.Host.Id,
        ["max"] = room.Max,
        ["locked"] = room.Password != null,
        ["listed"] = room.Listed,
        ["playing"] = room.Playing,
        ["settings"] = room.Settings?.DeepClone(),
        ["members"] = new JsonArray(room.Members.Select(m => (JsonNode)new JsonObject
        {
            ["id"] = m.Id,
            ["name"] = m.Name,
            ["ready"] = m.Ready,
            ["meta"] = m.Meta?.DeepClone(),
            ["user"] = null
        }).ToArray())
    };

    // ---------------------------------------------------------------- Gelen değerler

    private static Peer? Member(Room room, JsonNode? id)
    {
        var wanted = Text(id, 32);
        return room.Members.Find(m => m.Id == wanted);
    }

    private static string Text(JsonNode? node, int max)
    {
        if (node is not JsonValue value || !value.TryGetValue<string>(out var raw)) return string.Empty;
        var clean = string.Concat(raw.Where(c => !char.IsControl(c))).Trim();
        if (clean.Length <= max) return clean;
        // Bir emojinin yarısını bırakma
        return char.IsHighSurrogate(clean[max - 1]) ? clean[..(max - 1)] : clean[..max];
    }

    private static bool? Flag(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<bool>(out var flag) ? flag : null;

    private static JsonNode? Limited(JsonNode? node, int max) =>
        node != null && node.ToJsonString().Length <= max ? node.DeepClone() : null;

    private static byte[]? Digest(string password) =>
        password.Length > 0 ? SHA256.HashData(Encoding.UTF8.GetBytes(password)) : null;
}
