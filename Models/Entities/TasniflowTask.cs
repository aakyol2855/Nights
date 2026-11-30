namespace Nights.Models.Entities;

public enum TasniflowTaskStatus
{
    Pending = 0,
    Ongoing = 1,
    Completed = 2
}

public class TasniflowTask
{
    public int Id { get; set; }
    public string UserId { get; set; } = string.Empty;

    public int? ListId { get; set; }
    public TasniflowList? List { get; set; }

    public string Title { get; set; } = string.Empty;
    public string Content { get; set; } = string.Empty;

    public bool IsImportant { get; set; } = false;
    public bool IsDaily { get; set; } = false;
    public int DailyDurationMinutes { get; set; } = 0;

    public DateTime? DueDateUtc { get; set; }

    public bool IsCompleted { get; set; } = false;
    public TasniflowTaskStatus Status { get; set; } = TasniflowTaskStatus.Pending;

    /// <summary>
    /// Görev kronometresi aktifken (Ongoing) son başlatılma zamanı (UTC).
    /// </summary>
    public DateTime? StartTimeUtc { get; set; }

    /// <summary>
    /// Önceki oturumlarda biriken toplam çalışma süresi (milisaniye).
    /// </summary>
    public long ElapsedTimeMs { get; set; } = 0;

    public long DisplayOrder { get; set; } = 0;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAtUtc { get; set; }
}
