using System.ComponentModel.DataAnnotations;
using Nights.Models.Entities;

namespace Nights.Models.ViewModels;

public class MemoryListViewModel
{
    public List<Memory> Memories { get; set; } = new();
    public int TotalCount { get; set; }
    public int Page { get; set; } = 1;
    public int TotalPages { get; set; } = 1;
    public Dictionary<int, List<MemoryComment>> CommentsByMemoryId { get; set; } = new();
    public Dictionary<string, string> UserAvatarPaths { get; set; } = new();
    public List<int> AvailableYears { get; set; } = new();
    public List<string> AvailableLocations { get; set; } = new();
    public int? SelectedYear { get; set; }
    public string? SelectedLocation { get; set; }
    public string? SearchQuery { get; set; }
    public string? CurrentUserId { get; set; }
    public bool IsAdmin { get; set; }
}

public class MemorySubmitInputModel
{
    [StringLength(120, ErrorMessage = "Başlık en fazla 120 karakter olabilir.")]
    public string? Title { get; set; }

    [Required(ErrorMessage = "Açıklama alanı zorunludur.")]
    [StringLength(280, MinimumLength = 3, ErrorMessage = "Açıklama 3 ile 280 karakter arasında olmalıdır.")]
    public string Description { get; set; } = string.Empty;

    [StringLength(100)]
    public string? Location { get; set; }

    public DateTime? MemoryDate { get; set; }

    [Required(ErrorMessage = "Lütfen bir fotoğraf seçiniz.")]
    public IFormFile? File { get; set; }

    /// <summary>
    /// Cloudflare Turnstile token değeri (Bot koruması)
    /// </summary>
    public string? TurnstileToken { get; set; }
}

public class MemoryUserEditInputModel
{
    [Required]
    public int Id { get; set; }

    [StringLength(120, ErrorMessage = "Başlık en fazla 120 karakter olabilir.")]
    public string? Title { get; set; }

    [Required(ErrorMessage = "Açıklama alanı zorunludur.")]
    [StringLength(280, MinimumLength = 3, ErrorMessage = "Açıklama 3 ile 280 karakter arasında olmalıdır.")]
    public string Description { get; set; } = string.Empty;

    [StringLength(100)]
    public string? Location { get; set; }

    public DateTime? MemoryDate { get; set; }

    public IFormFile? File { get; set; }
}

public class MemoryAdminEditInputModel
{
    [Required]
    public int Id { get; set; }

    [StringLength(120)]
    public string? Title { get; set; }

    [Required(ErrorMessage = "Açıklama alanı zorunludur.")]
    [StringLength(280, MinimumLength = 3)]
    public string Description { get; set; } = string.Empty;

    [StringLength(100)]
    public string? Location { get; set; }

    public DateTime? MemoryDate { get; set; }

    public bool IsApproved { get; set; }

    public IFormFile? File { get; set; }
}

public class MemoryCommentInputModel
{
    [Required]
    public int MemoryId { get; set; }

    [Required(ErrorMessage = "Yorum alanı boş bırakılamaz.")]
    [StringLength(500, MinimumLength = 2, ErrorMessage = "Yorum 2 ile 500 karakter arasında olmalıdır.")]
    public string Content { get; set; } = string.Empty;
}

public class AdminMemoriesOverviewViewModel
{
    public List<Memory> PendingMemories { get; set; } = new();
    public List<Memory> ApprovedMemories { get; set; } = new();
    public Dictionary<int, List<MemoryComment>> CommentsByMemoryId { get; set; } = new();
}
