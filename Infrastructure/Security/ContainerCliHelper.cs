using System.Diagnostics;
using System.Text.RegularExpressions;

namespace Nights.Infrastructure.Security;

/// <summary>
/// Podman / Docker CLI çalıştırma, allowlist doğrulama ve hassas çıktı maskeleme yardımcısı.
/// DockerOrchestratorService ve MaintenanceService arasındaki kod tekrarını kaldırır ve
/// Command Injection / Secret Leakage risklerini merkezi olarak engeller.
/// </summary>
public static partial class ContainerCliHelper
{
    private static readonly HashSet<string> AllowedCliNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "podman",
        "docker"
    };

    private static readonly HashSet<string> AllowedAbsoluteCliPaths = new(StringComparer.Ordinal)
    {
        "/usr/bin/podman",
        "/usr/local/bin/podman",
        "/usr/bin/docker",
        "/usr/local/bin/docker"
    };

    private static readonly HashSet<string> BlockedEnvKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "LD_PRELOAD", "LD_LIBRARY_PATH", "PATH", "HOME", "USER", "SHELL",
        "DOCKER_HOST", "PODMAN_HOST", "CONTAINER_HOST",
        "DOTNET_STARTUP_HOOKS", "COMPLUS_StartupHooks",
        "ASPNETCORE_HOSTINGSTARTUPASSEMBLIES",
        "DBPASS", "NIGHTS_DBPASS", "DB_PASSWORD"
    };

    [GeneratedRegex(@"^[A-Za-z_][A-Za-z0-9_]{0,79}$")]
    private static partial Regex ValidEnvKeyRegex();

    [GeneratedRegex(@"^[a-zA-Z0-9][a-zA-Z0-9._-]{0,63}$")]
    private static partial Regex ValidNetworkNameRegex();

    [GeneratedRegex(@"^\d{2,5}[mMgG]$")]
    private static partial Regex ValidMemoryLimitRegex();

    [GeneratedRegex(@"^\d+(\.\d{1,2})?$")]
    private static partial Regex ValidCpuLimitRegex();

    [GeneratedRegex(@"(?i)(password|pwd|secret|apikey|api_key|token|connectionstring|bearer)\s*([=:])\s*([^\s;,'""]+)")]
    private static partial Regex SensitiveKeyValueRegex();

    public static string ResolveSafeCliPath(string? configured)
    {
        if (!string.IsNullOrWhiteSpace(configured) && !configured.Equals("auto", StringComparison.OrdinalIgnoreCase))
        {
            var trimmed = configured.Trim();
            if (AllowedAbsoluteCliPaths.Contains(trimmed) && File.Exists(trimmed))
            {
                return trimmed;
            }

            if (AllowedCliNames.Contains(trimmed))
            {
                var usrBin = $"/usr/bin/{trimmed.ToLowerInvariant()}";
                if (File.Exists(usrBin)) return usrBin;
                var usrLocal = $"/usr/local/bin/{trimmed.ToLowerInvariant()}";
                if (File.Exists(usrLocal)) return usrLocal;
            }
        }

        if (File.Exists("/usr/bin/podman")) return "/usr/bin/podman";
        if (File.Exists("/usr/local/bin/podman")) return "/usr/local/bin/podman";
        if (File.Exists("/usr/bin/docker")) return "/usr/bin/docker";
        if (File.Exists("/usr/local/bin/docker")) return "/usr/local/bin/docker";

        return "podman";
    }

    public static string ValidateNetworkName(string? configured, string fallback = "divan_demo_net")
    {
        var trimmed = configured?.Trim();
        return !string.IsNullOrWhiteSpace(trimmed) && ValidNetworkNameRegex().IsMatch(trimmed)
            ? trimmed
            : fallback;
    }

    public static string ValidateMemoryLimit(string? configured, string fallback = "512m")
    {
        var trimmed = configured?.Trim();
        return !string.IsNullOrWhiteSpace(trimmed) && ValidMemoryLimitRegex().IsMatch(trimmed)
            ? trimmed
            : fallback;
    }

    public static string ValidateCpuLimit(string? configured, string fallback = "1.0")
    {
        var trimmed = configured?.Trim();
        if (!string.IsNullOrWhiteSpace(trimmed) &&
            ValidCpuLimitRegex().IsMatch(trimmed) &&
            double.TryParse(trimmed, System.Globalization.CultureInfo.InvariantCulture, out var cpus) &&
            cpus is >= 0.1 and <= 4.0)
        {
            return trimmed;
        }
        return fallback;
    }

    public static bool IsSafeEnvironmentVariable(string? key, string? value)
    {
        if (string.IsNullOrWhiteSpace(key) || value == null)
            return false;

        if (!ValidEnvKeyRegex().IsMatch(key) || BlockedEnvKeys.Contains(key))
            return false;

        if (value.Length > 1024)
            return false;

        // Kontrol karakterleri (\0, \r, \n vb.) ve kabuk kaçış risklerini engelle
        foreach (var ch in value)
        {
            if (ch == '\0' || ch == '\r' || ch == '\n' || char.IsControl(ch))
                return false;
        }

        return true;
    }

    public static string SanitizeSensitiveOutput(string? raw, int maxLength = 500)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return string.Empty;
        }

        var masked = SensitiveKeyValueRegex().Replace(raw, "$1$2***REDACTED***");
        if (masked.Length > maxLength)
        {
            masked = masked[^maxLength..];
        }
        return masked.Trim();
    }

    public static async Task<(int ExitCode, string Stdout, string Stderr)> RunAsync(
        string cliPath,
        IEnumerable<string> arguments,
        TimeSpan timeout,
        CancellationToken ct)
    {
        var psi = new ProcessStartInfo
        {
            FileName = cliPath,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };

        foreach (var arg in arguments)
        {
            psi.ArgumentList.Add(arg);
        }

        using var process = new Process { StartInfo = psi };
        try
        {
            process.Start();
        }
        catch (Exception ex)
        {
            return (-1, string.Empty, $"Container CLI çalıştırılamadı: {SanitizeSensitiveOutput(ex.Message, 180)}");
        }

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(timeout);

        var stdoutTask = process.StandardOutput.ReadToEndAsync(timeoutCts.Token);
        var stderrTask = process.StandardError.ReadToEndAsync(timeoutCts.Token);

        try
        {
            await process.WaitForExitAsync(timeoutCts.Token);
            return (process.ExitCode, await stdoutTask, await stderrTask);
        }
        catch (OperationCanceledException)
        {
            try { process.Kill(entireProcessTree: true); } catch { /* ignore */ }
            return (-1, string.Empty, "Container komutu zaman aşımına uğradı.");
        }
    }
}
