using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Nights.Data;
using Nights.Models.Entities;
using Nights.Security;
using Nights.Services.Games;
using Nights.Services.Interfaces;

namespace Nights.Services.Implementations;

public sealed class SearchService(ApplicationDbContext db, IGameRegistryService games) : ISearchService
{
    private const int PerGroup = 8;

    public async Task<IReadOnlyList<SearchGroup>> SearchAsync(string query, ClaimsPrincipal user, CancellationToken ct = default)
    {
        var q = query.Trim();
        var signedIn = user.Identity?.IsAuthenticated == true;
        bool CanSee(string permission) => !signedIn || Permissions.HasPermission(user, permission);

        var groups = new List<SearchGroup>();
        void Add(string key, IEnumerable<SearchHit> hits)
        {
            var list = hits.ToList();
            if (list.Count > 0) groups.Add(new SearchGroup(key, list));
        }

        if (CanSee(Permissions.Sohbetler.Show))
        {
            var articles = await db.ArticleNotes.AsNoTracking()
                .Where(a => a.IsPublished && (a.Title.Contains(q) || a.Summary.Contains(q) || a.ContentMarkdown.Contains(q)))
                .OrderByDescending(a => a.Title.Contains(q)).ThenByDescending(a => a.CreatedAtUtc)
                .Take(PerGroup)
                .Select(a => new { a.Title, a.Summary, a.ContentMarkdown, a.Slug, a.CreatedAtUtc })
                .ToListAsync(ct);
            Add("articles", articles.Select(a => new SearchHit(
                a.Title, Snippet(q, a.Summary, a.ContentMarkdown), $"/yazilar/{a.Slug}", a.CreatedAtUtc)));
        }

        var canReadPrivateNotes = Permissions.HasPermission(user, Permissions.Notlar.Read);
        var notes = await db.Notes.AsNoTracking()
            .Where(n => (canReadPrivateNotes || n.Visibility == NoteVisibility.Public) && (n.Title.Contains(q) || n.Content.Contains(q)))
            .OrderByDescending(n => n.Title.Contains(q)).ThenByDescending(n => n.CreatedAt)
            .Take(PerGroup)
            .Select(n => new { n.Id, n.Title, n.Content, n.CreatedAt })
            .ToListAsync(ct);
        Add("notes", notes.Select(n => new SearchHit(n.Title, Snippet(q, n.Content), $"/Notes/Detail/{n.Id}", n.CreatedAt)));

        if (CanSee(Permissions.Projeler.Show))
        {
            var projects = await db.Projects.AsNoTracking()
                .Where(p => p.IsActive && (p.Title.Contains(q) || p.Summary.Contains(q) || p.TechStack.Contains(q) || p.Description.Contains(q)))
                .OrderByDescending(p => p.Title.Contains(q)).ThenBy(p => p.DisplayOrder)
                .Take(PerGroup)
                .Select(p => new { p.Id, p.Title, p.Summary, p.Description })
                .ToListAsync(ct);
            Add("projects", projects.Select(p => new SearchHit(p.Title, Snippet(q, p.Summary, p.Description), $"/Projects/Detail/{p.Id}", null)));
        }

        if (CanSee(Permissions.Hatiralar.Show))
        {
            var memories = await db.Memories.AsNoTracking()
                .Where(m => m.IsApproved && ((m.Title != null && m.Title.Contains(q)) || m.Description.Contains(q) || (m.Location != null && m.Location.Contains(q))))
                .OrderByDescending(m => m.MemoryDate ?? m.CreatedAt)
                .Take(PerGroup)
                .Select(m => new { m.Title, m.Description, m.Location, Date = m.MemoryDate ?? m.CreatedAt })
                .ToListAsync(ct);
            Add("memories", memories.Select(m => new SearchHit(
                m.Title ?? m.Location ?? "Hatıra", Snippet(q, m.Description), $"/Memories?q={Uri.EscapeDataString(q)}", m.Date)));
        }

        if (CanSee(Permissions.Oyunhane.Play))
        {
            Add("games", games.GetActiveGames()
                .Where(g => g.Title.Contains(q, StringComparison.CurrentCultureIgnoreCase) || g.Description.Contains(q, StringComparison.CurrentCultureIgnoreCase))
                .Take(PerGroup)
                .Select(g => new SearchHit(g.Title, Snippet(q, g.Description), $"/Oyunhane/Play/{g.Slug}", null)));
        }

        return groups;
    }

    /// <summary>Aranan sözcüğün geçtiği yerin çevresini, Markdown işaretlerinden arındırarak verir.</summary>
    private static string Snippet(string q, params string?[] sources)
    {
        const int length = 170;
        var texts = sources.Select(s => string.Join(' ', (s ?? string.Empty)
                .Replace("#", "").Replace("*", "").Replace("`", "").Replace(">", "")
                .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)))
            .Where(s => s.Length > 0)
            .ToList();
        if (texts.Count == 0) return string.Empty;

        var text = texts.FirstOrDefault(t => t.Contains(q, StringComparison.CurrentCultureIgnoreCase)) ?? texts[0];
        var at = Math.Max(0, text.IndexOf(q, StringComparison.CurrentCultureIgnoreCase));
        var start = Math.Max(0, at - 60);
        if (start > 0) start = text.IndexOf(' ', start) + 1;
        var end = Math.Min(text.Length, start + length);
        return (start > 0 ? "…" : "") + text[start..end].Trim() + (end < text.Length ? "…" : "");
    }
}
