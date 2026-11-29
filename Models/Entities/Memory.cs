namespace Nights.Models.Entities;

public class Memory : ISoftDeletable
{
    public int Id { get; set; }
    public string Description { get; set; } = string.Empty;
    public string ImageFileName { get; set; } = string.Empty;
    public bool IsApproved { get; set; } = false;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? MemoryDate { get; set; }
    public string? Location { get; set; }
    public string SubmitterIpHash { get; set; } = string.Empty;

    // Soft-Delete (Çöp Kutusu)
    public bool IsDeleted { get; set; } = false;
    public DateTime? DeletedAtUtc { get; set; }
    public string? DeletedBy { get; set; }
}
