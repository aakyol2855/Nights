namespace Nights.Models.Entities;

/// <summary>
/// Admin panelinden yönetilen, oyun bazlı dinamik Top-Tier puan ağırlığı ve zorluk katsayısı ayarları.
/// </summary>
public class GameSetting
{
    public int Id { get; set; }

    /// <summary>
    /// IGameModule.Slug ile birebir eşleşen benzersiz oyun anahtarı (örn. "sudoku", "mubareze").
    /// </summary>
    public string GameSlug { get; set; } = string.Empty;

    /// <summary>
    /// Oyunun Oyunhane vitrininde ve Genel Top-Tier hesaplamasında aktif olup olmadığı.
    /// </summary>
    public bool IsEnabled { get; set; } = true;

    /// <summary>
    /// Oyunun 1. sırasına verilecek baz Tier Puanı (örn. basit oyun: 20, orta: 60, strateji: 100).
    /// 2..10. sıralar bu değerin %80, %65, %50, %40, %30, %25, %20, %15, %10 oranlarıyla hesaplanır.
    /// </summary>
    public int BaseTop1Points { get; set; } = 100;

    /// <summary>
    /// Zorluk çarpanları JSON sözlüğü (örn. {"easy":0.7,"medium":1.0,"hard":1.3,"impossible":1.6}).
    /// </summary>
    public string DifficultyMultipliersJson { get; set; } = "{}";

    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}
