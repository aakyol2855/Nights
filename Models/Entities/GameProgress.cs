namespace Nights.Models.Entities;

/// <summary>
/// Bir üyenin bir oyundaki ilerlemesi (istatistik, rekor, başarım). İçeriğini oyun belirler ve JSON olarak saklanır;
/// farklı cihazlardan gelen kopyaları oyun birleştirir, <see cref="Revision"/> aynı anda yazmayı önler.
/// </summary>
public class GameProgress
{
    public int Id { get; set; }
    public string UserId { get; set; } = string.Empty;
    public string GameSlug { get; set; } = string.Empty;
    public string Data { get; set; } = "{}";
    public int Revision { get; set; }
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}
