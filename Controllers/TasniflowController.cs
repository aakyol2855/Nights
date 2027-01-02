using Microsoft.AspNetCore.RateLimiting;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Nights.Models.ViewModels;
using Nights.Security;
using Nights.Services.Interfaces;
using static Nights.Infrastructure.Ui;

namespace Nights.Controllers;

[Authorize(Policy = Permissions.Tasniflow.Access)]
[AutoValidateAntiforgeryToken]
[EnableRateLimiting("tasniflow-policy")]
public class TasniflowController : Controller
{
    private readonly ITasniflowService _tasniflowService;

    public TasniflowController(ITasniflowService tasniflowService)
    {
        _tasniflowService = tasniflowService;
    }

    private string CurrentUserId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
    private string CurrentUserName => User.Identity?.Name ?? "Kullanıcı";
    private string CurrentUserEmail => User.FindFirstValue(ClaimTypes.Email) ?? User.Identity?.Name ?? string.Empty;

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(CurrentUserId))
            return Challenge();

        ViewData["DisableOpenGraph"] = true;
        var workspace = await _tasniflowService.GetWorkspaceAsync(CurrentUserId, CurrentUserName, CurrentUserEmail, ct);
        return View(workspace);
    }

    [HttpGet]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> Data(CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(CurrentUserId))
            return Unauthorized();

        var workspace = await _tasniflowService.GetWorkspaceAsync(CurrentUserId, CurrentUserName, CurrentUserEmail, ct);
        return Json(new { success = true, workspace });
    }

    // ==================== LİSTELER ====================

    [HttpPost]
    public async Task<IActionResult> CreateList([FromBody] TasniflowListCreateInput input, CancellationToken ct)
    {
        if (!ModelState.IsValid)
            return Json(new { success = false, message = FirstModelError() });

        var (success, message, list) = await _tasniflowService.CreateListAsync(CurrentUserId, input.Name, ct);
        return Json(new { success, message, list });
    }

    [HttpPost]
    public async Task<IActionResult> RenameList([FromBody] TasniflowListRenameInput input, CancellationToken ct)
    {
        if (!ModelState.IsValid)
            return Json(new { success = false, message = FirstModelError() });

        var (success, message, list) = await _tasniflowService.RenameListAsync(CurrentUserId, input.Id, input.Name, ct);
        return Json(new { success, message, list });
    }

    [HttpPost]
    public async Task<IActionResult> DeleteList([FromBody] TasniflowIdInput input, CancellationToken ct)
    {
        if (!ModelState.IsValid)
            return Json(new { success = false, message = FirstModelError() });

        var (success, message) = await _tasniflowService.DeleteListAsync(CurrentUserId, input.Id, ct);
        return Json(new { success, message });
    }

    [HttpPost]
    public async Task<IActionResult> ReorderLists([FromBody] TasniflowReorderInput input, CancellationToken ct)
    {
        var (success, message) = await _tasniflowService.ReorderListsAsync(CurrentUserId, input.OrderedIds, ct);
        return Json(new { success, message });
    }

    [HttpPost]
    public async Task<IActionResult> SelectList([FromBody] TasniflowSelectListInput input, CancellationToken ct)
    {
        await _tasniflowService.SaveSelectedListAsync(CurrentUserId, input.ListKey, ct);
        return Json(new { success = true });
    }

    // ==================== GÖREVLER & CANLI SAYAÇ ====================

    [HttpPost]
    public async Task<IActionResult> SaveTask([FromBody] TasniflowTaskSaveInput input, CancellationToken ct)
    {
        if (!ModelState.IsValid)
            return Json(new { success = false, message = FirstModelError() });

        var result = input.Id is > 0
            ? await _tasniflowService.UpdateTaskAsync(CurrentUserId, input, ct)
            : await _tasniflowService.CreateTaskAsync(CurrentUserId, input, ct);

        return Json(new { success = result.Success, message = result.Message, task = result.Task });
    }

    [HttpPost]
    public async Task<IActionResult> ToggleTaskCompletion([FromBody] TasniflowTaskCompletionInput input, CancellationToken ct)
    {
        var (success, message, task) = await _tasniflowService.ToggleTaskCompletionAsync(CurrentUserId, input.Id, input.Completed, ct);
        return Json(new { success, message, task });
    }

    [HttpPost]
    public async Task<IActionResult> ToggleTaskTimer([FromBody] TasniflowIdInput input, CancellationToken ct)
    {
        var (success, message, task) = await _tasniflowService.ToggleTaskTimerAsync(CurrentUserId, input.Id, ct);
        return Json(new { success, message, task });
    }

    [HttpPost]
    public async Task<IActionResult> AdjustTaskProgress([FromBody] TasniflowProgressInput input, CancellationToken ct)
    {
        var (success, message, task) = await _tasniflowService.AdjustTaskProgressAsync(CurrentUserId, input.Id, input.Delta, ct);
        return Json(new { success, message, task });
    }

    [HttpPost]
    public async Task<IActionResult> DeleteTask([FromBody] TasniflowIdInput input, CancellationToken ct)
    {
        var (success, message) = await _tasniflowService.DeleteTaskAsync(CurrentUserId, input.Id, ct);
        return Json(new { success, message });
    }

    [HttpPost]
    public async Task<IActionResult> ReorderTasks([FromBody] TasniflowReorderInput input, CancellationToken ct)
    {
        var (success, message) = await _tasniflowService.ReorderTasksAsync(CurrentUserId, input.OrderedIds, ct);
        return Json(new { success, message });
    }

    // ==================== KULLANICI PROFİLİ & AVATAR ====================

    [HttpPost]
    public async Task<IActionResult> UpdateSettings([FromBody] TasniflowProfileSettingsInput input, CancellationToken ct)
    {
        if (!ModelState.IsValid)
            return Json(new { success = false, message = FirstModelError() });

        var (success, message, displayName) = await _tasniflowService.UpdateProfileSettingsAsync(CurrentUserId, input, ct);
        return Json(new { success, message, displayName });
    }

    [HttpPost]
    [RequestSizeLimit(5 * 1024 * 1024)]
    public async Task<IActionResult> UploadAvatar(IFormFile? file, CancellationToken ct)
    {
        if (file == null)
            return Json(new { success = false, message = T("Lütfen bir görsel dosyası seçin.", "Please choose a picture.") });

        var (success, message, avatarUrl) = await _tasniflowService.UpdateAvatarFileAsync(CurrentUserId, file, ct);
        return Json(new { success, message, avatarUrl });
    }

    [HttpPost]
    public async Task<IActionResult> UpdateAvatarUrl([FromBody] TasniflowAvatarUrlInput input, CancellationToken ct)
    {
        if (!ModelState.IsValid)
            return Json(new { success = false, message = FirstModelError() });

        var (success, message, avatarUrl) = await _tasniflowService.UpdateAvatarUrlAsync(CurrentUserId, input.Url, ct);
        return Json(new { success, message, avatarUrl });
    }

    [HttpPost]
    public async Task<IActionResult> RemoveAvatar(CancellationToken ct)
    {
        var (success, message, avatarUrl) = await _tasniflowService.RemoveAvatarAsync(CurrentUserId, ct);
        return Json(new { success, message, avatarUrl });
    }

    [HttpGet]
    public async Task<IActionResult> Avatar(CancellationToken ct)
    {
        var media = await _tasniflowService.GetUserAvatarBytesAsync(CurrentUserId, ct);
        if (media == null)
            return NotFound();

        Response.Headers.CacheControl = "private, max-age=86400";
        return File(media.Value.Bytes, media.Value.ContentType);
    }

    private string FirstModelError()
    {
        return ModelState.Values
            .SelectMany(v => v.Errors)
            .Select(e => e.ErrorMessage)
            .FirstOrDefault() ?? T("Geçersiz form verisi.", "Invalid form data.");
    }
}
