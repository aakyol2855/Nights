using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Nights.Security;
using Nights.Services.Stats;

namespace Nights.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Policy = Permissions.Admin.Access)]
[Authorize(Policy = Permissions.Admin.Maintenance)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class AdminServerController(ServerInfoReader reader) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct) => View(await reader.ReadAsync(ct));

    /// <summary>Sayfa açıkken birkaç saniyede bir yenilenen bölüm.</summary>
    [HttpGet]
    public async Task<IActionResult> Status(CancellationToken ct) => PartialView("_Status", await reader.ReadAsync(ct));
}
