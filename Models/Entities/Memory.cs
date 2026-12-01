namespace Nights.Models.Entities;

public class Memory : ISoftDeletable
{
    public int Id { get; set; }
    public string? Title { get; set; }
    public string Description { get; set; } = string.Empty;
    public string ImageFileName { get; set; } = string.Empty;
    public bool IsApproved { get; set; } = false;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }
    public DateTime? MemoryDate { get; set; }
    public string? Location { get; set; }
    public string SubmitterIpHash { get; set; } = string.Empty;

    // Kayıtlı Kullanıcı Sahipliği (Anonim gönderimlerde null)
    public string? UserId { get; set; }
    public string? AuthorName { get; set; }

    // Soft-Delete (Çöp Kutusu)
    public bool IsDeleted { get; set; } = false;
    public DateTime? DeletedAtUtc { get; set; }
    public string? DeletedBy { get; set; }

    // Yorumlar
    public ICollection<MemoryComment> Comments { get; set; } = new List<MemoryComment>();
}
