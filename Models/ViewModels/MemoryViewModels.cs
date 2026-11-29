using System.ComponentModel.DataAnnotations;
using Nights.Models.Entities;

namespace Nights.Models.ViewModels;

public class MemoryListViewModel
{
    public List<Memory> Memories { get; set; } = new();
    public List<int> AvailableYears { get; set; } = new();
    public List<string> AvailableLocations { get; set; } = new();
    public int? SelectedYear { get; set; }
    public string? SelectedLocation { get; set; }
    public string? SearchQuery { get; set; }
}

public class MemorySubmitInputModel
{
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
