namespace Nights.Models.Entities;

/// <summary>
/// Günlük sayfa görüntülenme sayacı. Kişisel veri tutulmaz: ne IP ne de ziyaretçi kimliği kaydedilir.
/// "Tekil" sayısı bellekteki günlük özetlerden gelir ve yalnızca toplam olarak saklanır.
/// </summary>
public class DailyPageView
{
    /// <summary>O günün site geneli toplamının tutulduğu satırın yolu.</summary>
    public const string AllPaths = "*";

    public int Id { get; set; }
    public DateOnly Day { get; set; }
    public string Path { get; set; } = AllPaths;
    public int Views { get; set; }
    public int Visitors { get; set; }
}

/// <summary>İletişim formundan gelen mesaj (yönetim panelindeki gelen kutusu).</summary>
public class ContactMessage
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Subject { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public string? UserId { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? ReadAtUtc { get; set; }
    public bool IsArchived { get; set; }
}
