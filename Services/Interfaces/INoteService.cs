using Nights.Models.Entities;

namespace Nights.Services.Interfaces;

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
}
