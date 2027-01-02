using Nights.Models.Entities;

namespace Nights.Services.Interfaces;

/// <param name="Total">Aramaya uyan bütün yazılar; kategori ve hashtag seçimi bunu azaltmaz</param>
/// <param name="Tags">Yalnızca seçili kategorideki yazıların hashtagleri</param>
public sealed record ArticleListing(
    List<ArticleNote> Articles, int Total, List<LabelCount> Categories, List<LabelCount> Tags, string? Category, string? Tag, string Sort);

public sealed record LabelCount(string Name, int Count);

public interface IArticleNoteService
{
    Task<ArticleListing> GetListingAsync(string? category, string? tag, string? q, string? sort, CancellationToken ct = default);
    Task<ArticleNote?> GetPublishedBySlugAsync(string slug, bool includeDrafts = false, CancellationToken ct = default);
    Task<List<ArticleNote>> GetLatestAsync(int count, CancellationToken ct = default);
    Task<List<ArticleNote>> GetRelatedAsync(ArticleNote article, int count, CancellationToken ct = default);
    Task<ArticleNote?> GetDailyFeaturedAsync(CancellationToken ct = default);
    string RenderSafeMarkdownHtml(string markdown);
    int EstimateReadingMinutes(string markdown);

    // Admin CRUD
    Task<List<ArticleNote>> GetAllForAdminAsync(CancellationToken ct = default);
    Task<ArticleNote?> GetByIdForAdminAsync(int id, CancellationToken ct = default);
    Task<(bool Success, string Message, ArticleNote? Article)> CreateAsync(
        string title, string? categories, string? tags, string summary, string contentMarkdown,
        string? sourceAuthor, IFormFile? scanImage, bool isPublished, string performedBy, CancellationToken ct = default);
    Task<(bool Success, string Message)> UpdateAsync(
        int id, string title, string? categories, string? tags, string summary, string contentMarkdown,
        string? sourceAuthor, IFormFile? scanImage, bool isPublished, string performedBy, CancellationToken ct = default);
    Task<(List<LabelCount> Categories, List<LabelCount> Tags)> GetLabelsForAdminAsync(CancellationToken ct = default);
    /// <param name="to">Yeni ad; var olan bir adsa ikisi birleşir, boşsa etiket bütün yazılardan kaldırılır</param>
    Task<(bool Success, string Message)> ReplaceLabelAsync(bool isTag, string from, string? to, string performedBy, CancellationToken ct = default);
    Task<(bool Success, string Message)> DeleteAsync(int id, string performedBy, CancellationToken ct = default);
    Task<int> GetPublishedCountAsync(CancellationToken ct = default);
    Task<bool> IsPublishedScanImageAccessibleAsync(string fileName, CancellationToken ct = default);
}
