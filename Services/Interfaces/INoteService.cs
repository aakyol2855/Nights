using Nights.Models.Entities;

namespace Nights.Services.Interfaces;

public sealed class NoteCommentDisplayDto
{
    public int Id { get; init; }
    public int? NoteId { get; init; }
    public int? ArticleNoteId { get; init; }
    public string AuthorName { get; init; } = string.Empty;
    public string Content { get; init; } = string.Empty;
    public bool IsApproved { get; init; }
    public DateTime CreatedAtUtc { get; init; }
    public string? AvatarIcon { get; init; }
    public string? AvatarBg { get; init; }
    public string? AvatarImagePath { get; init; }
    public string InitialLetter => string.IsNullOrWhiteSpace(AuthorName) ? "?" : AuthorName.Trim()[..1].ToUpperInvariant();
    public string TargetTitle { get; init; } = string.Empty;
    public string TargetUrl { get; init; } = string.Empty;
    public bool IsArticle { get; init; }
}

public interface INoteService
{
    Task<(List<Note> notes, int totalCount, int totalPages)> GetNotesPagedAsync(
        int page = 1, int pageSize = 15, bool includeHalfPrivate = false, string? tag = null);
    Task<List<string>> GetAvailableTagsAsync(bool includeHalfPrivate = false);
    Task<List<Note>> GetPublicNotesForRssAsync(int count = 25);
    Task<Note?> GetByIdAsync(int id);
    Task<(bool success, string message, Note? note)> CreateNoteAsync(
        string title, string content, bool isPinned, NoteVisibility visibility, string? tags, string userId, string authorName, bool isAdmin);
    Task<(bool success, string message)> UpdateNoteAsync(
        int id, string title, string content, bool isPinned, NoteVisibility visibility, string? tags, string userId, bool isAdmin);
    Task<(bool success, string message)> DeleteNoteAsync(int id, string userId, bool isAdmin);
    Task<int> GetTotalCountAsync();
    int CountWords(string text);

    // Okuyucu Yorumları & Admin Moderasyonu
    Task<List<NoteCommentDisplayDto>> GetApprovedCommentsForNoteAsync(int noteId, CancellationToken ct = default);
    Task<List<NoteCommentDisplayDto>> GetApprovedCommentsForArticleAsync(int articleNoteId, CancellationToken ct = default);
    Task<(bool success, bool isApproved, string message, NoteCommentDisplayDto? comment)> AddCommentAsync(
        int? noteId, int? articleNoteId, string authorName, string content, string? userId, bool isAdmin, string? ipAddress, CancellationToken ct = default);
    Task<List<NoteCommentDisplayDto>> GetAllCommentsForAdminAsync(CancellationToken ct = default);
    Task<(bool success, string message)> ApproveCommentAsync(int commentId, string performedBy, CancellationToken ct = default);
    Task<(bool success, string message)> DeleteCommentAsync(int commentId, string performedBy, CancellationToken ct = default);
}
