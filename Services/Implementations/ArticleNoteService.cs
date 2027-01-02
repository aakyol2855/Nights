using System.Globalization;
using System.Text.RegularExpressions;
using Markdig;
using Microsoft.EntityFrameworkCore;
using Nights.Data;
using Nights.Infrastructure;
using Nights.Models.Entities;
using Nights.Services.Interfaces;

namespace Nights.Services.Implementations;

public sealed partial class ArticleNoteService : IArticleNoteService
{
    private readonly ApplicationDbContext _context;
    private readonly IImageService _imageService;
    private readonly IAuditLogService _auditLogService;
    private static readonly MarkdownPipeline SafePipeline = new MarkdownPipelineBuilder()
        .DisableHtml()
        .UseAdvancedExtensions()
        .Build();

    [GeneratedRegex(@"[^a-z0-9\-]")]
    private static partial Regex NonSlugRegex();

    [GeneratedRegex(@"-{2,}")]
    private static partial Regex MultiDashRegex();

    public ArticleNoteService(
        ApplicationDbContext context,
        IImageService imageService,
        IAuditLogService auditLogService)
    {
        _context = context;
        _imageService = imageService;
        _auditLogService = auditLogService;
    }

    public async Task<ArticleListing> GetListingAsync(string? category, string? tag, string? q, string? sort, CancellationToken ct = default)
    {
        var query = _context.ArticleNotes.AsNoTracking().Where(a => a.IsPublished);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            query = query.Where(a =>
                a.Title.Contains(term) ||
                a.Summary.Contains(term) ||
                a.ContentMarkdown.Contains(term) ||
                a.Category.Contains(term) ||
                (a.Tags != null && a.Tags.Contains(term)) ||
                (a.SourceAuthorOrReference != null && a.SourceAuthorOrReference.Contains(term)));
        }

        var all = (await query.ToListAsync(ct))
            .Select(a => (Article: a, Categories: ArticleLabels.Categories(a.Category), Tags: ArticleLabels.Tags(a.Tags))).ToList();

        // Eski bağlantılardaki "Tefekkür & Toplum" iki kategori demektir
        var wanted = ArticleLabels.Categories(category);
        var inCategory = all.Where(x => wanted.All(w => ArticleLabels.Has(x.Categories, w))).ToList();
        var wantedTag = ArticleLabels.Tags(tag).FirstOrDefault();
        var found = inCategory.Where(x => wantedTag == null || ArticleLabels.Has(x.Tags, wantedTag)).Select(x => x.Article).ToList();

        var categories = Count(all.SelectMany(x => x.Categories));
        var tags = Count(inCategory.SelectMany(x => x.Tags));
        sort = sort is "eski" or "faydali" or "kisa" or "ad" ? sort : "yeni";
        var newest = found.OrderByDescending(a => a.CreatedAtUtc);
        found = sort switch
        {
            "eski" => found.OrderBy(a => a.CreatedAtUtc).ToList(),
            "kisa" => newest.OrderBy(a => EstimateReadingMinutes(a.ContentMarkdown)).ToList(),
            "ad" => found.OrderBy(a => a.Title, StringComparer.Create(CultureInfo.GetCultureInfo("tr-TR"), ignoreCase: true)).ToList(),
            "faydali" => await ByVotesAsync(newest, ct),
            _ => newest.ToList()
        };
        return new ArticleListing(found, all.Count, categories, tags,
            wanted.Count == 0 ? null : string.Join(", ", wanted.Select(w => Known(categories, w))),
            wantedTag == null ? null : Known(tags, wantedTag), sort);
    }

    private async Task<List<ArticleNote>> ByVotesAsync(IEnumerable<ArticleNote> articles, CancellationToken ct)
    {
        var votes = await _context.ArticleHelpfulVotes.GroupBy(v => v.ArticleNoteId)
            .Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        return articles.OrderByDescending(a => votes.GetValueOrDefault(a.Id)).ToList();
    }

    private static string Known(List<LabelCount> labels, string name) =>
        labels.FirstOrDefault(l => ArticleLabels.Key(l.Name) == ArticleLabels.Key(name))?.Name ?? name;

    /// <summary>En çok kullanılan başta; iki yazılış eşitse Türkçe harfli olan gösterilir.</summary>
    private static List<LabelCount> Count(IEnumerable<string> labels) => labels.GroupBy(ArticleLabels.Key)
        .Select(g => new LabelCount(g.GroupBy(x => x).OrderByDescending(x => x.Count()).ThenByDescending(x => x.Key.Count(c => c > 127)).First().Key, g.Count()))
        .OrderByDescending(l => l.Count).ThenBy(l => l.Name, StringComparer.Create(CultureInfo.GetCultureInfo("tr-TR"), ignoreCase: true)).ToList();

    public Task<ArticleNote?> GetPublishedBySlugAsync(string slug, bool includeDrafts = false, CancellationToken ct = default)
    {
        var clean = (slug ?? string.Empty).Trim().ToLowerInvariant();
        return _context.ArticleNotes.AsNoTracking()
            .FirstOrDefaultAsync(a => (a.IsPublished || includeDrafts) && a.Slug == clean, ct);
    }

    public Task<List<ArticleNote>> GetLatestAsync(int count, CancellationToken ct = default)
        => _context.ArticleNotes.AsNoTracking()
            .Where(a => a.IsPublished)
            .OrderByDescending(a => a.CreatedAtUtc)
            .Take(count)
            .ToListAsync(ct);

    public async Task<List<ArticleNote>> GetRelatedAsync(ArticleNote article, int count, CancellationToken ct = default)
    {
        var categories = ArticleLabels.Categories(article.Category);
        var tags = ArticleLabels.Tags(article.Tags);
        var others = await _context.ArticleNotes.AsNoTracking().Where(a => a.IsPublished && a.Id != article.Id)
            .Select(a => new { a.Id, a.Category, a.Tags, a.CreatedAtUtc }).ToListAsync(ct);
        // Ortak kategorisi ve hashtagi en çok olanlar
        var ids = others.OrderByDescending(a => 2 * ArticleLabels.Categories(a.Category).Count(c => ArticleLabels.Has(categories, c))
                + ArticleLabels.Tags(a.Tags).Count(t => ArticleLabels.Has(tags, t)))
            .ThenByDescending(a => a.CreatedAtUtc).Take(count).Select(a => a.Id).ToList();
        return (await _context.ArticleNotes.AsNoTracking().Where(a => ids.Contains(a.Id)).ToListAsync(ct)).OrderBy(a => ids.IndexOf(a.Id)).ToList();
    }

    public async Task<ArticleNote?> GetDailyFeaturedAsync(CancellationToken ct = default)
    {
        var published = _context.ArticleNotes.AsNoTracking().Where(a => a.IsPublished);
        var count = await published.CountAsync(ct);
        if (count == 0) return null;
        var seed = DateTime.UtcNow.DayOfYear + DateTime.UtcNow.Year * 366;
        return await published.OrderBy(a => a.Id).Skip(seed % count).FirstOrDefaultAsync(ct);
    }

    public string RenderSafeMarkdownHtml(string markdown)
        => Markdown.ToHtml(markdown ?? string.Empty, SafePipeline);

    public int EstimateReadingMinutes(string markdown)
    {
        if (string.IsNullOrWhiteSpace(markdown)) return 1;
        var words = markdown.Split([' ', '\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries).Length;
        return Math.Max(1, (int)Math.Ceiling(words / 200.0));
    }

    public Task<List<ArticleNote>> GetAllForAdminAsync(CancellationToken ct = default)
        => _context.ArticleNotes.AsNoTracking().OrderByDescending(a => a.CreatedAtUtc).ToListAsync(ct);

    public Task<ArticleNote?> GetByIdForAdminAsync(int id, CancellationToken ct = default)
        => _context.ArticleNotes.FirstOrDefaultAsync(a => a.Id == id, ct);

    public async Task<(bool Success, string Message, ArticleNote? Article)> CreateAsync(
        string title, string? categories, string? tags, string summary, string contentMarkdown,
        string? sourceAuthor, IFormFile? scanImage, bool isPublished, string performedBy, CancellationToken ct = default)
    {
        var cleanTitle = (title ?? string.Empty).Trim();
        var cleanContent = (contentMarkdown ?? string.Empty).Trim();
        if (cleanTitle.Length < 2 || cleanContent.Length < 5)
            return (false, "Başlık ve yazı içeriği zorunludur.", null);

        var baseSlug = GenerateSlug(cleanTitle);
        var slug = baseSlug;
        var suffix = 2;
        while (await _context.ArticleNotes.IgnoreQueryFilters().AnyAsync(a => a.Slug == slug, ct))
        {
            slug = $"{baseSlug}-{suffix++}";
        }

        string? scanFileName = null;
        if (scanImage != null && scanImage.Length > 0)
        {
            scanFileName = await _imageService.ProcessAndSaveAsync(scanImage, saveToApproved: true);
        }

        var cleanSummary = string.IsNullOrWhiteSpace(summary)
            ? (cleanContent.Length > 180 ? cleanContent[..177] + "..." : cleanContent)
            : summary.Trim();

        var (storedCategories, storedTags) = await CleanLabelsAsync(categories, tags, ct);
        var article = new ArticleNote
        {
            Title = cleanTitle[..Math.Min(cleanTitle.Length, 180)],
            Slug = slug[..Math.Min(slug.Length, 200)],
            Category = storedCategories,
            Tags = storedTags,
            Summary = cleanSummary[..Math.Min(cleanSummary.Length, 400)],
            ContentMarkdown = cleanContent,
            SourceAuthorOrReference = string.IsNullOrWhiteSpace(sourceAuthor) ? null : sourceAuthor.Trim()[..Math.Min(sourceAuthor.Trim().Length, 150)],
            OptionalScanImagePath = scanFileName,
            IsPublished = isPublished,
            CreatedAtUtc = DateTime.UtcNow
        };

        _context.ArticleNotes.Add(article);
        await _context.SaveChangesAsync(ct);

        await _auditLogService.LogAsync("ArticleCreated", $"Yeni yazı eklendi: '{article.Title}' (/yazilar/{article.Slug}).", "ArticleNote", article.Id.ToString(), "Information", performedBy, component: "ArticleNoteService", ct: ct);
        return (true, "Yazı başarıyla kaydedildi.", article);
    }

    public async Task<(bool Success, string Message)> UpdateAsync(
        int id, string title, string? categories, string? tags, string summary, string contentMarkdown,
        string? sourceAuthor, IFormFile? scanImage, bool isPublished, string performedBy, CancellationToken ct = default)
    {
        var article = await _context.ArticleNotes.FindAsync([id], ct);
        if (article == null) return (false, "Yazı bulunamadı.");

        var cleanTitle = (title ?? string.Empty).Trim();
        var cleanContent = (contentMarkdown ?? string.Empty).Trim();
        if (cleanTitle.Length < 2 || cleanContent.Length < 5)
            return (false, "Başlık ve yazı içeriği zorunludur.");

        if (scanImage != null && scanImage.Length > 0)
        {
            var newFile = await _imageService.ProcessAndSaveAsync(scanImage, saveToApproved: true);
            if (!string.IsNullOrWhiteSpace(article.OptionalScanImagePath))
            {
                _imageService.DeleteImage(article.OptionalScanImagePath, isPending: false);
            }
            article.OptionalScanImagePath = newFile;
        }

        var (storedCategories, storedTags) = await CleanLabelsAsync(categories, tags, ct);
        article.Title = cleanTitle[..Math.Min(cleanTitle.Length, 180)];
        article.Category = storedCategories;
        article.Tags = storedTags;
        article.Summary = string.IsNullOrWhiteSpace(summary)
            ? (cleanContent.Length > 180 ? cleanContent[..177] + "..." : cleanContent)
            : summary.Trim()[..Math.Min(summary.Trim().Length, 400)];
        article.ContentMarkdown = cleanContent;
        article.SourceAuthorOrReference = string.IsNullOrWhiteSpace(sourceAuthor) ? null : sourceAuthor.Trim()[..Math.Min(sourceAuthor.Trim().Length, 150)];
        article.IsPublished = isPublished;
        article.UpdatedAtUtc = DateTime.UtcNow;

        await _context.SaveChangesAsync(ct);

        await _auditLogService.LogAsync("ArticleUpdated", $"Yazı güncellendi: '{article.Title}' (#{article.Id}).", "ArticleNote", article.Id.ToString(), "Information", performedBy, component: "ArticleNoteService", ct: ct);
        return (true, "Yazı başarıyla güncellendi.");
    }

    public async Task<(List<LabelCount> Categories, List<LabelCount> Tags)> GetLabelsForAdminAsync(CancellationToken ct = default)
    {
        var rows = await _context.ArticleNotes.AsNoTracking().Select(a => new { a.Category, a.Tags }).ToListAsync(ct);
        return (Count(rows.SelectMany(r => ArticleLabels.Categories(r.Category))), Count(rows.SelectMany(r => ArticleLabels.Tags(r.Tags))));
    }

    private async Task<(string Categories, string? Tags)> CleanLabelsAsync(string? categories, string? tags, CancellationToken ct)
    {
        var known = await GetLabelsForAdminAsync(ct);
        return (ArticleLabels.Join(ArticleLabels.Categories(categories), known.Categories.Select(c => c.Name)) ?? ArticleLabels.DefaultCategory,
            ArticleLabels.Join(ArticleLabels.Tags(tags), known.Tags.Select(t => t.Name)));
    }

    public async Task<(bool Success, string Message)> ReplaceLabelAsync(bool isTag, string from, string? to, string performedBy, CancellationToken ct = default)
    {
        Func<string?, List<string>> split = isTag ? ArticleLabels.Tags : ArticleLabels.Categories;
        var old = split(from).FirstOrDefault();
        var target = split(to);
        if (old == null || target.Count == 0 && !string.IsNullOrWhiteSpace(to)) return (false, "Geçerli bir ad yaz.");

        // Başka bir adla birleşiyorsa onun yazılışı, yalnızca yazılış düzeltiliyorsa yeni yazılan geçerli olur
        var labels = await GetLabelsForAdminAsync(ct);
        target = target.Select(t => ArticleLabels.Key(t) == ArticleLabels.Key(old) ? t : Known(isTag ? labels.Tags : labels.Categories, t)).ToList();

        var changed = 0;
        // Çöp kutusundakiler de değişir ki geri alınan yazı eski adı geri getirmesin
        foreach (var article in await _context.ArticleNotes.IgnoreQueryFilters().ToListAsync(ct))
        {
            var current = split(isTag ? article.Tags : article.Category);
            if (!ArticleLabels.Has(current, old)) continue;
            var joined = ArticleLabels.Join(current.SelectMany(l => ArticleLabels.Key(l) == ArticleLabels.Key(old) ? target : [l]), []);
            if (isTag) article.Tags = joined;
            else article.Category = joined ?? ArticleLabels.DefaultCategory;
            changed++;
        }
        if (changed == 0) return (false, $"'{old}' hiçbir yazıda yok.");
        await _context.SaveChangesAsync(ct);

        var what = isTag ? "hashtagi" : "kategorisi";
        var message = target.Count == 0 ? $"'{old}' {what} {changed} yazıdan kaldırıldı." : $"'{old}' {what} {changed} yazıda '{string.Join(", ", target)}' oldu.";
        await _auditLogService.LogAsync("ArticleLabelChanged", message, "ArticleNote", null, "Information", performedBy, component: "ArticleNoteService", ct: ct);
        return (true, message);
    }

    public async Task<(bool Success, string Message)> DeleteAsync(int id, string performedBy, CancellationToken ct = default)
    {
        var article = await _context.ArticleNotes.FindAsync([id], ct);
        if (article == null) return (false, "Yazı bulunamadı.");

        if (!string.IsNullOrWhiteSpace(article.OptionalScanImagePath))
        {
            _imageService.MoveToTrash(article.OptionalScanImagePath, isPending: false);
        }

        article.IsDeleted = true;
        article.DeletedAtUtc = DateTime.UtcNow;
        article.DeletedBy = string.IsNullOrWhiteSpace(performedBy) ? "Admin" : performedBy;
        await _context.SaveChangesAsync(ct);

        await _auditLogService.LogAsync("ItemSoftDeleted", $"Yazı silindi: '{article.Title}' (#{id}).", "ArticleNote", id.ToString(), "Warning", performedBy, component: "ArticleNoteService", ct: ct);
        return (true, "Yazı silindi.");
    }

    public Task<int> GetPublishedCountAsync(CancellationToken ct = default)
        => _context.ArticleNotes.AsNoTracking().CountAsync(a => a.IsPublished, ct);

    public async Task<bool> IsPublishedScanImageAccessibleAsync(string fileName, CancellationToken ct = default)
    {
        var safeName = Path.GetFileName(fileName);
        if (string.IsNullOrWhiteSpace(safeName) || safeName is "." or "..")
            return false;

        return await _context.ArticleNotes
            .AsNoTracking()
            .AnyAsync(a => !a.IsDeleted && a.IsPublished && a.OptionalScanImagePath == safeName, ct);
    }

    private static string GenerateSlug(string input)
    {
        var s = input.Trim().ToLowerInvariant()
            .Replace("ç", "c").Replace("ğ", "g").Replace("ı", "i")
            .Replace("ö", "o").Replace("ş", "s").Replace("ü", "u")
            .Replace(" ", "-");
        s = NonSlugRegex().Replace(s, string.Empty);
        s = MultiDashRegex().Replace(s, "-").Trim('-');
        return string.IsNullOrWhiteSpace(s) ? $"yazi-{Guid.NewGuid():N}"[..14] : s;
    }
}
