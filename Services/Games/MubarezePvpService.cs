using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Nights.Data;
using Nights.Models.Entities;
using Nights.Services.Interfaces;

namespace Nights.Services.Games;

public interface IMubarezePvpService
{
    Task<IReadOnlyList<PvpLobbyMatchSummaryDto>> GetLobbyAsync(string userId, CancellationToken ct = default);

    Task<(bool Success, string Message, PvpLobbyMatchSummaryDto? Match)> CreateChallengeAsync(
        string challengerUserId,
        string? challengerRawName,
        CreatePvpChallengeRequest request,
        CancellationToken ct = default);

    Task<(bool Success, string Message, PvpClientStateDto? State)> RespondToChallengeAsync(
        int matchId,
        string userId,
        bool accept,
        CancellationToken ct = default);

    Task<(bool Success, string Message, PvpClientStateDto? State)> JoinByCodeAsync(
        string matchCode,
        string userId,
        CancellationToken ct = default);

    Task<(bool Success, string Message)> CancelChallengeAsync(
        int matchId,
        string userId,
        CancellationToken ct = default);

    Task<(bool Success, string Message, PvpClientStateDto? State)> GetMatchStateAsync(
        int matchId,
        string userId,
        CancellationToken ct = default);

    Task<(bool Success, string Message, PvpClientStateDto? State)> SubmitMoveAsync(
        int matchId,
        string userId,
        SubmitPvpMoveRequest request,
        CancellationToken ct = default);
}

public sealed class MubarezePvpService : IMubarezePvpService
{
    private const string ScoreCacheVersionKey = "Divan.Oyunhane.CacheVersion";
    // İki oyuncu aynı anda yokladığında zaman aşımı iki kez işlenmesin, hamleler birbirini ezmesin
    private static readonly SemaphoreSlim[] MatchGates =
        Enumerable.Range(0, 32).Select(_ => new SemaphoreSlim(1, 1)).ToArray();

    private static async Task<T> InMatchAsync<T>(int matchId, Func<Task<T>> body, CancellationToken ct)
    {
        var gate = MatchGates[(matchId & int.MaxValue) % MatchGates.Length];
        await gate.WaitAsync(ct);
        try
        {
            return await body();
        }
        finally
        {
            gate.Release();
        }
    }

    private static readonly string[] Rows = ["melee", "ranged", "siege"];
    private static readonly string[] AllGeographies = ["MountainPass", "SwampMarsh", "MistyValley", "OpenSteppe"];

    private sealed record CardTemplate(
        string Id, string Img, string Row, string Role, int Power, string Ability,
        bool IsHero, int CritChance, int CritDamage, int MaxCooldown, int Count);

    private static readonly CardTemplate[] DeckTemplates =
    [
        // Piyade (Melee) - 6 kart
        new("azap_neferi", "azap-neferi.webp", "melee", "infantry", 4, "none", false, 15, 2, 0, 2),
        new("sekban_bolugu", "sekban-bolugu.webp", "melee", "infantry", 5, "none", false, 18, 2, 0, 2),
        new("yeniceri_ortasi", "yeniceri-ortasi.webp", "melee", "infantry", 7, "none", false, 22, 3, 0, 1),
        new("has_oda_muhafizi", "has-oda-muhafizi.webp", "melee", "infantry", 10, "hero", true, 25, 3, 0, 1),

        // Okçu (Ranged) - 5 kart
        new("yaya_kemankes", "yaya-kemankes.webp", "ranged", "ranged", 4, "none", false, 20, 2, 0, 2),
        new("timarli_sipahi", "timarli-sipahi.webp", "ranged", "cavalry", 6, "none", false, 24, 3, 0, 1),
        new("solak_muhafizlari", "solak-muhafizlari.webp", "ranged", "ranged", 8, "none", false, 25, 3, 0, 1),
        new("delibasi_suvarisi", "delibasi-suvarisi.webp", "ranged", "cavalry", 10, "hero", true, 28, 4, 0, 1),

        // Topçu & Kuşatma (Siege) - 4 kart (Cooldown mekanikli)
        new("lagimci_ocagi", "lagimci-ocagi.webp", "siege", "siege", 5, "none", false, 15, 2, 1, 1),
        new("humbaraci_birligi", "humbaraci-birligi.webp", "siege", "siege", 6, "none", false, 18, 2, 2, 1),
        new("balyemez_topu", "balyemez-topu.webp", "siege", "siege", 8, "none", false, 20, 3, 2, 1),
        new("sahi_topu", "sahi-topu.webp", "siege", "siege", 10, "hero", true, 25, 4, 2, 1),

        // Özel Yetenekli Kartlar - 5 kart
        new("akinci_beyi", "akinci-beyi.webp", "ranged", "cavalry", 4, "spy", false, 18, 2, 0, 1),
        new("ulak", "ulak.webp", "melee", "support", 2, "spy", false, 15, 1, 0, 1),
        new("ordu_cerrahi", "ordu-cerrahi.webp", "ranged", "support", 3, "medic", false, 15, 2, 0, 1),
        new("mehter_takimi", "mehter-takimi.webp", "special", "support", 0, "horn", false, 0, 0, 0, 2),

        // Hava Durumu - 4 kart (Toplam 24 kart)
        new("balkan_ayazi", "balkan-ayazi.webp", "weather", "support", 0, "weather_melee", false, 0, 0, 0, 1),
        new("bogaz_sisi", "bogaz-sisi.webp", "weather", "support", 0, "weather_ranged", false, 0, 0, 0, 1),
        new("saganak_yagmur", "saganak-yagmur.webp", "weather", "support", 0, "weather_siege", false, 0, 0, 0, 1),
        new("gunesli_sancak", "gunesli-sancak.webp", "weather", "support", 0, "clear_weather", false, 0, 0, 0, 1)
    ];

    private readonly ApplicationDbContext _context;
    private readonly UserManager<IdentityUser> _userManager;
    private readonly IProfileService _profileService;
    private readonly IMemoryCache _cache;
    private readonly ILogger<MubarezePvpService> _logger;

    public MubarezePvpService(
        ApplicationDbContext context,
        UserManager<IdentityUser> userManager,
        IProfileService profileService,
        IMemoryCache cache,
        ILogger<MubarezePvpService> logger)
    {
        _context = context;
        _userManager = userManager;
        _profileService = profileService;
        _cache = cache;
        _logger = logger;
    }

    public async Task<IReadOnlyList<PvpLobbyMatchSummaryDto>> GetLobbyAsync(string userId, CancellationToken ct = default)
    {
        var matches = await _context.MubarezeMatches
            .AsNoTracking()
            .Where(m => !m.IsDeleted &&
                m.Status != "Cancelled" &&
                m.Status != "Declined" &&
                (m.ChallengerUserId == userId || m.OpponentUserId == userId))
            .OrderByDescending(m => m.UpdatedAtUtc)
            .Take(12)
            .Select(m => new PvpLobbyMatchSummaryDto
            {
                MatchId = m.Id,
                MatchCode = m.MatchCode,
                ChallengerUserName = m.ChallengerUserName,
                OpponentUserName = m.OpponentUserName,
                GeographyMode = m.GeographyMode,
                CurrentGeography = m.CurrentGeography,
                Status = m.Status,
                CurrentRound = m.CurrentRound,
                IsMyTurn = m.Status == "Active" && m.CurrentTurnUserId == userId,
                IsIncomingInvite = m.Status == "Pending" && m.OpponentUserId == userId,
                IsOutgoingInvite = m.Status == "Pending" && m.ChallengerUserId == userId,
                WinnerUserName = m.WinnerUserName,
                UpdatedAtUtc = m.UpdatedAtUtc
            })
            .ToListAsync(ct);

        return matches;
    }

    public async Task<(bool Success, string Message, PvpLobbyMatchSummaryDto? Match)> CreateChallengeAsync(
        string challengerUserId,
        string? challengerRawName,
        CreatePvpChallengeRequest request,
        CancellationToken ct = default)
    {
        var targetInput = (request.OpponentUsername ?? string.Empty).Trim();
        if (targetInput.Length < 2)
        {
            return (false, "Geçerli bir rakip kullanıcı adı giriniz.", null);
        }

        // Kullanıcı adını hem tam eşleşme hem e-posta ön eki (@ öncesi) üzerinden güvenli ara (e-posta ifşa edilmez)
        var upperInput = targetInput.ToUpperInvariant();
        var opponent = await _userManager.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u =>
                u.NormalizedUserName == upperInput ||
                (u.NormalizedUserName != null && u.NormalizedUserName.StartsWith(upperInput + "@")), ct);

        if (opponent == null)
        {
            return (false, $"'{targetInput}' kullanıcı adına sahip kayıtlı bir oyuncu bulunamadı.", null);
        }

        if (opponent.Id == challengerUserId)
        {
            return (false, "Kendi kendinize meydan okuyamazsınız.", null);
        }

        // Eski sunucuyu korumak için kullanıcı başına en fazla 4 eşzamanlı aktif/bekleyen PvP maçı
        var activeCount = await _context.MubarezeMatches
            .AsNoTracking()
            .CountAsync(m => !m.IsDeleted &&
                (m.Status == "Pending" || m.Status == "Active") &&
                (m.ChallengerUserId == challengerUserId || m.OpponentUserId == challengerUserId), ct);

        if (activeCount >= 4)
        {
            return (false, "Aynı anda en fazla 4 aktif veya bekleyen PvP maçınız olabilir.", null);
        }

        var geoMode = string.Equals(request.GeographyMode, "DynamicPerRound", StringComparison.OrdinalIgnoreCase)
            ? "DynamicPerRound"
            : "FixedPerMatch";

        var initialGeo = AllGeographies.FirstOrDefault(g =>
            string.Equals(g, request.PreferredGeography, StringComparison.OrdinalIgnoreCase))
            ?? AllGeographies[Random.Shared.Next(AllGeographies.Length)];

        var challengerName = GameScoreService.SanitizeRegisteredUserName(challengerRawName);
        var opponentName = GameScoreService.SanitizeRegisteredUserName(opponent.UserName);

        var internalState = InitializeMatchState(challengerName, opponentName, initialGeo);
        var now = DateTime.UtcNow;

        var match = new MubarezeMatch
        {
            MatchCode = $"MB-{Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()}",
            ChallengerUserId = challengerUserId,
            ChallengerUserName = challengerName,
            OpponentUserId = opponent.Id,
            OpponentUserName = opponentName,
            GeographyMode = geoMode,
            CurrentGeography = initialGeo,
            Status = "Pending",
            CurrentRound = 1,
            CurrentTurnUserId = challengerUserId,
            TurnStartedAtUtc = now,
            TurnTimeoutSeconds = 30,
            StateJson = JsonSerializer.Serialize(internalState),
            StateVersion = 1,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        _context.MubarezeMatches.Add(match);
        await _context.SaveChangesAsync(ct);

        _logger.LogInformation("[MubarezePvp] Yeni PvP daveti oluşturuldu. Match={Code}, {Challenger} vs {Opponent}, Geo={Geo}/{Mode}",
            match.MatchCode, challengerName, opponentName, initialGeo, geoMode);

        return (true, $"'{opponentName}' oyuncusuna meydan okuma daveti gönderildi!", new PvpLobbyMatchSummaryDto
        {
            MatchId = match.Id,
            MatchCode = match.MatchCode,
            ChallengerUserName = match.ChallengerUserName,
            OpponentUserName = match.OpponentUserName,
            GeographyMode = match.GeographyMode,
            CurrentGeography = match.CurrentGeography,
            Status = match.Status,
            CurrentRound = match.CurrentRound,
            IsMyTurn = false,
            IsIncomingInvite = false,
            IsOutgoingInvite = true,
            UpdatedAtUtc = match.UpdatedAtUtc
        });
    }

    public async Task<(bool Success, string Message, PvpClientStateDto? State)> JoinByCodeAsync(
        string matchCode,
        string userId,
        CancellationToken ct = default)
    {
        var normalized = (matchCode ?? string.Empty).Trim().ToUpperInvariant();
        if (normalized.Length < 4)
            return (false, "Geçerli bir davet kodu giriniz.", null);

        var match = await _context.MubarezeMatches
            .FirstOrDefaultAsync(m => !m.IsDeleted && m.MatchCode == normalized, ct);

        if (match == null)
            return (false, "Bu davet koduna ait bir maç bulunamadı.", null);

        if (match.Status == "Active" && (match.ChallengerUserId == userId || match.OpponentUserId == userId))
        {
            var activeState = DeserializeState(match.StateJson);
            return (true, "Aktif maça bağlanıldı.", await BuildClientStateAsync(match, activeState, userId, ct));
        }

        if (match.Status != "Pending")
            return (false, "Bu davet kodu artık geçerli değil.", null);

        if (match.OpponentUserId != userId)
            return (false, "Bu davet kodu yalnızca davet edilen oyuncu tarafından onaylanabilir.", null);

        return await RespondToChallengeAsync(match.Id, userId, true, ct);
    }

    public async Task<(bool Success, string Message)> CancelChallengeAsync(
        int matchId,
        string userId,
        CancellationToken ct = default)
    {
        var match = await _context.MubarezeMatches
            .FirstOrDefaultAsync(m => !m.IsDeleted && m.Id == matchId, ct);

        if (match == null)
            return (false, "Davet bulunamadı.");

        if (match.ChallengerUserId != userId)
            return (false, "Yalnızca kendi gönderdiğiniz daveti iptal edebilirsiniz.");

        if (match.Status != "Pending")
            return (false, "Yalnızca beklemedeki davetler iptal edilebilir.");

        match.Status = "Cancelled";
        match.UpdatedAtUtc = DateTime.UtcNow;
        match.StateVersion++;
        await _context.SaveChangesAsync(ct);
        InvalidateMatchCache(match.Id);

        return (true, "Davet iptal edildi.");
    }

    public Task<(bool Success, string Message, PvpClientStateDto? State)> RespondToChallengeAsync(
        int matchId,
        string userId,
        bool accept,
        CancellationToken ct = default) =>
        InMatchAsync(matchId, () => RespondToChallengeCoreAsync(matchId, userId, accept, ct), ct);

    private async Task<(bool Success, string Message, PvpClientStateDto? State)> RespondToChallengeCoreAsync(
        int matchId,
        string userId,
        bool accept,
        CancellationToken ct)
    {
        var match = await _context.MubarezeMatches.FirstOrDefaultAsync(m => !m.IsDeleted && m.Id == matchId, ct);
        if (match == null)
            return (false, "Maç bulunamadı.", null);

        // IDOR koruması: yalnızca davet edilen kişi kabul/reddedebilir
        if (match.OpponentUserId != userId)
            return (false, "Bu davete yanıt verme yetkiniz yok.", null);

        if (match.Status != "Pending")
            return (false, "Bu davet artık bekleme durumunda değil.", null);

        var now = DateTime.UtcNow;
        match.Status = accept ? "Active" : "Declined";
        match.CurrentTurnUserId = match.ChallengerUserId;
        match.TurnStartedAtUtc = now;
        match.UpdatedAtUtc = now;
        match.StateVersion++;

        await _context.SaveChangesAsync(ct);
        InvalidateMatchCache(match.Id);

        var state = DeserializeState(match.StateJson);
        return (true, accept ? "Meydan okuma kabul edildi! Savaş başladı." : "Davet reddedildi.",
            await BuildClientStateAsync(match, state, userId, ct));
    }

    public async Task<(bool Success, string Message, PvpClientStateDto? State)> GetMatchStateAsync(
        int matchId,
        string userId,
        CancellationToken ct = default)
    {
        var cacheKey = GetMatchCacheKey(matchId);

        // Önce bellek içi önbellekten kontrol et; 30 sn süre dolmuşsa veritabanında timeout işle
        if (_cache.TryGetValue(cacheKey, out CachedMatchRecord? cached) && cached != null)
        {
            if (cached.Match.ChallengerUserId != userId && cached.Match.OpponentUserId != userId)
                return (false, "Bu maça erişim yetkiniz yok.", null);

            var isTimedOut = cached.Match.Status == "Active" &&
                             (DateTime.UtcNow - cached.Match.TurnStartedAtUtc).TotalSeconds >= cached.Match.TurnTimeoutSeconds;

            if (!isTimedOut)
            {
                return (true, string.Empty, await BuildClientStateAsync(cached.Match, cached.State, userId, ct));
            }
        }

        return await InMatchAsync(matchId, () => LoadMatchStateAsync(matchId, userId, ct), ct);
    }

    private async Task<(bool Success, string Message, PvpClientStateDto? State)> LoadMatchStateAsync(
        int matchId,
        string userId,
        CancellationToken ct)
    {
        var match = await _context.MubarezeMatches.FirstOrDefaultAsync(m => !m.IsDeleted && m.Id == matchId, ct);
        if (match == null)
            return (false, "Maç bulunamadı.", null);

        if (match.ChallengerUserId != userId && match.OpponentUserId != userId)
            return (false, "Bu maça erişim yetkiniz yok.", null);

        var internalState = DeserializeState(match.StateJson);
        var changed = await CheckAndApplyTurnTimeoutAsync(match, internalState, ct);
        if (changed)
        {
            await _context.SaveChangesAsync(ct);
        }

        CacheMatch(match, internalState);
        return (true, string.Empty, await BuildClientStateAsync(match, internalState, userId, ct));
    }

    public Task<(bool Success, string Message, PvpClientStateDto? State)> SubmitMoveAsync(
        int matchId,
        string userId,
        SubmitPvpMoveRequest request,
        CancellationToken ct = default) =>
        InMatchAsync(matchId, () => SubmitMoveCoreAsync(matchId, userId, request, ct), ct);

    private async Task<(bool Success, string Message, PvpClientStateDto? State)> SubmitMoveCoreAsync(
        int matchId,
        string userId,
        SubmitPvpMoveRequest request,
        CancellationToken ct)
    {
        var match = await _context.MubarezeMatches.FirstOrDefaultAsync(m => !m.IsDeleted && m.Id == matchId, ct);
        if (match == null)
            return (false, "Maç bulunamadı.", null);

        // IDOR koruması
        if (match.ChallengerUserId != userId && match.OpponentUserId != userId)
            return (false, "Bu maçta hamle yapma yetkiniz yok.", null);

        if (match.Status != "Active")
            return (false, "Bu maç aktif değil.", null);

        var state = DeserializeState(match.StateJson);

        // Önce 30 saniyelik sıra zaman aşımı olmuş mu kontrol et
        if (await CheckAndApplyTurnTimeoutAsync(match, state, ct))
        {
            await _context.SaveChangesAsync(ct);
            CacheMatch(match, state);
            if (match.Status != "Active" || match.CurrentTurnUserId != userId)
            {
                return (false, "30 saniyelik hamle süresi dolduğu için sıra karşı tarafa geçti.", await BuildClientStateAsync(match, state, userId, ct));
            }
        }

        // Çift tetiklenme / ağ gecikmesi koruması (TurnNumber / StateVersion kontrolü)
        if (request.ExpectedStateVersion.HasValue && request.ExpectedStateVersion.Value != match.StateVersion)
        {
            return (false, "Tur durumu güncellendi, güncel hamle senkronize edildi.", await BuildClientStateAsync(match, state, userId, ct));
        }

        if (match.CurrentTurnUserId != userId)
            return (false, "Şu anda hamle sırası rakibinizde.", await BuildClientStateAsync(match, state, userId, ct));

        var isChallenger = match.ChallengerUserId == userId;
        var actor = isChallenger ? state.Challenger : state.Opponent;
        var enemy = isChallenger ? state.Opponent : state.Challenger;
        var actorName = isChallenger ? match.ChallengerUserName : match.OpponentUserName;

        if (actor.Passed)
            return (false, "Bu turda zaten pas geçtiniz.", await BuildClientStateAsync(match, state, userId, ct));

        var moveType = (request.MoveType ?? "PlayCard").Trim();
        string moveSummary;
        string? movedCardId = null;

        if (string.Equals(moveType, "NizamFocus", StringComparison.OrdinalIgnoreCase))
        {
            if (actor.NizamUsedThisRound)
                return (false, "Nizam / Odaklanma bu turda zaten kullanıldı.", ProjectClientState(match, state, userId));

            actor.NizamUsedThisRound = true;
            actor.NizamActive = true;
            moveSummary = $"{actorName}: Nizam / Odaklanma aktifleştirdi (Sonraki kart garantili kritik!).";
            AppendLog(state, moveSummary);
            RecordMove(match, state, userId, actorName, "NizamFocus", null, null, moveSummary);

            // Nizam sıra tüketmez, oyuncu hemen kartını oynayabilir (süreyi tazele)
            match.StateJson = JsonSerializer.Serialize(state);
            match.UpdatedAtUtc = DateTime.UtcNow;
            match.StateVersion++;
            await _context.SaveChangesAsync(ct);
            CacheMatch(match, state);
            return (true, "Nizam aktifleştirildi! Sonraki birliğiniz garantili kritik vuracak.", ProjectClientState(match, state, userId));
        }

        if (string.Equals(moveType, "Pass", StringComparison.OrdinalIgnoreCase))
        {
            actor.Passed = true;
            moveSummary = $"{actorName} pas geçti.";
            AppendLog(state, moveSummary);
            RecordMove(match, state, userId, actorName, "Pass", null, null, moveSummary);
        }
        else if (string.Equals(moveType, "ArtilleryFire", StringComparison.OrdinalIgnoreCase))
        {
            if (request.CardUid == null)
                return (false, "Ateşlenecek topçu birliği seçilmedi.", null);

            var cannon = actor.Rows["siege"].FirstOrDefault(c => c.Uid == request.CardUid.Value && c.MaxCooldown > 0);
            if (cannon == null)
                return (false, "Seçilen topçu birliği sahada bulunamadı.", null);

            if (cannon.CooldownLeft > 0)
                return (false, $"Bu topçu henüz hazır değil (Cooldown: {cannon.CooldownLeft} tur).", null);

            var dmg = cannon.CritDamage + (actor.NizamActive ? 2 : 0);
            actor.NizamActive = false;
            var hitInfo = ApplyDamageToStrongestEnemy(enemy, dmg, match.CurrentGeography, state.Weather);
            cannon.CooldownLeft = cannon.MaxCooldown + (match.CurrentGeography == "SwampMarsh" ? 1 : 0);
            movedCardId = cannon.Id;
            moveSummary = $"{actorName} [{cannon.Id}] topçu yaylım ateşi açtı! ({hitInfo}, CD: {cannon.CooldownLeft} tur)";
            AppendLog(state, moveSummary);
            RecordMove(match, state, userId, actorName, "ArtilleryFire", movedCardId, "siege", moveSummary);
        }
        else if (string.Equals(moveType, "PlayCard", StringComparison.OrdinalIgnoreCase))
        {
            if (request.CardUid == null)
                return (false, "Oynanacak kart seçilmedi.", null);

            var cardIdx = actor.Hand.FindIndex(c => c.Uid == request.CardUid.Value);
            if (cardIdx < 0)
                return (false, "Seçilen kart elinizde bulunmuyor.", null);

            var card = actor.Hand[cardIdx];
            actor.Hand.RemoveAt(cardIdx);
            movedCardId = card.Id;
            moveSummary = ResolveCardPlay(match, state, actor, enemy, actorName, card, request.TargetRow, request.ReviveCardUid);
            AppendLog(state, moveSummary);
            RecordMove(match, state, userId, actorName, "PlayCard", movedCardId, request.TargetRow ?? card.Row, moveSummary);
        }
        else
        {
            return (false, "Geçersiz hamle türü.", null);
        }

        // Sıra geçişi, Cooldown azaltma ve Raunt/Maç çözümleme
        await AdvanceTurnOrResolveRoundAsync(match, state, isChallenger, ct);

        match.StateJson = JsonSerializer.Serialize(state);
        match.UpdatedAtUtc = DateTime.UtcNow;
        match.StateVersion++;

        await _context.SaveChangesAsync(ct);
        CacheMatch(match, state);

        return (true, moveSummary, await BuildClientStateAsync(match, state, userId, ct));
    }

    private async Task<bool> CheckAndApplyTurnTimeoutAsync(MubarezeMatch match, PvpMatchInternalState state, CancellationToken ct)
    {
        if (match.Status != "Active")
            return false;

        var elapsed = (DateTime.UtcNow - match.TurnStartedAtUtc).TotalSeconds;
        if (elapsed < match.TurnTimeoutSeconds)
            return false;

        var isChallenger = match.CurrentTurnUserId == match.ChallengerUserId;
        var timedOutSide = isChallenger ? state.Challenger : state.Opponent;
        var timedOutName = isChallenger ? match.ChallengerUserName : match.OpponentUserName;

        // Zaten pas geçmiş bir taraf için tekrar zaman aşımı üretme; doğrudan sıra/raunt ilerlet
        if (!timedOutSide.Passed)
        {
            timedOutSide.Passed = true;
            var summary = $"⏱ {timedOutName} 30 saniye içinde hamle yapmadı (Zaman Aşımı -> Otomatik Pas).";
            AppendLog(state, summary);
            RecordMove(match, state, match.CurrentTurnUserId, timedOutName, "TurnTimeout", null, null, summary);
        }

        await AdvanceTurnOrResolveRoundAsync(match, state, isChallenger, ct);

        match.StateJson = JsonSerializer.Serialize(state);
        match.UpdatedAtUtc = DateTime.UtcNow;
        match.StateVersion++;
        return true;
    }

    private string ResolveCardPlay(
        MubarezeMatch match,
        PvpMatchInternalState state,
        PvpSideState actor,
        PvpSideState enemy,
        string actorName,
        PvpCardInstance card,
        string? targetRow,
        int? reviveCardUid)
    {
        if (card.Ability == "weather_melee")
        {
            state.Weather["melee"] = true;
            actor.Graveyard.Add(card);
            return $"{actorName}: Balkan Ayazı oynadı (Piyade hattı etkilendi).";
        }
        if (card.Ability == "weather_ranged")
        {
            state.Weather["ranged"] = true;
            actor.Graveyard.Add(card);
            return $"{actorName}: Boğaz Sisi oynadı (Okçu hattı etkilendi).";
        }
        if (card.Ability == "weather_siege")
        {
            state.Weather["siege"] = true;
            actor.Graveyard.Add(card);
            return $"{actorName}: Sağanak Yağmur oynadı (Topçu hattı etkilendi).";
        }
        if (card.Ability == "clear_weather")
        {
            state.Weather["melee"] = false;
            state.Weather["ranged"] = false;
            state.Weather["siege"] = false;
            actor.Graveyard.Add(card);
            return $"{actorName}: Güneşli Sancak ile tüm hava etkilerini temizledi.";
        }
        if (card.Ability == "horn")
        {
            var row = Rows.Contains(targetRow) ? targetRow! : "melee";
            actor.Horns[row] = true;
            actor.Graveyard.Add(card);
            return $"{actorName}: Mehter Takımı ile {row} hattını 2 katına çıkardı!";
        }
        if (card.Ability == "spy")
        {
            enemy.Rows[card.Row].Add(card);
            DrawCards(actor, 2);
            return $"{actorName}: Casus [{card.Id}] oynadı ve 2 kart çekti.";
        }

        // Birlik sahaya iner
        actor.Rows[card.Row].Add(card);

        // Nizam aktifse hava etkisini bu birlik için dağıt ve kritik garantile
        var guaranteedCrit = actor.NizamActive;
        if (actor.NizamActive)
        {
            actor.NizamActive = false;
            if (state.Weather[card.Row])
            {
                state.Weather[card.Row] = false;
            }
        }

        var extraNote = string.Empty;

        // Hekim diriltme
        if (card.Ability == "medic")
        {
            var revivable = actor.Graveyard.Where(g => g.Power > 0 && !g.IsHero).ToList();
            if (revivable.Count > 0)
            {
                var picked = reviveCardUid.HasValue
                    ? revivable.FirstOrDefault(r => r.Uid == reviveCardUid.Value) ?? revivable.OrderByDescending(r => r.Power).First()
                    : revivable.OrderByDescending(r => r.Power).First();

                actor.Graveyard.Remove(picked);
                picked.DamageTaken = 0;
                actor.Rows[picked.Row].Add(picked);
                extraNote += $" + [{picked.Id}] diriltildi";
            }
        }

        // Topçu açılış salvosu & Cooldown başlatma
        if (card.MaxCooldown > 0)
        {
            card.CooldownLeft = card.MaxCooldown + (match.CurrentGeography == "SwampMarsh" ? 1 : 0);
            var hit = ApplyDamageToStrongestEnemy(enemy, card.CritDamage, match.CurrentGeography, state.Weather);
            extraNote += $" | Salvo: {hit}, CD: {card.CooldownLeft} tur";
        }
        else if (card.Power > 0)
        {
            // Kritik Vuruş kontrolü (Coğrafya etkili)
            var effCrit = GetEffectiveCritChance(card, match.CurrentGeography);
            if (guaranteedCrit || Random.Shared.Next(100) < effCrit)
            {
                var hit = ApplyDamageToStrongestEnemy(enemy, card.CritDamage, match.CurrentGeography, state.Weather);
                if (hit.StartsWith("Hedef yok"))
                {
                    card.MoraleBonus += card.CritDamage;
                    extraNote += $" | ⚡ KRİTİK MORAL (+{card.CritDamage})";
                }
                else
                {
                    extraNote += $" | ⚡ KRİTİK VURUŞ ({hit})";
                }
            }
        }

        return $"{actorName}: [{card.Id}] oynadı{extraNote}.";
    }

    private async Task AdvanceTurnOrResolveRoundAsync(
        MubarezeMatch match,
        PvpMatchInternalState state,
        bool actorWasChallenger,
        CancellationToken ct)
    {
        if (state.Challenger.Hand.Count == 0) state.Challenger.Passed = true;
        if (state.Opponent.Hand.Count == 0) state.Opponent.Passed = true;

        if (state.Challenger.Passed && state.Opponent.Passed)
        {
            await ResolveRoundAsync(match, state, ct);
            return;
        }

        var nextIsChallenger = actorWasChallenger
            ? state.Opponent.Passed
            : !state.Challenger.Passed;

        match.CurrentTurnUserId = nextIsChallenger ? match.ChallengerUserId : match.OpponentUserId;
        match.TurnStartedAtUtc = DateTime.UtcNow;

        // Sırası gelen tarafın topçu Cooldown'larını 1 tur azalt
        var nextSide = nextIsChallenger ? state.Challenger : state.Opponent;
        foreach (var cannon in nextSide.Rows["siege"])
        {
            if (cannon.CooldownLeft > 0) cannon.CooldownLeft--;
        }
    }

    private async Task ResolveRoundAsync(MubarezeMatch match, PvpMatchInternalState state, CancellationToken ct)
    {
        var chPower = GetSideTotalPower(state.Challenger, match.CurrentGeography, state.Weather);
        var opPower = GetSideTotalPower(state.Opponent, match.CurrentGeography, state.Weather);

        state.Challenger.TotalMatchPower += chPower;
        state.Opponent.TotalMatchPower += opPower;

        var nextStarterChallenger = true;
        if (chPower > opPower)
        {
            state.Opponent.Gems--;
            state.Opponent.RoundsLost++;
            nextStarterChallenger = true;
            AppendLog(state, $"✦ {match.CurrentRound}. Tur: {match.ChallengerUserName} kazandı ({chPower} - {opPower})!");
        }
        else if (opPower > chPower)
        {
            state.Challenger.Gems--;
            state.Challenger.RoundsLost++;
            nextStarterChallenger = false;
            AppendLog(state, $"✦ {match.CurrentRound}. Tur: {match.OpponentUserName} kazandı ({opPower} - {chPower})!");
        }
        else
        {
            state.Challenger.Gems--;
            state.Opponent.Gems--;
            state.Challenger.RoundsLost++;
            state.Opponent.RoundsLost++;
            AppendLog(state, $"⚖ {match.CurrentRound}. Tur Berabere ({chPower} - {opPower}).");
        }

        // Maç bitti mi?
        if (state.Challenger.Gems <= 0 || state.Opponent.Gems <= 0)
        {
            match.Status = "Completed";
            match.CompletedAtUtc = DateTime.UtcNow;

            if (state.Opponent.Gems <= 0 && state.Challenger.Gems > 0)
            {
                match.WinnerUserId = match.ChallengerUserId;
                match.WinnerUserName = match.ChallengerUserName;
                await RecordPvpWinnerScoreAsync(match.ChallengerUserId, match.ChallengerUserName, state.Challenger, ct);
            }
            else if (state.Challenger.Gems <= 0 && state.Opponent.Gems > 0)
            {
                match.WinnerUserId = match.OpponentUserId;
                match.WinnerUserName = match.OpponentUserName;
                await RecordPvpWinnerScoreAsync(match.OpponentUserId, match.OpponentUserName, state.Opponent, ct);
            }
            else
            {
                match.WinnerUserId = null;
                match.WinnerUserName = null;
            }
            return;
        }

        // Yeni Raunt Hazırlığı
        foreach (var r in Rows)
        {
            state.Challenger.Graveyard.AddRange(state.Challenger.Rows[r]);
            state.Opponent.Graveyard.AddRange(state.Opponent.Rows[r]);
            state.Challenger.Rows[r].Clear();
            state.Opponent.Rows[r].Clear();
            state.Challenger.Horns[r] = false;
            state.Opponent.Horns[r] = false;
        }

        state.Weather["melee"] = false;
        state.Weather["ranged"] = false;
        state.Weather["siege"] = false;
        // Temiz Raunt Başlangıcı: Yalnızca eli boş olan taraf pas sayılır; aksi halde iki taraf da aktif başlar
        state.Challenger.Passed = state.Challenger.Hand.Count == 0;
        state.Opponent.Passed = state.Opponent.Hand.Count == 0;
        state.Challenger.NizamUsedThisRound = false;
        state.Challenger.NizamActive = false;
        state.Opponent.NizamUsedThisRound = false;
        state.Opponent.NizamActive = false;

        match.CurrentRound++;

        // DynamicPerRound ise yeni coğrafyaya geç
        if (match.GeographyMode == "DynamicPerRound")
        {
            var others = AllGeographies.Where(g => g != match.CurrentGeography).ToArray();
            match.CurrentGeography = others[Random.Shared.Next(others.Length)];
            AppendLog(state, $"🗺 {match.CurrentRound}. Tur Meydan Coğrafyası değişti: {match.CurrentGeography}");
        }

        // Başlayan tarafın eli boşsa sırayı otomatik olarak kartı olan tarafa devret
        var starterIsChallenger = nextStarterChallenger;
        if (starterIsChallenger && state.Challenger.Passed && !state.Opponent.Passed)
            starterIsChallenger = false;
        else if (!starterIsChallenger && state.Opponent.Passed && !state.Challenger.Passed)
            starterIsChallenger = true;

        match.CurrentTurnUserId = starterIsChallenger ? match.ChallengerUserId : match.OpponentUserId;
        match.TurnStartedAtUtc = DateTime.UtcNow;

        if (state.Challenger.Passed && state.Opponent.Passed)
        {
            await ResolveRoundAsync(match, state, ct);
        }
    }

    private async Task RecordPvpWinnerScoreAsync(string winnerUserId, string winnerName, PvpSideState winnerSide, CancellationToken ct)
    {
        var score = Math.Max(1500, 1800 + (winnerSide.RoundsLost == 0 ? 450 : 0) + Math.Min(400, winnerSide.TotalMatchPower * 3));
        var existing = await _context.GameScores
            .FirstOrDefaultAsync(g => !g.IsDeleted && g.UserId == winnerUserId && g.GameSlug == "mubareze" && g.Difficulty == "grandmaster", ct);

        if (existing == null)
        {
            _context.GameScores.Add(new GameScore
            {
                GameSlug = "mubareze",
                Difficulty = "grandmaster",
                UserId = winnerUserId,
                PlayerDisplayName = winnerName,
                Score = score,
                DurationSeconds = 120,
                Mistakes = Math.Min(1, winnerSide.RoundsLost),
                AchievedAtUtc = DateTime.UtcNow
            });
            BumpScoreCacheVersion();
        }
        else if (score > existing.Score)
        {
            existing.Score = score;
            existing.Mistakes = Math.Min(1, winnerSide.RoundsLost);
            existing.AchievedAtUtc = DateTime.UtcNow;
            BumpScoreCacheVersion();
        }
    }

    private static string ApplyDamageToStrongestEnemy(PvpSideState enemy, int dmg, string geography, Dictionary<string, bool> weather)
    {
        PvpCardInstance? target = null;
        int bestPower = 0;

        foreach (var r in Rows)
        {
            foreach (var c in enemy.Rows[r])
            {
                if (c.IsHero || c.Power <= 0) continue;
                var eff = GetEffectiveCardPower(c, enemy, r, geography, weather);
                if (eff > bestPower)
                {
                    bestPower = eff;
                    target = c;
                }
            }
        }

        if (target == null)
            return "Hedef yok";

        target.DamageTaken += dmg;
        return $"[{target.Id}] -{dmg} hasar";
    }

    private static int GetGeographyPowerMod(PvpCardInstance card, string geography)
    {
        if (card.Power <= 0) return 0;
        return geography switch
        {
            "MountainPass" => card.Role == "cavalry" ? -2 : (card.Role is "infantry" or "ranged" ? 1 : 0),
            "SwampMarsh" => card.Role is "siege" or "cavalry" ? -2 : (card.Role is "infantry" or "support" ? 1 : 0),
            "MistyValley" => card.Role == "ranged" ? -2 : (card.Role is "infantry" or "support" ? 1 : 0),
            "OpenSteppe" => card.Role == "cavalry" ? 2 : (card.Role == "siege" ? 1 : 0),
            _ => 0
        };
    }

    private static int GetEffectiveCritChance(PvpCardInstance card, string geography)
    {
        var mod = geography switch
        {
            "MountainPass" => card.Role == "cavalry" ? -10 : (card.Role is "infantry" or "ranged" ? 5 : 0),
            "SwampMarsh" => card.Role is "siege" or "cavalry" ? -8 : 5,
            "MistyValley" => card.Role == "ranged" ? -12 : 8,
            "OpenSteppe" => card.Role == "cavalry" ? 12 : (card.Role == "siege" ? 8 : 0),
            _ => 0
        };
        return Math.Clamp(card.CritChance + mod, 5, 85);
    }

    private static int GetEffectiveCardPower(PvpCardInstance card, PvpSideState side, string row, string geography, Dictionary<string, bool> weather)
    {
        if (card.Power <= 0) return 0;
        if (card.IsHero) return Math.Max(1, card.Power + card.MoraleBonus);

        var p = weather.GetValueOrDefault(row) ? 1 : card.Power;
        p += GetGeographyPowerMod(card, geography);
        p += card.MoraleBonus - card.DamageTaken;
        p = Math.Max(1, p);
        if (side.Horns.GetValueOrDefault(row)) p *= 2;
        return p;
    }

    private static int GetSideTotalPower(PvpSideState side, string geography, Dictionary<string, bool> weather)
    {
        var total = 0;
        foreach (var r in Rows)
        {
            foreach (var c in side.Rows[r])
            {
                total += GetEffectiveCardPower(c, side, r, geography, weather);
            }
        }
        return total;
    }

    private static PvpMatchInternalState InitializeMatchState(string challengerName, string opponentName, string initialGeo)
    {
        var uid = 1;
        var chDeck = BuildShuffledDeck(ref uid);
        var opDeck = BuildShuffledDeck(ref uid);

        var ch = new PvpSideState { Deck = chDeck };
        var op = new PvpSideState { Deck = opDeck };
        DrawCards(ch, 10);
        DrawCards(op, 10);

        return new PvpMatchInternalState
        {
            Challenger = ch,
            Opponent = op,
            BattleLog = [$"⚔ {challengerName} vs {opponentName} — Meydan: {initialGeo}"]
        };
    }

    private static List<PvpCardInstance> BuildShuffledDeck(ref int uid)
    {
        var list = new List<PvpCardInstance>(24);
        foreach (var t in DeckTemplates)
        {
            for (var i = 0; i < t.Count; i++)
            {
                list.Add(new PvpCardInstance
                {
                    Uid = uid++,
                    Id = t.Id,
                    Img = t.Img,
                    Row = t.Row,
                    Role = t.Role,
                    Power = t.Power,
                    Ability = t.Ability,
                    IsHero = t.IsHero,
                    CritChance = t.CritChance,
                    CritDamage = t.CritDamage,
                    MaxCooldown = t.MaxCooldown,
                    CooldownLeft = 0
                });
            }
        }

        for (var i = list.Count - 1; i > 0; i--)
        {
            var j = Random.Shared.Next(i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
        return list;
    }

    private static void DrawCards(PvpSideState side, int count)
    {
        for (var i = 0; i < count && side.Deck.Count > 0; i++)
        {
            var last = side.Deck[^1];
            side.Deck.RemoveAt(side.Deck.Count - 1);
            side.Hand.Add(last);
        }
    }

    private static void AppendLog(PvpMatchInternalState state, string msg)
    {
        state.BattleLog.Insert(0, msg);
        if (state.BattleLog.Count > 12)
        {
            state.BattleLog.RemoveAt(state.BattleLog.Count - 1);
        }
    }

    private void RecordMove(MubarezeMatch match, PvpMatchInternalState state, string actorUserId, string actorName,
        string moveType, string? cardId, string? targetRow, string summary)
    {
        state.MoveCounter++;
        _context.MubarezeMatchMoves.Add(new MubarezeMatchMove
        {
            MatchId = match.Id,
            MoveNumber = state.MoveCounter,
            RoundNumber = match.CurrentRound,
            ActorUserId = actorUserId,
            ActorUserName = actorName,
            MoveType = moveType,
            CardId = cardId,
            TargetRow = targetRow,
            Summary = summary.Length > 300 ? summary[..300] : summary,
            CreatedAtUtc = DateTime.UtcNow
        });
    }

    private async Task<PvpClientStateDto> BuildClientStateAsync(MubarezeMatch match, PvpMatchInternalState state, string viewerUserId, CancellationToken ct)
    {
        var dto = ProjectClientState(match, state, viewerUserId);
        var isChallenger = match.ChallengerUserId == viewerUserId;
        var myUserId = isChallenger ? match.ChallengerUserId : match.OpponentUserId;
        var oppUserId = isChallenger ? match.OpponentUserId : match.ChallengerUserId;

        if (!string.IsNullOrWhiteSpace(myUserId))
        {
            var myKey = await _profileService.GetUserAvatarKeyAsync(myUserId, ct);
            dto.MyAvatarImagePath = _profileService.GetAvatarInfo(myKey).ImagePath;
        }
        if (!string.IsNullOrWhiteSpace(oppUserId))
        {
            var oppKey = await _profileService.GetUserAvatarKeyAsync(oppUserId, ct);
            dto.OpponentAvatarImagePath = _profileService.GetAvatarInfo(oppKey).ImagePath;
        }

        return dto;
    }

    private static PvpClientStateDto ProjectClientState(MubarezeMatch match, PvpMatchInternalState state, string viewerUserId)
    {
        var isChallenger = match.ChallengerUserId == viewerUserId;
        var me = isChallenger ? state.Challenger : state.Opponent;
        var opp = isChallenger ? state.Opponent : state.Challenger;

        var remaining = match.Status == "Active"
            ? Math.Max(0, match.TurnTimeoutSeconds - (int)Math.Floor((DateTime.UtcNow - match.TurnStartedAtUtc).TotalSeconds))
            : 0;

        bool? didIWin = null;
        var isDraw = false;
        if (match.Status == "Completed")
        {
            if (string.IsNullOrEmpty(match.WinnerUserId))
            {
                isDraw = true;
            }
            else
            {
                didIWin = match.WinnerUserId == viewerUserId;
            }
        }

        return new PvpClientStateDto
        {
            MatchId = match.Id,
            MatchCode = match.MatchCode,
            Status = match.Status,
            GeographyMode = match.GeographyMode,
            CurrentGeography = match.CurrentGeography,
            CurrentRound = match.CurrentRound,
            StateVersion = match.StateVersion,
            IsMyTurn = match.Status == "Active" && match.CurrentTurnUserId == viewerUserId,
            TurnRemainingSeconds = remaining,
            TurnTimeoutSeconds = match.TurnTimeoutSeconds,
            MyUserName = isChallenger ? match.ChallengerUserName : match.OpponentUserName,
            OpponentUserName = isChallenger ? match.OpponentUserName : match.ChallengerUserName,
            WinnerUserName = match.WinnerUserName,
            DidIWin = didIWin,
            IsDraw = isDraw,
            Weather = state.Weather,
            BattleLog = state.BattleLog,
            MyHand = me.Hand,
            MyGraveyard = me.Graveyard,
            MyDeckCount = me.Deck.Count,
            MyRows = me.Rows,
            MyHorns = me.Horns,
            MyGems = me.Gems,
            MyPassed = me.Passed,
            MyNizamUsedThisRound = me.NizamUsedThisRound,
            MyNizamActive = me.NizamActive,
            OpponentHandCount = opp.Hand.Count,
            OpponentDeckCount = opp.Deck.Count,
            OpponentGraveyardCount = opp.Graveyard.Count,
            OpponentRows = opp.Rows,
            OpponentHorns = opp.Horns,
            OpponentGems = opp.Gems,
            OpponentPassed = opp.Passed,
            OpponentNizamActive = opp.NizamActive
        };
    }

    private static PvpMatchInternalState DeserializeState(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<PvpMatchInternalState>(json) ?? new PvpMatchInternalState();
        }
        catch
        {
            return new PvpMatchInternalState();
        }
    }

    private sealed record CachedMatchRecord(MubarezeMatch Match, PvpMatchInternalState State);

    private static string GetMatchCacheKey(int matchId) => $"Divan.MubarezePvp.Match.{matchId}";

    private void CacheMatch(MubarezeMatch match, PvpMatchInternalState state)
    {
        _cache.Set(GetMatchCacheKey(match.Id), new CachedMatchRecord(match, state), TimeSpan.FromMinutes(10));
    }

    private void InvalidateMatchCache(int matchId) => _cache.Remove(GetMatchCacheKey(matchId));

    private void BumpScoreCacheVersion()
    {
        var cur = _cache.TryGetValue(ScoreCacheVersionKey, out int ver) ? ver : 1;
        _cache.Set(ScoreCacheVersionKey, cur + 1, new MemoryCacheEntryOptions { Priority = CacheItemPriority.NeverRemove });
    }
}
