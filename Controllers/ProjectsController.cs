using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Nights.Services.Interfaces;

namespace Nights.Controllers;

public class ProjectsController : Controller
{
    private readonly IProjectService _projectService;
    private readonly ILogger<ProjectsController> _logger;

    public ProjectsController(
        IProjectService projectService,
        ILogger<ProjectsController> logger)
    {
        _projectService = projectService;
        _logger = logger;
    }

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        _logger.LogInformation("[ProjectsController] Projeler listesi görüntülendi.");
        var projects = await _projectService.GetActiveProjectsAsync();
        return View(projects);
    }

    [HttpGet]
    public async Task<IActionResult> Detail(int id)
    {
        _logger.LogInformation("[ProjectsController] Proje detayı talep edildi. ProjectId={Id}", id);
        var viewModel = await _projectService.GetProjectDetailViewModelAsync(id);
        if (viewModel == null)
        {
            _logger.LogWarning("[ProjectsController] Proje bulunamadı veya pasif durumda. ProjectId={Id}", id);
            return NotFound();
        }

        var rawDesc = !string.IsNullOrWhiteSpace(viewModel.Project.Summary)
            ? viewModel.Project.Summary
            : viewModel.Project.Description;
        var cleanDesc = string.Join(" ", (rawDesc ?? string.Empty)
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (cleanDesc.Length > 155)
            cleanDesc = cleanDesc[..152].TrimEnd() + "...";

        ViewData["Title"] = viewModel.Project.Title;
        ViewData["MetaDescription"] = cleanDesc;
        ViewData["OgTitle"] = $"{viewModel.Project.Title} — DİVAN Projeler";
        ViewData["OgDescription"] = cleanDesc;
        ViewData["OgType"] = "article";
        if (!string.IsNullOrWhiteSpace(viewModel.Project.ImageUrl))
        {
            ViewData["OgImage"] = viewModel.Project.ImageUrl;
        }

        return View(viewModel);
    }
}
