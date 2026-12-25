using System.Security.Claims;

namespace Nights.Services.Interfaces;

public sealed record SearchHit(string Title, string Snippet, string Url, DateTime? DateUtc);

public sealed record SearchGroup(string Key, IReadOnlyList<SearchHit> Hits);

public interface ISearchService
{
    /// <summary>Yazı, not, proje, hatıra ve oyunlarda arar; yalnızca kullanıcının zaten görebildiği kayıtları döndürür.</summary>
    Task<IReadOnlyList<SearchGroup>> SearchAsync(string query, ClaimsPrincipal user, CancellationToken ct = default);
}
