using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Nights.Infrastructure.Security;
using Nights.Security;
using Nights.Services.Games;

namespace Nights.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Policy = Permissions.Admin.Access)]
[Authorize(Policy = Permissions.Oyunhane.Manage)]
public class AdminGamesController : Controller
{
    private readonly IGameRegistryService _gameRegistry;
    private readonly IGameSettingService _gameSettingService;
    private readonly ISeasonBadgeService _seasonBadgeService;

    public AdminGamesController(
        IGameRegistryService gameRegistry,
        IGameSettingService gameSettingService,
        ISeasonBadgeService seasonBadgeService)
    {
        _gameRegistry = gameRegistry;
        _gameSettingService = gameSettingService;
        _seasonBadgeService = seasonBadgeService;
    }

    public sealed class AdminGameSettingItemViewModel
    {
        public IGameModule Module { get; init; } = null!;
        public EffectiveGameSettingDto Setting { get; init; } = null!;
    }

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var modules = _gameRegistry.GetAllGames();
        var settingsMap = await _gameSettingService.GetAllEffectiveSettingsAsync(ct);

        var items = modules.Select(m => new AdminGameSettingItemViewModel
        {
            Module = m,
            Setting = settingsMap.GetValueOrDefault(m.Slug) ?? new EffectiveGameSettingDto
            {
                GameSlug = m.Slug,
                IsEnabled = m.IsActive,
                BaseTop1Points = m.DefaultTop1Points,
                DifficultyMultipliers = m.Difficulties.ToDictionary(d => d.Key, d => d.Multiplier, StringComparer.OrdinalIgnoreCase),
                UpdatedAtUtc = DateTime.UtcNow
            }
        }).ToList();

        ViewBag.SeasonBadges = await _seasonBadgeService.GetRecentBadgesAsync(15, ct);
        ViewBag.CurrentMonthKey = DateTime.UtcNow.ToString("yyyy-MM", CultureInfo.InvariantCulture);
        ViewBag.CurrentWeekKey = $"{ISOWeek.GetYear(DateTime.UtcNow)}-W{ISOWeek.GetWeekOfYear(DateTime.UtcNow):D2}";
        return View(items);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CloseSeason(
        string seasonKey,
        string periodType,
        string gameSlug,
        string badgeTitle,
        CancellationToken ct)
    {
        var (success, message, _) = await _seasonBadgeService.CloseSeasonAndAwardChampionAsync(
            seasonKey, periodType, gameSlug, badgeTitle, User.Identity?.Name, ct);

        if (success) TempData["SuccessMessage"] = message;
        else TempData["ErrorMessage"] = message;

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RevokeBadge(int badgeId, CancellationToken ct)
    {
        var (success, message) = await _seasonBadgeService.SoftDeleteBadgeAsync(badgeId, User.Identity?.Name, ct);
        if (success) TempData["SuccessMessage"] = message;
        else TempData["ErrorMessage"] = message;

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Update(
        string gameSlug,
        bool isEnabled,
        int baseTop1Points,
        Dictionary<string, string>? multipliers,
        CancellationToken ct)
    {
        var parsedMultipliers = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        if (multipliers != null)
        {
            foreach (var kv in multipliers)
            {
                if (string.IsNullOrWhiteSpace(kv.Key) || string.IsNullOrWhiteSpace(kv.Value))
                    continue;

                var normalized = kv.Value.Trim().Replace(',', '.');
                if (double.TryParse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture, out var val))
                {
                    parsedMultipliers[kv.Key.Trim()] = val;
                }
            }
        }

        var remoteIp = HttpContext.Connection.RemoteIpAddress?.ToString();
        var (success, message) = await _gameSettingService.UpdateGameSettingAsync(
            gameSlug,
            isEnabled,
            baseTop1Points,
            parsedMultipliers,
            User.Identity?.Name,
            remoteIp,
            ct);

        if (success)
        {
            TempData["SuccessMessage"] = message;
        }
        else
        {
            TempData["ErrorMessage"] = message;
        }

        return RedirectToAction(nameof(Index));
    }
}
