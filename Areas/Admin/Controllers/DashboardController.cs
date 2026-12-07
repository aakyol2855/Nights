using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Nights.Infrastructure.Security;
using Nights.Models.ViewModels;
using Nights.Security;
using Nights.Services.Interfaces;

namespace Nights.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Policy = Permissions.Admin.Access)]
[Authorize(Policy = Permissions.Admin.Read)]
public class DashboardController : Controller
{
    private readonly IMemoryService _memoryService;
    private readonly IProjectService _projectService;
    private readonly IArticleNoteService _articleNoteService;
    private readonly IFlashcardService _flashcardService;
    private readonly IDailyPuzzleService _dailyPuzzleService;
    private readonly ILogger<DashboardController> _logger;

    public DashboardController(
        IMemoryService memoryService,
        IProjectService projectService,
        IArticleNoteService articleNoteService,
        IFlashcardService flashcardService,
        IDailyPuzzleService dailyPuzzleService,
        ILogger<DashboardController> logger)
    {
        _memoryService = memoryService;
        _projectService = projectService;
        _articleNoteService = articleNoteService;
        _flashcardService = flashcardService;
        _dailyPuzzleService = dailyPuzzleService;
        _logger = logger;
    }

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        _logger.LogInformation("[DashboardController] Yönetim paneli özeti görüntülendi.");

        var (pending, approved) = await _memoryService.GetCountsAsync();
        var projectsCount = await _projectService.GetTotalCountAsync();

        // SQL tarafında TOP 5 limitli beklemedeki anılar
        var recentPending = await _memoryService.GetRecentPendingAsync(5);

        ViewBag.PublishedArticlesCount = await _articleNoteService.GetPublishedCountAsync(ct);
        ViewBag.TotalFlashcardsCount = await _flashcardService.GetTotalCountAsync(ct);
        ViewBag.TotalPuzzleSolvesCount = await _dailyPuzzleService.GetTotalAttemptsCountAsync(ct);

        var vm = new AdminDashboardViewModel
        {
            PendingMemoriesCount = pending,
            ApprovedMemoriesCount = approved,
            ProjectsCount = projectsCount,
            RecentPendingMemories = recentPending
        };

        return View(vm);
    }
}
