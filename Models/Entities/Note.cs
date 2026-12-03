namespace Nights.Models.Entities;

public enum NoteVisibility
{
    Public = 0,
    HalfPrivate = 1
}

public class Note : ISoftDeletable
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Content { get; set; } = string.Empty;

    public string UserId { get; set; } = string.Empty;
    public string AuthorName { get; set; } = string.Empty;
    public bool IsAdminNote { get; set; } = false;
    public bool IsPinned { get; set; } = false;
    public NoteVisibility Visibility { get; set; } = NoteVisibility.HalfPrivate;
    public string Tags { get; set; } = string.Empty;

    public int WordCount { get; set; } = 0;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }

    /// <summary>
    /// Soft-delete bayrağı. true ise not listelerinde gösterilmez; Çöp Kutusu'nda tutulur.
    /// </summary>
    public bool IsDeleted { get; set; } = false;
    public DateTime? DeletedAtUtc { get; set; }
    public string? DeletedBy { get; set; }

    public ICollection<NoteComment> Comments { get; set; } = new List<NoteComment>();
}
