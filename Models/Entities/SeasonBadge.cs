namespace Nights.Models.Entities;

/// <summary>
/// Haftalık veya aylık sezon dönemlerinde Top-Tier veya oyun liderlerine verilen kalıcı şampiyonluk rozeti/mührü.
/// ISoftDeletable ile Çöp Kutusu uyumludur.
/// </summary>
public class SeasonBadge : ISoftDeletable
{
    public int Id { get; set; }

    /// <summary>Dönem anahtarı: Aylık için "yyyy-MM" (örn. 2026-11), Haftalık için "yyyy-Www" (örn. 2026-W48)</summary>
    public string SeasonKey { get; set; } = string.Empty;

    /// <summary>"Monthly" | "Weekly"</summary>
    public string PeriodType { get; set; } = "Monthly";

    /// <summary>"global" | "mubareze" | "sudoku"</summary>
    public string GameSlug { get; set; } = "mubareze";

    public string BadgeTitle { get; set; } = "Ayın Serdarı";
    public string BadgeIcon { get; set; } = "♛";

    public string? UserId { get; set; }
    public string PlayerDisplayName { get; set; } = string.Empty;
    public int WinningScore { get; set; }

    public DateTime AwardedAtUtc { get; set; } = DateTime.UtcNow;
    public string? AwardedBy { get; set; }

    // ISoftDeletable
    public bool IsDeleted { get; set; } = false;
    public DateTime? DeletedAtUtc { get; set; }
    public string? DeletedBy { get; set; }
}
