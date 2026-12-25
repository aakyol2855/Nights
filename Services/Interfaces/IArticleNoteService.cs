using Nights.Models.Entities;

namespace Nights.Services.Interfaces;

public interface IArticleNoteService
{
    Task<List<ArticleNote>> GetPublishedArticlesAsync(string? category = null, string? tag = null, string? q = null, CancellationToken ct = default);
    Task<List<string>> GetPublishedCategoriesAsync(CancellationToken ct = default);
    Task<List<string>> GetPublishedTagsAsync(CancellationToken ct = default);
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
        string title, string category, string? tags, string summary, string contentMarkdown,
        string? sourceAuthor, IFormFile? scanImage, bool isPublished, string performedBy, CancellationToken ct = default);
    Task<(bool Success, string Message)> UpdateAsync(
        int id, string title, string category, string? tags, string summary, string contentMarkdown,
        string? sourceAuthor, IFormFile? scanImage, bool isPublished, string performedBy, CancellationToken ct = default);
    Task<(bool Success, string Message)> DeleteAsync(int id, string performedBy, CancellationToken ct = default);
    Task<int> GetPublishedCountAsync(CancellationToken ct = default);
    Task<bool> IsPublishedScanImageAccessibleAsync(string fileName, CancellationToken ct = default);
}
