using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Nights.Data;
using Nights.Infrastructure.Security;
using Nights.Services.Interfaces;

namespace Nights.Services.Implementations;

public sealed partial class MaintenanceService : IMaintenanceService
{
    [GeneratedRegex(@"^divan-demo-[a-zA-Z0-9._-]{1,95}$")]
    private static partial Regex SafeDemoContainerNameRegex();
    private readonly ApplicationDbContext _context;
    private readonly IWebHostEnvironment _env;
    private readonly IMemoryCache _cache;
    private readonly IDockerOrchestratorService _orchestrator;
    private readonly IAuditLogService _auditLogService;
    private readonly IConfiguration _configuration;
    private readonly ILogger<MaintenanceService> _logger;

    private readonly string _uploadsBase;
    private readonly string _tempImagesPath;
    private readonly string _cliPath;
    private readonly string _sharedNetworkName;

    public MaintenanceService(
        ApplicationDbContext context,
        IWebHostEnvironment env,
        IMemoryCache cache,
        IDockerOrchestratorService orchestrator,
        IAuditLogService auditLogService,
        IConfiguration configuration,
        ILogger<MaintenanceService> logger)
    {
        _context = context;
        _env = env;
        _cache = cache;
        _orchestrator = orchestrator;
        _auditLogService = auditLogService;
        _configuration = configuration;
        _logger = logger;

        _uploadsBase = Path.GetFullPath(Path.Combine(_env.ContentRootPath, "Storage", "uploads"));
        _tempImagesPath = Path.GetFullPath(Path.Combine(_env.ContentRootPath, "Storage", "temp-images"));
        _cliPath = ContainerCliHelper.ResolveSafeCliPath(configuration["DemoOrchestrator:ContainerCli"]);
        _sharedNetworkName = ContainerCliHelper.ValidateNetworkName(configuration["DemoOrchestrator:SharedNetworkName"]);
    }

    public async Task<MaintenanceDiagnosticsDto> GetDiagnosticsAsync(CancellationToken ct = default)
    {
        var orphanFiles = await ScanOrphanFilesAsync(ct);
        var podmanHealth = await CheckPodmanHealthAsync(ct);
        var dbStats = await GetDatabaseStatsAsync(ct);

        return new MaintenanceDiagnosticsDto
        {
            OrphanFiles = orphanFiles,
            PodmanHealth = podmanHealth,
            DatabaseStats = dbStats,
            GeneratedAtUtc = DateTime.UtcNow
        };
    }

    public async Task<(int DeletedCount, long FreedBytes)> CleanOrphanFilesAsync(string performedBy, CancellationToken ct = default)
    {
        var orphans = await ScanOrphanFilesAsync(ct);
        var deleted = 0;
        long freedBytes = 0;

        foreach (var item in orphans)
        {
            var fullPath = ResolveOrphanFilePath(item.Folder, item.FileName);
            if (fullPath != null && File.Exists(fullPath))
            {
                try
                {
                    var len = new FileInfo(fullPath).Length;
                    File.Delete(fullPath);
                    deleted++;
                    freedBytes += len;
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "[MaintenanceService] Yetim dosya silinemedi: {Path}", fullPath);
                }
            }
        }

        await _auditLogService.LogAsync(
            category: "MaintenanceExecuted",
            summary: $"Yetim dosya temizliği çalıştırıldı: {deleted} sahipsiz dosya silindi ({FormatBytes(freedBytes)} alan kazanıldı).",
            targetEntityType: "Storage",
            logLevel: "Information",
            username: performedBy,
            component: "MaintenanceService",
            ct: ct);

        return (deleted, freedBytes);
    }

    public async Task<int> CleanOrphanContainersAsync(string performedBy, CancellationToken ct = default)
    {
        var cleaned = await _orchestrator.CleanupOrphanedContainersExceptActiveAsync(ct);

        await _auditLogService.LogAsync(
            category: "MaintenanceExecuted",
            summary: $"Yetim Podman/Docker container temizliği çalıştırıldı. Temizlenen yetim container sayısı: {cleaned}.",
            targetEntityType: "Container",
            logLevel: "Information",
            username: performedBy,
            component: "MaintenanceService",
            ct: ct);

        return cleaned;
    }

    public async Task PurgeMemoryCacheAsync(string performedBy, CancellationToken ct = default)
    {
        if (_cache is MemoryCache concreteCache)
        {
            concreteCache.Compact(1.0);
        }

        // Bilinen tüm anahtarları ayrıca temizle
        _cache.Remove("cache_approved_memories");
        _cache.Remove("cache_active_projects");
        _cache.Remove("cache_featured_projects_3");
        _cache.Remove("sys_health_stats_v1");
        _cache.Remove("site_settings_cache");

        // Versiyonlu not önbelleğini sıfırla
        var currentVer = _cache.TryGetValue("cache_notes_version", out int ver) ? ver : 1;
        _cache.Set("cache_notes_version", currentVer + 1);

        await _auditLogService.LogAsync(
            category: "MaintenanceExecuted",
            summary: "Tüm IMemoryCache önbellek anahtarları tek tıkla sıfırlandı (Cache Purge).",
            targetEntityType: "MemoryCache",
            logLevel: "Information",
            username: performedBy,
            component: "MaintenanceService",
            ct: ct);
    }

    public async Task<int> PurgeExpiredAuditLogsAsync(string performedBy, CancellationToken ct = default)
    {
        var retentionDays = _configuration.GetValue<int?>("Maintenance:AuditLogRetentionDays") ?? 30;
        var purged = await _auditLogService.PurgeOlderThanDaysAsync(retentionDays, ct);
        if (purged > 0)
        {
            await _auditLogService.LogAsync(
                category: "MaintenanceExecuted",
                summary: $"Manuel denetim günlüğü temizliği çalıştırıldı: {purged} adet {retentionDays} günden eski log budandı.",
                targetEntityType: "SystemAuditLog",
                logLevel: "Information",
                username: performedBy,
                component: "MaintenanceService",
                ct: ct);
        }
        return purged;
    }

    private async Task<List<OrphanFileItemDto>> ScanOrphanFilesAsync(CancellationToken ct)
    {
        var result = new List<OrphanFileItemDto>();

        // Çöp kutusundakiler dahil DB'de referansı olan tüm dosya adlarını çek
        var referencedFiles = await _context.Memories
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Select(m => m.ImageFileName)
            .ToListAsync(ct);

        var articleScanFiles = await _context.ArticleNotes
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(a => a.OptionalScanImagePath != null && a.OptionalScanImagePath != "")
            .Select(a => a.OptionalScanImagePath!)
            .ToListAsync(ct);

        var referencedSet = new HashSet<string>(
            referencedFiles.Concat(articleScanFiles).Where(f => !string.IsNullOrWhiteSpace(f)).Select(Path.GetFileName)!,
            StringComparer.OrdinalIgnoreCase);

        foreach (var folder in new[] { "pending", "approved", "trash" })
        {
            var dir = Path.Combine(_uploadsBase, folder);
            if (!Directory.Exists(dir)) continue;

            foreach (var filePath in Directory.EnumerateFiles(dir))
            {
                var fileName = Path.GetFileName(filePath);
                if (fileName.Equals(".gitkeep", StringComparison.OrdinalIgnoreCase)) continue;
                if (!referencedSet.Contains(fileName))
                {
                    var fi = new FileInfo(filePath);
                    result.Add(new OrphanFileItemDto
                    {
                        Folder = $"uploads/{folder}",
                        FileName = fileName,
                        SizeBytes = fi.Length,
                        LastWriteUtc = fi.LastWriteTimeUtc
                    });
                }
            }
        }

        // Geçici .tar artıkları (temp-images altında 10 dakikadan eski dosyalar)
        if (Directory.Exists(_tempImagesPath))
        {
            var tempCutoff = DateTime.UtcNow.AddMinutes(-10);
            foreach (var filePath in Directory.EnumerateFiles(_tempImagesPath))
            {
                var fi = new FileInfo(filePath);
                if (fi.Name.Equals(".gitkeep", StringComparison.OrdinalIgnoreCase)) continue;
                if (fi.LastWriteTimeUtc < tempCutoff)
                {
                    result.Add(new OrphanFileItemDto
                    {
                        Folder = "temp-images",
                        FileName = fi.Name,
                        SizeBytes = fi.Length,
                        LastWriteUtc = fi.LastWriteTimeUtc
                    });
                }
            }
        }

        return result.OrderByDescending(f => f.SizeBytes).ToList();
    }

    private string? ResolveOrphanFilePath(string folder, string fileName)
    {
        var safeFile = Path.GetFileName(fileName);
        if (string.IsNullOrWhiteSpace(safeFile) || safeFile is "." or ".." || safeFile.Equals(".gitkeep", StringComparison.OrdinalIgnoreCase))
            return null;

        var targetRoot = folder switch
        {
            "uploads/pending" => Path.GetFullPath(Path.Combine(_uploadsBase, "pending")),
            "uploads/approved" => Path.GetFullPath(Path.Combine(_uploadsBase, "approved")),
            "uploads/trash" => Path.GetFullPath(Path.Combine(_uploadsBase, "trash")),
            "temp-images" => _tempImagesPath,
            _ => null
        };

        if (targetRoot == null) return null;

        var candidate = Path.GetFullPath(Path.Combine(targetRoot, safeFile));
        var rootWithSep = targetRoot.EndsWith(Path.DirectorySeparatorChar)
            ? targetRoot
            : targetRoot + Path.DirectorySeparatorChar;

        return candidate.StartsWith(rootWithSep, StringComparison.Ordinal) ? candidate : null;
    }

    private async Task<PodmanHealthDiagnosticsDto> CheckPodmanHealthAsync(CancellationToken ct)
    {
        var (verCode, verOut, verErr) = await RunCliAsync(new[] { "--version" }, TimeSpan.FromSeconds(5), ct);
        var isAvailable = verCode == 0;
        var versionText = isAvailable ? verOut.Trim() : (string.IsNullOrWhiteSpace(verErr) ? "Erişilemiyor" : verErr.Trim());

        var isNetPresent = false;
        var orphanContainers = new List<string>();
        var demoContainers = new List<DemoContainerInfoDto>();
        if (isAvailable)
        {
            var (netCode, _, _) = await RunCliAsync(new[] { "network", "inspect", _sharedNetworkName }, TimeSpan.FromSeconds(5), ct);
            isNetPresent = netCode == 0;
            orphanContainers = await GetOrphanDemoContainersAsync(ct);
            demoContainers = await GetDemoContainersWithStatsAsync(ct);
        }

        var (diskPercent, diskFree, diskTotal) = GetDiskMetrics();
        var active = _orchestrator.GetCurrentActiveSession();

        return new PodmanHealthDiagnosticsDto
        {
            CliPath = _cliPath,
            IsCliAvailable = isAvailable,
            CliVersion = versionText,
            SharedNetworkName = _sharedNetworkName,
            IsSharedNetworkPresent = isNetPresent,
            OrphanContainers = orphanContainers,
            DemoContainers = demoContainers,
            ActiveDemoName = active?.ContainerName,
            DiskUsagePercent = diskPercent,
            DiskFreeFormatted = diskFree,
            DiskTotalFormatted = diskTotal
        };
    }

    public async Task<(bool Success, string Message)> ControlDemoContainerAsync(string containerName, string actionType, string performedBy, CancellationToken ct = default)
    {
        var cleanName = (containerName ?? string.Empty).Trim();
        if (!SafeDemoContainerNameRegex().IsMatch(cleanName))
            return (false, "Geçersiz veya yetkisiz konteyner adı (yalnızca divan-demo-* yönetilebilir).");

        var act = (actionType ?? string.Empty).Trim().ToLowerInvariant();
        string[] cliArgs;
        string actionTr;

        switch (act)
        {
            case "start":
                cliArgs = ["start", cleanName];
                actionTr = "başlatıldı";
                break;
            case "stop":
                cliArgs = ["stop", "-t", "5", cleanName];
                actionTr = "durduruldu";
                break;
            case "remove":
                cliArgs = ["rm", "-f", cleanName];
                actionTr = "kalıcı olarak silindi";
                break;
            default:
                return (false, "Geçersiz konteyner işlemi.");
        }

        var (exitCode, _, stderr) = await RunCliAsync(cliArgs, TimeSpan.FromSeconds(20), ct);
        if (exitCode != 0)
        {
            if (act is "stop" or "remove")
            {
                await _orchestrator.InvalidateSessionIfMatchesAsync(cleanName, $"AdminMaintenance:{act}", ct);
            }
            var errMsg = string.IsNullOrWhiteSpace(stderr) ? "Konteyner komutu başarısız oldu." : ContainerCliHelper.SanitizeSensitiveOutput(stderr.Trim());
            return (false, $"'{cleanName}' işlemi başarısız: {errMsg}");
        }

        if (act is "stop" or "remove")
        {
            await _orchestrator.InvalidateSessionIfMatchesAsync(cleanName, $"AdminMaintenance:{act}", ct);
        }

        await _auditLogService.LogAsync(
            category: "MaintenanceExecuted",
            summary: $"Demo konteyner yönetimi: '{cleanName}' {actionTr}.",
            targetEntityType: "Container",
            targetEntityId: cleanName,
            logLevel: act == "remove" ? "Warning" : "Information",
            username: performedBy,
            component: "MaintenanceService",
            ct: ct);

        return (true, $"'{cleanName}' konteyneri başarıyla {actionTr}.");
    }

    private async Task<List<DemoContainerInfoDto>> GetDemoContainersWithStatsAsync(CancellationToken ct)
    {
        var (code, stdout, _) = await RunCliAsync(
            new[] { "ps", "-a", "--filter", "name=divan-demo-", "--format", "{{.Names}}|{{.Status}}|{{.State}}" },
            TimeSpan.FromSeconds(8),
            ct);

        if (code != 0 || string.IsNullOrWhiteSpace(stdout))
            return new List<DemoContainerInfoDto>();

        var statsMap = new Dictionary<string, (string Cpu, string Mem)>(StringComparer.OrdinalIgnoreCase);
        var (stCode, stOut, _) = await RunCliAsync(
            new[] { "stats", "--no-stream", "--format", "{{.Name}}|{{.CPUPerc}}|{{.MemUsage}}" },
            TimeSpan.FromSeconds(6),
            ct);

        if (stCode == 0 && !string.IsNullOrWhiteSpace(stOut))
        {
            foreach (var line in stOut.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var parts = line.Split('|');
                if (parts.Length >= 3)
                {
                    statsMap[parts[0].Trim()] = (parts[1].Trim(), parts[2].Trim());
                }
            }
        }

        var result = new List<DemoContainerInfoDto>();
        foreach (var line in stdout.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var parts = line.Split('|');
            if (parts.Length < 2) continue;

            var name = parts[0].Trim();
            var status = parts[1].Trim();
            var state = parts.Length >= 3 ? parts[2].Trim() : status;
            var isRunning = state.Equals("running", StringComparison.OrdinalIgnoreCase) ||
                            status.StartsWith("Up ", StringComparison.OrdinalIgnoreCase);

            statsMap.TryGetValue(name, out var st);
            result.Add(new DemoContainerInfoDto
            {
                Name = name,
                Status = status,
                IsRunning = isRunning,
                CpuPercent = isRunning && !string.IsNullOrWhiteSpace(st.Cpu) ? st.Cpu : "-",
                MemUsage = isRunning && !string.IsNullOrWhiteSpace(st.Mem) ? st.Mem : "-"
            });
        }

        return result.OrderByDescending(c => c.IsRunning).ThenBy(c => c.Name).ToList();
    }

    private async Task<List<string>> GetOrphanDemoContainersAsync(CancellationToken ct)
    {
        var (code, stdout, _) = await RunCliAsync(
            new[] { "ps", "-a", "--filter", "name=divan-demo-", "--format", "{{.Names}} ({{.Status}})" },
            TimeSpan.FromSeconds(8),
            ct);

        if (code != 0 || string.IsNullOrWhiteSpace(stdout))
            return new List<string>();

        var activeName = _orchestrator.GetCurrentActiveSession()?.ContainerName;
        var lines = stdout.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        return lines
            .Where(line => string.IsNullOrWhiteSpace(activeName) || !line.StartsWith(activeName + " ", StringComparison.OrdinalIgnoreCase))
            .ToList();
    }

    private async Task<DatabaseStatsDto> GetDatabaseStatsAsync(CancellationToken ct)
    {
        var activeMemories = await _context.Memories.AsNoTracking().CountAsync(ct);
        var activeProjects = await _context.Projects.AsNoTracking().CountAsync(ct);
        var activeNotes = await _context.Notes.AsNoTracking().CountAsync(ct);
        var auditLogs = await _context.SystemAuditLogs.AsNoTracking().CountAsync(ct);
        var demoSessions = await _context.ActiveDemoSessions.IgnoreQueryFilters().AsNoTracking().CountAsync(ct);

        var trashMem = await _context.Memories.IgnoreQueryFilters().AsNoTracking().CountAsync(m => m.IsDeleted, ct);
        var trashProj = await _context.Projects.IgnoreQueryFilters().AsNoTracking().CountAsync(p => p.IsDeleted, ct);
        var trashNote = await _context.Notes.IgnoreQueryFilters().AsNoTracking().CountAsync(n => n.IsDeleted, ct);

        var dbSize = await GetSqlServerDatabaseSizeAsync(ct);

        return new DatabaseStatsDto
        {
            ActiveMemories = activeMemories,
            ActiveProjects = activeProjects,
            ActiveNotes = activeNotes,
            TotalTrashItems = trashMem + trashProj + trashNote,
            TotalAuditLogs = auditLogs,
            TotalDemoSessions = demoSessions,
            DatabaseSizeFormatted = dbSize
        };
    }

    private async Task<string> GetSqlServerDatabaseSizeAsync(CancellationToken ct)
    {
        try
        {
            var conn = _context.Database.GetDbConnection();
            var shouldClose = conn.State != System.Data.ConnectionState.Open;
            if (shouldClose) await conn.OpenAsync(ct);

            try
            {
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT CAST(SUM(size) * 8.0 / 1024.0 AS DECIMAL(10, 2)) FROM sys.database_files";
                var result = await cmd.ExecuteScalarAsync(ct);
                if (result != null && result != DBNull.Value)
                {
                    return $"{result} MB";
                }
            }
            finally
            {
                if (shouldClose) await conn.CloseAsync();
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "[MaintenanceService] Veritabanı boyutu okunamadı.");
        }
        return "Bilinmiyor";
    }

    private (double percent, string free, string total) GetDiskMetrics()
    {
        try
        {
            var root = Path.GetPathRoot(_env.ContentRootPath) ?? "/";
            var drive = new DriveInfo(root);
            if (drive.IsReady && drive.TotalSize > 0)
            {
                var used = drive.TotalSize - drive.AvailableFreeSpace;
                var pct = Math.Round((double)used / drive.TotalSize * 100.0, 1);
                return (pct, FormatBytes(drive.AvailableFreeSpace), FormatBytes(drive.TotalSize));
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "[MaintenanceService] Disk metrikleri okunamadı.");
        }
        return (0, "-", "-");
    }

    private Task<(int ExitCode, string Stdout, string Stderr)> RunCliAsync(
        IEnumerable<string> arguments, TimeSpan timeout, CancellationToken ct)
        => ContainerCliHelper.RunAsync(_cliPath, arguments, timeout, ct);

    private static string FormatBytes(long bytes)
    {
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        double value = bytes;
        var idx = 0;
        while (value >= 1024 && idx < units.Length - 1)
        {
            value /= 1024;
            idx++;
        }
        return $"{value:0.##} {units[idx]}";
    }
}
