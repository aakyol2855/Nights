using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Nights.Infrastructure.Security;
using Nights.Security;
using Nights.Services.Implementations;

namespace Nights.Areas.Admin.Controllers;

/// <summary>Demo imaj arşivini parça parça alır. İmaj, proje formu kaydedilince kurulur.</summary>
[Area("Admin")]
[Authorize(Policy = Permissions.Admin.Access)]
[Authorize(Policy = Permissions.Projeler.Manage)]
[Authorize(Roles = DivanPermissions.RoleSuperAdmin)]
public class AdminDemoImageController(DemoImageUploads uploads) : CardPackageController(uploads);
