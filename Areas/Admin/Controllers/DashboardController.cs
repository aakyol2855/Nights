using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Nights.Security;
using Nights.Services.Interfaces;

namespace Nights.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Policy = Permissions.Admin.Access)]
[Authorize(Policy = Permissions.Admin.Read)]
public class DashboardController(IAdminOverviewService overview) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct) => View(await overview.GetOverviewAsync(ct));
}
