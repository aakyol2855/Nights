namespace Nights.Models.Entities;

public class MemoryComment : ISoftDeletable
{
    public int Id { get; set; }
    public int MemoryId { get; set; }
    public Memory? Memory { get; set; }

    public string UserId { get; set; } = string.Empty;
    public string AuthorName { get; set; } = string.Empty;
    public string Content { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    // Soft-Delete
    public bool IsDeleted { get; set; } = false;
    public DateTime? DeletedAtUtc { get; set; }
    public string? DeletedBy { get; set; }
}
