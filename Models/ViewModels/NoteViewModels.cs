using System.ComponentModel.DataAnnotations;
using Nights.Models.Entities;

namespace Nights.Models.ViewModels;

public class NoteListViewModel
{
    public List<Note> Notes { get; set; } = new();
    public List<string> AvailableTags { get; set; } = new();
    public string? ActiveTag { get; set; }
    public bool CanCreate { get; set; }
    public bool CanDelete { get; set; }
    public bool CanSeeHalfPrivate { get; set; }
    public bool IsAdmin { get; set; }
    public int CurrentPage { get; set; } = 1;
    public int TotalPages { get; set; } = 1;
    public int TotalCount { get; set; } = 0;
}

public class NoteCreateInputModel
{
    [Required(ErrorMessage = "Başlık alanı zorunludur.")]
    [StringLength(150, MinimumLength = 2, ErrorMessage = "Başlık 2 ile 150 karakter arasında olmalıdır.")]
    public string Title { get; set; } = string.Empty;

    [Required(ErrorMessage = "Not içeriği boş bırakılamaz.")]
    [StringLength(100_000, MinimumLength = 1, ErrorMessage = "Not içeriği en fazla 100.000 karakter olabilir.")]
    public string Content { get; set; } = string.Empty;

    [StringLength(250)]
    public string? Tags { get; set; }

    public bool IsPinned { get; set; } = false;
    public NoteVisibility Visibility { get; set; } = NoteVisibility.HalfPrivate;
}

public class NoteEditInputModel
{
    public int Id { get; set; }

    [Required(ErrorMessage = "Başlık alanı zorunludur.")]
    [StringLength(150, MinimumLength = 2, ErrorMessage = "Başlık 2 ile 150 karakter arasında olmalıdır.")]
    public string Title { get; set; } = string.Empty;

    [Required(ErrorMessage = "Not içeriği boş bırakılamaz.")]
    [StringLength(100_000, MinimumLength = 1, ErrorMessage = "Not içeriği en fazla 100.000 karakter olabilir.")]
    public string Content { get; set; } = string.Empty;

    [StringLength(250)]
    public string? Tags { get; set; }

    public bool IsPinned { get; set; } = false;
    public NoteVisibility Visibility { get; set; } = NoteVisibility.HalfPrivate;
}

public class UserPermissionViewModel
{
    public string UserId { get; set; } = string.Empty;
    public string UserName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string PrimaryRole { get; set; } = "User"; // SuperAdmin, Admin, JournalWriter, User
    public bool IsSuperAdmin { get; set; }
    public bool IsAdmin { get; set; }
    public bool HasNoteAccess { get; set; }
    public bool CanAccessJournal { get; set; }
    public bool CanManageUsers { get; set; }
    public bool CanManageGamesAndSettings { get; set; }
    public bool CanManageContent { get; set; }
    public HashSet<string> EffectivePermissions { get; set; } = new(StringComparer.Ordinal);
}

public class UpdateUserPermissionsInputModel
{
    [Required]
    public string UserId { get; set; } = string.Empty;

    [Required]
    public string Role { get; set; } = "User"; // SuperAdmin | Admin | JournalWriter | User

    public bool CanAccessJournal { get; set; }
    public bool CanManageUsers { get; set; }
    public bool CanManageGamesAndSettings { get; set; }
    public bool CanManageContent { get; set; }

    /// <summary>
    /// İzin matrisinden seçilen Permissions.* kodları.
    /// </summary>
    public List<string>? GrantedPermissions { get; set; }

    /// <summary>
    /// İzin matrisi gönderildiyse true olur (boş liste ile tüm varsayılan izinlerin kapatılabilmesi için).
    /// </summary>
    public bool HasPermissionMatrix { get; set; }
}
