namespace Nights.Services.Games;

/// <summary>
/// Herkese açık odanın listede görünen özeti. Oda kodu burada bilerek yoktur:
/// oyuncu listedeki kimlikle katılır, davet kodu yalnızca odadakilere görünür.
/// </summary>
public sealed record OpenRoom(string Id, string Host, int Players, int Max, string? Detail = null);

/// <summary>Mübareze'de rakibini bekleyen herkese açık meydan okumalar. Yalnızca bellekte durur.</summary>
public sealed class OpenChallengeBoard
{
    public sealed record Challenge(string Id, string UserId, string UserName, string GeographyMode, string? Geography, DateTime CreatedUtc)
    {
        public DateTime SeenUtc { get; set; } = CreatedUtc;
    }

    private const int MaxChallenges = 100;
    private static readonly TimeSpan HideAfter = TimeSpan.FromSeconds(45);
    private static readonly TimeSpan DropAfter = TimeSpan.FromMinutes(15);
    private readonly Dictionary<string, Challenge> _byUser = new(StringComparer.Ordinal);
    private readonly Lock _gate = new();

    public Challenge? Open(string userId, string userName, string geographyMode, string? geography)
    {
        lock (_gate)
        {
            Prune();
            if (_byUser.Count >= MaxChallenges && !_byUser.ContainsKey(userId)) return null;
            return _byUser[userId] = new Challenge(Guid.NewGuid().ToString("N"), userId, userName, geographyMode, geography, DateTime.UtcNow);
        }
    }

    public void Close(string userId)
    {
        lock (_gate) _byUser.Remove(userId);
    }

    /// <summary>Kurucunun ekranı açık kaldıkça çağrılır; çağrı kesilirse meydan okuma listeden düşer.</summary>
    public bool Touch(string userId)
    {
        lock (_gate)
        {
            Prune();
            if (!_byUser.TryGetValue(userId, out var mine)) return false;
            mine.SeenUtc = DateTime.UtcNow;
            return true;
        }
    }

    /// <summary>Meydan okumayı listeden alır; aynı anda iki kişi basarsa yalnızca ilki alır.</summary>
    public Challenge? Take(string id, string byUserId)
    {
        lock (_gate)
        {
            Prune();
            var found = _byUser.Values.FirstOrDefault(c => c.Id == id && c.UserId != byUserId && DateTime.UtcNow - c.SeenUtc < HideAfter);
            if (found != null) _byUser.Remove(found.UserId);
            return found;
        }
    }

    public IReadOnlyList<OpenRoom> List()
    {
        lock (_gate)
        {
            Prune();
            return _byUser.Values
                .Where(c => DateTime.UtcNow - c.SeenUtc < HideAfter)
                .OrderByDescending(c => c.CreatedUtc)
                .Select(c => new OpenRoom(c.Id, c.UserName, 1, 2))
                .ToList();
        }
    }

    private void Prune()
    {
        foreach (var old in _byUser.Values.Where(c => DateTime.UtcNow - c.SeenUtc > DropAfter).ToList()) _byUser.Remove(old.UserId);
    }
}
