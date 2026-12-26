using System.Text;
using Nights.Services.Implementations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Nights.Infrastructure.Security;
using Nights.Security;
using Nights.Services.Interfaces;

namespace Nights.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Policy = Permissions.Admin.Access)]
[Authorize(Policy = Permissions.Admin.Read)]
public class AdminAuditLogsController : Controller
{
    private readonly IAuditLogService _auditLogService;
    private readonly IConfiguration _configuration;

    public AdminAuditLogsController(IAuditLogService auditLogService, IConfiguration configuration)
    {
        _auditLogService = auditLogService;
        _configuration = configuration;
    }

    [HttpGet]
    public async Task<IActionResult> Index(
        string? category = null,
        string? level = null,
        string? search = null,
        DateTime? fromDate = null,
        DateTime? toDate = null,
        int page = 1,
        CancellationToken ct = default)
    {
        var filter = new AuditLogFilterDto
        {
            Category = category,
            LogLevel = level,
            Search = search,
            FromDate = fromDate,
            ToDate = toDate,
            Page = page,
            PageSize = 25
        };

        var result = await _auditLogService.GetPagedLogsAsync(filter, ct);
        ViewBag.Filter = filter;
        ViewBag.RetentionDays = _configuration.GetValue<int?>("Maintenance:AuditLogRetentionDays") ?? 30;
        return View(result);
    }

    /// <summary>Ekrandaki filtreye uyan en yeni 5000 kaydı CSV olarak indirir.</summary>
    [HttpGet]
    public async Task<IActionResult> Export(
        string? category = null, string? level = null, string? search = null,
        DateTime? fromDate = null, DateTime? toDate = null, CancellationToken ct = default)
    {
        var result = await _auditLogService.GetPagedLogsAsync(new AuditLogFilterDto
        {
            Category = category, LogLevel = level, Search = search, FromDate = fromDate, ToDate = toDate, PageSize = 5000
        }, ct);

        var csv = new StringBuilder("Zaman (TRT);Kategori;Seviye;Kullanıcı;IP;Özet;Hedef\r\n");
        foreach (var log in result.Items)
        {
            csv.AppendJoin(';', new[]
            {
                AuditLogService.ToTurkeyTime(log.TimestampUtc).ToString("yyyy-MM-dd HH:mm:ss"),
                log.Category, log.LogLevel, log.Username, log.IpAddress, log.Summary, $"{log.TargetEntityType} {log.TargetEntityId}".Trim()
            }.Select(CsvCell)).Append("\r\n");
        }

        // BOM: Excel Türkçe harfleri doğru açsın
        var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv.ToString())).ToArray();
        return File(bytes, "text/csv; charset=utf-8", $"divan-gunluk-{DateTime.UtcNow:yyyy-MM-dd}.csv");
    }

    /// <summary>Hücre formül olarak çalışmasın: günlükte ziyaretçinin yazdığı metinler de var.</summary>
    private static string CsvCell(string? value)
    {
        var text = value ?? string.Empty;
        if (text.Length > 0 && "=+-@\t\r".Contains(text[0])) text = "'" + text;
        return '"' + text.Replace("\"", "\"\"") + '"';
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = Permissions.Admin.Maintenance)]
    public async Task<IActionResult> PurgeExpired(CancellationToken ct = default)
    {
        var retentionDays = _configuration.GetValue<int?>("Maintenance:AuditLogRetentionDays") ?? 30;
        var count = await _auditLogService.PurgeOlderThanDaysAsync(retentionDays, ct);
        var performedBy = User.Identity?.Name ?? "SuperAdmin";

        if (count > 0)
        {
            await _auditLogService.LogAsync(
                category: "MaintenanceExecuted",
                summary: $"Sistem günlüğü sayfası üzerinden manuel log budama çalıştırıldı: {count} adet {retentionDays} günden eski denetim kaydı silindi.",
                targetEntityType: "SystemAuditLog",
                logLevel: "Information",
                username: performedBy,
                component: "AdminAuditLogsController",
                ct: ct);
        }

        return Json(new
        {
            success = true,
            count,
            message = count > 0
                ? $"{count} adet {retentionDays} günden eski denetim kaydı başarıyla budandı."
                : $"{retentionDays} günden eski budanacak denetim kaydı bulunamadı."
        });
    }
}
