using System.ComponentModel.DataAnnotations;

namespace Nights.Models.ViewModels;

public class TasniflowWorkspaceViewModel
{
    public string UserId { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Initials { get; set; } = "TF";
    public string? AvatarUrl { get; set; }
    public string LastSelectedListKey { get; set; } = "all";

    public List<TasniflowListDto> Lists { get; set; } = new();
    public List<TasniflowTaskDto> Tasks { get; set; } = new();
    public TasniflowStatsDto Stats { get; set; } = new();
    public List<string> ListSuggestions { get; set; } = new();
}

public class TasniflowListDto
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public long Order { get; set; }
    public int TaskCount { get; set; }
    public string CreatedAtIso { get; set; } = string.Empty;
}

public class TasniflowTaskDto
{
    public int Id { get; set; }
    public int? ListId { get; set; }
    public string? ListName { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Content { get; set; } = string.Empty;
    public bool IsImportant { get; set; }
    public bool IsDaily { get; set; }
    public int DailyDuration { get; set; }
    /// <summary>"none" | "duration" | "count"</summary>
    public string GoalType { get; set; } = "none";
    public int? TargetValue { get; set; }
    public int CurrentValue { get; set; }
    public string? UnitLabel { get; set; }
    public string? DueDateIso { get; set; }
    public bool Completed { get; set; }
    public string Status { get; set; } = "pending";
    public string? StartTimeIso { get; set; }
    public long ElapsedTimeMs { get; set; }
    public long Order { get; set; }
    public string? UpdatedAtIso { get; set; }
    public string CreatedAtIso { get; set; } = string.Empty;
}

public class TasniflowStatsDto
{
    public int TotalTasks { get; set; }
    public int CompletedTasks { get; set; }
    public int OngoingTasks { get; set; }
    public int PendingTasks { get; set; }
    public int ImportantTasks { get; set; }
    public int DailyTasks { get; set; }
    public int CompletionRate { get; set; }
    public int TotalLists { get; set; }
    public int EmptyLists { get; set; }
    public int? MostActiveListId { get; set; }
}

public class TasniflowListCreateInput
{
    [Required(ErrorMessage = "Liste adı boş olamaz.")]
    [StringLength(50, MinimumLength = 2, ErrorMessage = "Liste adı 2 ile 50 karakter arasında olmalıdır.")]
    public string Name { get; set; } = string.Empty;
}

public class TasniflowListRenameInput
{
    [Required]
    public int Id { get; set; }

    [Required(ErrorMessage = "Liste adı boş olamaz.")]
    [StringLength(50, MinimumLength = 2, ErrorMessage = "Liste adı 2 ile 50 karakter arasında olmalıdır.")]
    public string Name { get; set; } = string.Empty;
}

public class TasniflowReorderInput
{
    public List<int> OrderedIds { get; set; } = new();
}

public class TasniflowSelectListInput
{
    [Required]
    [StringLength(32)]
    public string ListKey { get; set; } = "all";
}

public class TasniflowTaskSaveInput
{
    public int? Id { get; set; }

    [Required(ErrorMessage = "Görev adı zorunludur.")]
    [StringLength(200, MinimumLength = 1, ErrorMessage = "Görev adı 1 ile 200 karakter arasında olmalıdır.")]
    public string Title { get; set; } = string.Empty;

    [StringLength(2000, ErrorMessage = "İçerik en fazla 2000 karakter olabilir.")]
    public string? Content { get; set; }

    public bool IsImportant { get; set; }
    public bool IsDaily { get; set; }

    [Range(0, 1440, ErrorMessage = "Günlük süre 0 ile 1440 dakika arasında olmalıdır.")]
    public int? DailyDuration { get; set; }

    /// <summary>"none" | "duration" | "count"</summary>
    [StringLength(10)]
    public string? GoalType { get; set; }

    [Range(1, 100000, ErrorMessage = "Hedef değeri 1 ile 100000 arasında olmalıdır.")]
    public int? TargetValue { get; set; }

    [StringLength(30, ErrorMessage = "Birim en fazla 30 karakter olabilir.")]
    public string? UnitLabel { get; set; }

    public DateTime? DueDate { get; set; }
    public int? ListId { get; set; }
}

public class TasniflowTaskCompletionInput
{
    [Required]
    public int Id { get; set; }
    public bool Completed { get; set; }
}

public class TasniflowProgressInput
{
    [Required]
    public int Id { get; set; }
    public int Delta { get; set; }
}

public class TasniflowIdInput
{
    [Required]
    public int Id { get; set; }
}

public class TasniflowProfileSettingsInput
{
    [Required(ErrorMessage = "Görünen ad boş bırakılamaz.")]
    [StringLength(80, MinimumLength = 2, ErrorMessage = "Görünen ad 2 ile 80 karakter arasında olmalıdır.")]
    public string DisplayName { get; set; } = string.Empty;

    public string? CurrentPassword { get; set; }
    public string? NewPassword { get; set; }
}

public class TasniflowAvatarUrlInput
{
    [Required(ErrorMessage = "Geçerli bir resim URL'si giriniz.")]
    [StringLength(2048)]
    public string Url { get; set; } = string.Empty;
}
