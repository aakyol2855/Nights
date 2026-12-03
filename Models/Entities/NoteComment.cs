using System.ComponentModel.DataAnnotations;

namespace Nights.Models.Entities;

/// <summary>
/// Kamuya açık Notlar (Note) ve Yazılar (ArticleNote) için okuyucu yorumu varlığı.
/// </summary>
public class NoteComment
{
    public int Id { get; set; }

    /// <summary>İlişkili public Note (Günlük/Varak) kimliği (opsiyonel).</summary>
    public int? NoteId { get; set; }
    public Note? Note { get; set; }

    /// <summary>İlişkili yayınlanmış ArticleNote (Okuma Köşesi Yazısı) kimliği (opsiyonel).</summary>
    public int? ArticleNoteId { get; set; }
    public ArticleNote? ArticleNote { get; set; }

    /// <summary>Giriş yapmış kullanıcı varsa ASP.NET Identity UserId.</summary>
    public string? UserId { get; set; }

    [Required]
    [MaxLength(80)]
    public string AuthorName { get; set; } = string.Empty;

    [Required]
    [MaxLength(1000)]
    public string Content { get; set; } = string.Empty;

    public bool IsApproved { get; set; } = false;

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    [MaxLength(64)]
    public string? IpAddress { get; set; }
}
