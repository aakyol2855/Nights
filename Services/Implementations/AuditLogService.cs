using System.Net;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Nights.Data;
using Nights.Models.Entities;
using Nights.Services.Interfaces;

namespace Nights.Services.Implementations;

public sealed partial class AuditLogService : IAuditLogService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly ILogger<AuditLogService> _logger;

    public static readonly TimeZoneInfo TurkeyTimeZone = ResolveTurkeyTimeZone();

    private static TimeZoneInfo ResolveTurkeyTimeZone()
    {
        foreach (var id in new[] { "Europe/Istanbul", "Turkey Standard Time" })
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
            catch (TimeZoneNotFoundException) { }
            catch (InvalidTimeZoneException) { }
        }
        return TimeZoneInfo.CreateCustomTimeZone("TRT", TimeSpan.FromHours(3), "Turkey Time", "Turkey Time");
    }

    public static DateTime ToTurkeyTime(DateTime utcTime)
    {
        var utc = utcTime.Kind == DateTimeKind.Utc
            ? utcTime
            : DateTime.SpecifyKind(utcTime, DateTimeKind.Utc);
        return TimeZoneInfo.ConvertTimeFromUtc(utc, TurkeyTimeZone);
    }

    [GeneratedRegex(@"(?i)(password|parola|sifre|turnstiletoken|token|secret|secret_key|api_key|auth_token|cookie)\s*[:=]\s*([^\s,;]+)")]
    private static partial Regex SensitiveParamRegex();

    [GeneratedRegex(@"(?i)bearer\s+([a-zA-Z0-9_\-\.]+)")]
    private static partial Regex BearerTokenRegex();

    private static readonly List<string> DefaultCategories =
    [
        "MemorySubmitted",
        "MemoryApproved",
        "MemoryRejected",
        "NoteCreated",
        "NoteUpdated",
        "NoteDeleted",
        "ItemSoftDeleted",
        "ItemRestored",
        "ItemHardDeleted",
        "DemoStarted",
        "DemoStopped",
        "AdminLoginSuccess",
        "AdminLoginFailed",
        "UserRegistered",
        "UserLoginSuccess",
        "UserLoginFailed",
        "UserLogout",
        "PasswordResetRequested",
        "PasswordResetCompleted",
        "PermissionUpdated",
        "RoleAssigned",
        "PermissionsUpdated",
        "MaintenanceExecuted",
        "SecurityWarning"
    ];

    public AuditLogService(
        IServiceScopeFactory scopeFactory,
        IHttpContextAccessor httpContextAccessor,
        ILogger<AuditLogService> logger)
    {
        _scopeFactory = scopeFactory;
        _httpContextAccessor = httpContextAccessor;
        _logger = logger;
    }

    /// <summary>Panelde girilen Türkiye saatini UTC'ye çevirir.</summary>
    public static DateTime FromTurkeyTime(DateTime local)
        => TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), TurkeyTimeZone);

    public async Task LogAsync(
        string category,
        string summary,
        string? targetEntityType = null,
        string? targetEntityId = null,
        string logLevel = "Information",
        string? username = null,
        string? ipAddress = null,
        string component = "System",
        CancellationToken ct = default)
    {
        try
        {
            var httpContext = _httpContextAccessor.HttpContext;
            var resolvedUser = ResolveUser(httpContext, username);
            var resolvedIp = ResolveClientIp(httpContext, ipAddress);
            var safeSummary = SanitizeSummary(summary);

            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            var entry = new SystemAuditLog
            {
                TimestampUtc = DateTime.UtcNow,
                Category = string.IsNullOrWhiteSpace(category) ? "General" : category.Trim()[..Math.Min(category.Trim().Length, 80)],
                LogLevel = string.IsNullOrWhiteSpace(logLevel) ? "Information" : logLevel.Trim()[..Math.Min(logLevel.Trim().Length, 30)],
                Username = resolvedUser[..Math.Min(resolvedUser.Length, 150)],
                TargetEntityType = string.IsNullOrWhiteSpace(targetEntityType) ? null : targetEntityType.Trim()[..Math.Min(targetEntityType.Trim().Length, 60)],
                TargetEntityId = string.IsNullOrWhiteSpace(targetEntityId) ? null : targetEntityId.Trim()[..Math.Min(targetEntityId.Trim().Length, 80)],
                Summary = safeSummary,
                IpAddress = resolvedIp[..Math.Min(resolvedIp.Length, 64)],
                Component = string.IsNullOrWhiteSpace(component) ? "System" : component.Trim()[..Math.Min(component.Trim().Length, 80)]
            };

            db.SystemAuditLogs.Add(entry);
            await db.SaveChangesAsync(ct);
        }
        catch (Exception ex)
        {
            // Loglama hatası ana iş akışını asla kesmemelidir
            _logger.LogWarning(ex, "[AuditLogService] Denetim kaydı yazılamadı. Category={Category}", category);
        }
    }

    public async Task<AuditLogPagedResultDto> GetPagedLogsAsync(AuditLogFilterDto filter, CancellationToken ct = default)
    {
        var page = Math.Max(1, filter.Page);
        var pageSize = Math.Clamp(filter.PageSize, 10, 5000);

        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var query = db.SystemAuditLogs.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(filter.Category) && !filter.Category.Equals("All", StringComparison.OrdinalIgnoreCase))
        {
            var cat = filter.Category.Trim();
            query = query.Where(x => x.Category == cat);
        }

        if (!string.IsNullOrWhiteSpace(filter.LogLevel) && !filter.LogLevel.Equals("All", StringComparison.OrdinalIgnoreCase))
        {
            var lvl = filter.LogLevel.Trim();
            query = query.Where(x => x.LogLevel == lvl);
        }

        if (filter.FromDate.HasValue)
        {
            var localStart = DateTime.SpecifyKind(filter.FromDate.Value.Date, DateTimeKind.Unspecified);
            var fromUtc = TimeZoneInfo.ConvertTimeToUtc(localStart, TurkeyTimeZone);
            query = query.Where(x => x.TimestampUtc >= fromUtc);
        }

        if (filter.ToDate.HasValue)
        {
            var localEndExclusive = DateTime.SpecifyKind(filter.ToDate.Value.Date.AddDays(1), DateTimeKind.Unspecified);
            var toExclusiveUtc = TimeZoneInfo.ConvertTimeToUtc(localEndExclusive, TurkeyTimeZone);
            query = query.Where(x => x.TimestampUtc < toExclusiveUtc);
        }

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var term = filter.Search.Trim();
            query = query.Where(x =>
                x.Summary.Contains(term) ||
                x.Username.Contains(term) ||
                x.Category.Contains(term) ||
                x.IpAddress.Contains(term) ||
                x.Component.Contains(term) ||
                (x.TargetEntityId != null && x.TargetEntityId.Contains(term)));
        }

        var totalCount = await query.CountAsync(ct);
        var totalPages = Math.Max(1, (int)Math.Ceiling(totalCount / (double)pageSize));
        if (page > totalPages) page = totalPages;

        var items = await query
            .OrderByDescending(x => x.TimestampUtc)
            .ThenByDescending(x => x.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        // Dinamik ve varsayılan kategorileri birleştir
        var dbCategories = await db.SystemAuditLogs
            .AsNoTracking()
            .Select(x => x.Category)
            .Distinct()
            .ToListAsync(ct);

        var mergedCategories = DefaultCategories
            .Union(dbCategories, StringComparer.OrdinalIgnoreCase)
            .OrderBy(c => c, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return new AuditLogPagedResultDto
        {
            Items = items,
            TotalCount = totalCount,
            Page = page,
            PageSize = pageSize,
            TotalPages = totalPages,
            AvailableCategories = mergedCategories
        };
    }

    public async Task<int> PurgeOlderThanDaysAsync(int retentionDays, CancellationToken ct = default)
    {
        var safeDays = Math.Clamp(retentionDays, 7, 365);
        var thresholdUtc = DateTime.UtcNow.AddDays(-safeDays);

        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var deleted = await db.SystemAuditLogs
            .Where(x => x.TimestampUtc < thresholdUtc)
            .ExecuteDeleteAsync(ct);

        if (deleted > 0)
        {
            _logger.LogInformation("[AuditLogService] {Count} adet {Days} günden eski denetim kaydı budandı (FIFO Güvenlik Kamerası Temizliği).", deleted, safeDays);
        }

        return deleted;
    }

    private static string ResolveUser(HttpContext? httpContext, string? explicitUsername)
    {
        if (!string.IsNullOrWhiteSpace(explicitUsername))
        {
            return explicitUsername.Trim();
        }

        if (httpContext?.User?.Identity?.IsAuthenticated == true)
        {
            var name = httpContext.User.Identity.Name?.Trim() ?? "Kullanıcı";
            var role = httpContext.User.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value?.Trim();
            return !string.IsNullOrWhiteSpace(role)
                ? $"{name} [{role}]"
                : name;
        }

        if (httpContext != null)
        {
            return "Anonim";
        }

        return "System";
    }

    private static string ResolveClientIp(HttpContext? httpContext, string? explicitIp)
    {
        if (!string.IsNullOrWhiteSpace(explicitIp))
        {
            return explicitIp.Trim();
        }

        if (httpContext == null)
        {
            return "127.0.0.1";
        }

        // 1. Cloudflare CF-Connecting-IP başlığı
        if (httpContext.Request.Headers.TryGetValue("CF-Connecting-IP", out var cfIp) &&
            !string.IsNullOrWhiteSpace(cfIp))
        {
            var raw = cfIp.ToString().Trim();
            if (IPAddress.TryParse(raw, out _))
            {
                return raw;
            }
        }

        // 2. X-Forwarded-For başlığı (ilk istemci adresi)
        if (httpContext.Request.Headers.TryGetValue("X-Forwarded-For", out var fwdIp) &&
            !string.IsNullOrWhiteSpace(fwdIp))
        {
            var first = fwdIp.ToString().Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault();
            if (!string.IsNullOrWhiteSpace(first) && IPAddress.TryParse(first, out _))
            {
                return first;
            }
        }

        // 3. RemoteIpAddress (ForwardedHeadersMiddleware tarafından çözülen IP)
        var remote = httpContext.Connection.RemoteIpAddress?.ToString();
        if (!string.IsNullOrWhiteSpace(remote))
        {
            return remote.Trim();
        }

        return "127.0.0.1";
    }

    private static string SanitizeSummary(string? summary)
    {
        if (string.IsNullOrWhiteSpace(summary)) return string.Empty;

        // Parola, token, cookie gibi hassas verilerin loga sızmasını regex ile engelle
        var sanitized = SensitiveParamRegex().Replace(summary, "$1=[REDACTED]");
        sanitized = BearerTokenRegex().Replace(sanitized, "Bearer [REDACTED]");
        sanitized = sanitized.Trim();

        return sanitized.Length > 1000 ? sanitized[..1000] : sanitized;
    }
}
