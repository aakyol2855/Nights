using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Nights.Data;
using Nights.Models.Entities;

namespace Nights.Services.Implementations;

/// <summary>
/// Çerezini silip yeniden oy vereni sınırlar: bir ağdan aynı yazıya günde en çok birkaç misafir oyu sayılır.
/// Yalnızca bellekte, her gün değişen rastgele anahtarla alınmış özetler durur; adres hiçbir yere yazılmaz.
/// </summary>
public sealed class HelpfulVoteLimiter
{
    private const int MaxPerDay = 5;
    private const int MaxKeys = 50_000;
    private readonly Lock _gate = new();
    private readonly Dictionary<string, int> _counts = new(StringComparer.Ordinal);
    private byte[] _key = RandomNumberGenerator.GetBytes(32);
    private DateOnly _day;

    public bool TryTake(int articleId, string? ip)
    {
        lock (_gate)
        {
            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            if (today != _day)
            {
                _day = today;
                _counts.Clear();
                _key = RandomNumberGenerator.GetBytes(32);
            }
            var id = Convert.ToHexString(HMACSHA256.HashData(_key, Encoding.UTF8.GetBytes($"{articleId}|{ip}")));
            var count = _counts.GetValueOrDefault(id);
            if (count >= MaxPerDay || (count == 0 && _counts.Count >= MaxKeys)) return false;
            _counts[id] = count + 1;
            return true;
        }
    }
}

public sealed class HelpfulVoteService(ApplicationDbContext db, HelpfulVoteLimiter limiter)
{
    private const string Cookie = "divan_oy";

    public async Task<(int Count, bool Mine)> GetAsync(int articleId, HttpContext http, CancellationToken ct = default)
    {
        var count = await db.ArticleHelpfulVotes.CountAsync(v => v.ArticleNoteId == articleId, ct);
        var key = Key(articleId, http);
        return (count, key != null && await db.ArticleHelpfulVotes.AnyAsync(v => v.ArticleNoteId == articleId && v.VoterKey == key, ct));
    }

    /// <summary>Oyu verir ya da geri alır. Yazı yayında değilse veya sınır dolduysa null.</summary>
    public async Task<(int Count, bool Mine)?> ToggleAsync(int articleId, HttpContext http, CancellationToken ct = default)
    {
        if (!await db.ArticleNotes.AnyAsync(a => a.Id == articleId && a.IsPublished, ct)) return null;

        var userId = UserId(http);
        if (userId == null && GuestId(http) == null)
        {
            // Çerez yalnızca düğmeye basılınca oluşur
            var id = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
            http.Response.Cookies.Append(Cookie, id, new CookieOptions
            {
                HttpOnly = true, Secure = http.Request.IsHttps, SameSite = SameSiteMode.Lax, MaxAge = TimeSpan.FromDays(365), IsEssential = true
            });
            http.Items[Cookie] = id;
        }

        var key = Key(articleId, http)!;
        if (await db.ArticleHelpfulVotes.Where(v => v.ArticleNoteId == articleId && v.VoterKey == key).ExecuteDeleteAsync(ct) == 0)
        {
            if (userId == null && !limiter.TryTake(articleId, http.Connection.RemoteIpAddress?.ToString())) return null;
            db.ArticleHelpfulVotes.Add(new ArticleHelpfulVote { ArticleNoteId = articleId, UserId = userId, VoterKey = key });
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateException) { /* çift tıklama: oy zaten yazılmış */ }
        }
        return await GetAsync(articleId, http, ct);
    }

    private static string? UserId(HttpContext http)
        => http.User.Identity?.IsAuthenticated == true ? http.User.FindFirstValue(ClaimTypes.NameIdentifier) : null;

    private static string? GuestId(HttpContext http)
        => http.Items[Cookie] as string ?? (http.Request.Cookies[Cookie] is { Length: 32 } id && id.All(char.IsAsciiHexDigit) ? id : null);

    private static string? Key(int articleId, HttpContext http)
    {
        var who = UserId(http) is { } user ? "u|" + user : GuestId(http) is { } guest ? "g|" + guest : null;
        return who == null ? null : Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{articleId}|{who}")));
    }
}
