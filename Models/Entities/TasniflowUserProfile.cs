namespace Nights.Models.Entities;

public class TasniflowUserProfile
{
    public int Id { get; set; }
    public string UserId { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;

    /// <summary>
    /// Sunucuda Storage/uploads/avatars altında saklanan WebP dosya adı (varsa).
    /// </summary>
    public string? ProfileImageFileName { get; set; }

    /// <summary>
    /// Doğrulanmış harici HTTPS profil resmi URL'si (varsa).
    /// </summary>
    public string? ExternalAvatarUrl { get; set; }

    /// <summary>
    /// Kullanıcının son seçtiği liste anahtarı ("all", "important", "daily" veya liste ID).
    /// </summary>
    public string LastSelectedListKey { get; set; } = "all";

    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}
