namespace Nights.Models.Entities;

/// <summary>
/// Notlar & Yazılar (Dini, ahlaki ve hikmetli notlar / okuma köşesi) varlığı.
/// </summary>
public class ArticleNote : ISoftDeletable
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Slug { get; set; } = string.Empty;
    /// <summary>Virgülle ayrılmış kategoriler; okumak için <see cref="Infrastructure.ArticleLabels"/>.</summary>
    public string Category { get; set; } = Infrastructure.ArticleLabels.DefaultCategory;
    /// <summary>Virgülle ayrılmış hashtagler.</summary>
    public string? Tags { get; set; }
    public string Summary { get; set; } = string.Empty;
    public string ContentMarkdown { get; set; } = string.Empty;
    public string? SourceAuthorOrReference { get; set; }
    public string? OptionalScanImagePath { get; set; }
    public bool IsPublished { get; set; } = true;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAtUtc { get; set; }

    // Soft-Delete
    public bool IsDeleted { get; set; } = false;
    public DateTime? DeletedAtUtc { get; set; }
    public string? DeletedBy { get; set; }

    public ICollection<NoteComment> Comments { get; set; } = new List<NoteComment>();
}
