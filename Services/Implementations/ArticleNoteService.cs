using System.Text.RegularExpressions;
using Markdig;
using Microsoft.EntityFrameworkCore;
using Nights.Data;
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

    public async Task<List<ArticleNote>> GetPublishedArticlesAsync(string? category = null, string? tag = null, string? q = null, CancellationToken ct = default)
    {
        var query = _context.ArticleNotes
            .AsNoTracking()
            .Where(a => a.IsPublished);

        if (!string.IsNullOrWhiteSpace(category))
        {
            var cat = category.Trim();
            query = query.Where(a => a.Category == cat);
        }

        if (!string.IsNullOrWhiteSpace(tag))
        {
            var t = tag.Trim().ToLowerInvariant();
            query = query.Where(a => a.Tags != null && a.Tags.ToLower().Contains(t));
        }

        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            query = query.Where(a =>
                a.Title.Contains(term) ||
                a.Summary.Contains(term) ||
                a.ContentMarkdown.Contains(term) ||
                (a.SourceAuthorOrReference != null && a.SourceAuthorOrReference.Contains(term)));
        }

        return await query.OrderByDescending(a => a.CreatedAtUtc).ToListAsync(ct);
    }

    public Task<List<string>> GetPublishedCategoriesAsync(CancellationToken ct = default)
        => _context.ArticleNotes.AsNoTracking().Where(a => a.IsPublished)
            .Select(a => a.Category).Distinct().OrderBy(c => c).ToListAsync(ct);

    public async Task<List<string>> GetPublishedTagsAsync(CancellationToken ct = default)
    {
        var rawTags = await _context.ArticleNotes.AsNoTracking()
            .Where(a => a.IsPublished && a.Tags != null && a.Tags != "")
            .Select(a => a.Tags!)
            .ToListAsync(ct);

        return rawTags
            .SelectMany(t => t.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .Select(t => t.TrimStart('#').ToLowerInvariant())
            .Where(t => t.Length >= 2)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(t => t)
            .Take(24)
            .ToList();
    }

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

    public Task<List<ArticleNote>> GetRelatedAsync(ArticleNote article, int count, CancellationToken ct = default)
        => _context.ArticleNotes.AsNoTracking()
            .Where(a => a.IsPublished && a.Id != article.Id)
            .OrderByDescending(a => a.Category == article.Category)
            .ThenByDescending(a => a.CreatedAtUtc)
            .Take(count)
            .ToListAsync(ct);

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
        string title, string category, string? tags, string summary, string contentMarkdown,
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

        var article = new ArticleNote
        {
            Title = cleanTitle[..Math.Min(cleanTitle.Length, 180)],
            Slug = slug[..Math.Min(slug.Length, 200)],
            Category = string.IsNullOrWhiteSpace(category) ? "Hikmet & Düşünce" : category.Trim()[..Math.Min(category.Trim().Length, 80)],
            Tags = string.IsNullOrWhiteSpace(tags) ? null : tags.Trim()[..Math.Min(tags.Trim().Length, 250)],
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
        int id, string title, string category, string? tags, string summary, string contentMarkdown,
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

        article.Title = cleanTitle[..Math.Min(cleanTitle.Length, 180)];
        article.Category = string.IsNullOrWhiteSpace(category) ? "Hikmet & Düşünce" : category.Trim()[..Math.Min(category.Trim().Length, 80)];
        article.Tags = string.IsNullOrWhiteSpace(tags) ? null : tags.Trim()[..Math.Min(tags.Trim().Length, 250)];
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
