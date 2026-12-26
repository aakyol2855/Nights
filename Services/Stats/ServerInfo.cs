using System.Diagnostics;
using System.Globalization;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;

namespace Nights.Services.Stats;

public sealed record TemperatureReading(string Name, int Celsius);

public sealed record BatteryReading(int Percent, string Status, int? HealthPercent, int? Cycles, double? Watts);

public sealed record DiskReading(string MountPoint, long TotalBytes, long UsedBytes, long FreeBytes)
{
    // Sistemin kendine ayırdığı alan ne dolu ne boş sayılır; hesap "df" komutundaki gibidir
    public int UsedPercent => ServerInfoReader.Percent(UsedBytes, UsedBytes + FreeBytes);
}

public sealed record NetworkReading(string Name, bool IsUp, long ReceivedBytes, long SentBytes);

/// <summary>Okunamayan bilgi boş kalır; hiçbir alan tahmini değerle doldurulmaz.</summary>
public sealed record ServerInfo
{
    public required DateTime ReadAtUtc { get; init; }
    public required string HostName { get; init; }
    public required string OperatingSystem { get; init; }
    public required string Kernel { get; init; }
    public required string Runtime { get; init; }
    public string? CpuModel { get; init; }
    public int CpuCount { get; init; }
    public int? CpuPercent { get; init; }
    public double[] Load { get; init; } = [];
    public TimeSpan? Uptime { get; init; }
    public TimeSpan SiteUptime { get; init; }
    public long SiteMemoryBytes { get; init; }
    public long MemoryTotal { get; init; }
    public long MemoryUsed { get; init; }
    public long SwapTotal { get; init; }
    public long SwapUsed { get; init; }
    public int? CpuCelsius { get; init; }
    public IReadOnlyList<TemperatureReading> Temperatures { get; init; } = [];
    public bool? OnMainsPower { get; init; }
    public BatteryReading? Battery { get; init; }
    public IReadOnlyList<DiskReading> Disks { get; init; } = [];
    public IReadOnlyList<NetworkReading> Networks { get; init; } = [];
}

/// <summary>
/// Sunucu bilgilerini Linux'un /proc ve /sys dosyalarından okur. Komut çalıştırmaz, root istemez.
/// </summary>
/// <param name="root">Dosyaların okunduğu kök; yalnızca denemelerde değişir.</param>
public sealed class ServerInfoReader(string root = "/")
{
    private const string CpuSensor = "İşlemci";

    public async Task<ServerInfo> ReadAsync(CancellationToken ct = default)
    {
        // İşlemci yüzdesi iki ölçüm arasındaki farktır
        var before = ReadCpuTimes();
        await Task.Delay(250, ct);
        var after = ReadCpuTimes();

        var memory = ReadKeyValues("proc/meminfo", ':');
        long Memory(string key) => memory.TryGetValue(key, out var v) && ParseLong(v.Split(' ')[0]) is { } kb ? kb * 1024 : 0;
        var temperatures = ReadTemperatures();
        var (mains, battery) = ReadPower();
        using var process = Process.GetCurrentProcess();

        return new ServerInfo
        {
            ReadAtUtc = DateTime.UtcNow,
            HostName = Environment.MachineName,
            OperatingSystem = ReadKeyValues("etc/os-release", '=').GetValueOrDefault("PRETTY_NAME")?.Trim('"') ?? RuntimeInformation.OSDescription,
            Kernel = Environment.OSVersion.Version.ToString(),
            Runtime = RuntimeInformation.FrameworkDescription,
            CpuModel = ReadLines("proc/cpuinfo").FirstOrDefault(l => l.StartsWith("model name", StringComparison.Ordinal))?.Split(':', 2)[1].Trim(),
            CpuCount = Environment.ProcessorCount,
            CpuPercent = before is { } b && after is { } a && a.Total > b.Total ? Percent(a.Busy - b.Busy, a.Total - b.Total) : null,
            Load = [.. (ReadText("proc/loadavg") ?? "").Split(' ').Take(3).Select(ParseDouble).OfType<double>()],
            Uptime = ParseDouble((ReadText("proc/uptime") ?? "").Split(' ')[0]) is { } seconds ? TimeSpan.FromSeconds(seconds) : null,
            SiteUptime = DateTime.Now - process.StartTime,
            SiteMemoryBytes = process.WorkingSet64,
            MemoryTotal = Memory("MemTotal"),
            MemoryUsed = Memory("MemTotal") - Memory("MemAvailable"),
            SwapTotal = Memory("SwapTotal"),
            SwapUsed = Memory("SwapTotal") - Memory("SwapFree"),
            CpuCelsius = temperatures.FirstOrDefault(t => t.Name == CpuSensor)?.Celsius,
            Temperatures = temperatures,
            OnMainsPower = mains,
            Battery = battery,
            Disks = ReadDisks(),
            Networks = ReadNetworks()
        };
    }

    public static int Percent(long part, long whole) =>
        whole <= 0 ? 0 : (int)Math.Clamp(Math.Round(part * 100.0 / whole), 0, 100);

    private (long Busy, long Total)? ReadCpuTimes()
    {
        var fields = ReadLines("proc/stat").FirstOrDefault()?.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (fields is not { Length: > 8 } || fields[0] != "cpu") return null;
        // user nice system idle iowait irq softirq steal; sonraki "guest" süreleri user içinde zaten sayılır
        var times = fields[1..9].Select(f => ParseLong(f) ?? 0).ToArray();
        var total = times.Sum();
        return (total - times[3] - times[4], total);
    }

    private List<TemperatureReading> ReadTemperatures()
    {
        var readings = new List<TemperatureReading>();
        foreach (var chip in Directories("sys/class/hwmon"))
        {
            // Kapalı ekran kartı gibi aygıtların dosyası durur ama okunamaz
            var values = Files(chip, "temp*_input")
                .Select(f => ParseLong(ReadText(f)))
                .OfType<long>()
                .Select(v => (int)Math.Round(v / 1000.0))
                .Where(v => v is > 0 and < 150)
                .ToList();
            if (values.Count > 0)
                readings.Add(new(SensorName(ReadText(Path.Combine(chip, "name")) ?? "?"), values.Max()));
        }
        return [.. readings
            .GroupBy(r => r.Name)
            .Select(g => g.MaxBy(r => r.Celsius)!)
            .OrderByDescending(r => r.Name == CpuSensor)
            .ThenBy(r => r.Name, StringComparer.CurrentCulture)];
    }

    private static string SensorName(string chip) => chip switch
    {
        "coretemp" or "k10temp" or "zenpower" => CpuSensor,
        "acpitz" => "Anakart",
        "nvme" or "drivetemp" => "Disk",
        "radeon" or "amdgpu" or "nouveau" => "Ekran kartı",
        _ when chip.StartsWith("iwlwifi", StringComparison.Ordinal) => "Wi-Fi",
        _ when chip.StartsWith("pch_", StringComparison.Ordinal) => "Yonga seti",
        _ => chip
    };

    private (bool? Mains, BatteryReading? Battery) ReadPower()
    {
        bool? mains = null;
        BatteryReading? battery = null;
        foreach (var supply in Directories("sys/class/power_supply"))
        {
            string? Text(string file) => ReadText(Path.Combine(supply, file));
            long? Number(string file) => ParseLong(Text(file));

            if (Text("type") == "Mains")
                mains = mains == true || Number("online") == 1;
            // "Device": klavye, fare gibi aygıtların kendi pili
            else if (Text("type") == "Battery" && Text("scope") != "Device" && battery is null && Number("capacity") is { } capacity)
            {
                // Bazı pil sürücüleri enerjiyi (µWh), bazıları yükü (µAh) bildirir
                var full = Number("energy_full") ?? Number("charge_full");
                var design = Number("energy_full_design") ?? Number("charge_full_design");
                var microwatts = Number("power_now") ?? (Number("current_now") * Number("voltage_now") / 1_000_000);
                var status = Text("status") switch
                {
                    "Full" => "Dolu",
                    "Charging" => "Şarj oluyor",
                    "Discharging" => "Pilden çalışıyor",
                    "Not charging" => "Takılı, şarj olmuyor",
                    _ => "Bilinmiyor"
                };
                battery = new(
                    (int)Math.Clamp(capacity, 0, 100),
                    status,
                    full > 0 && design > 0 ? Percent(full.Value, design.Value) : null,
                    // Sayacı olmayan piller 0 bildirir
                    Number("cycle_count") is > 0 and var cycles ? (int)cycles : null,
                    microwatts is { } w && w != 0 ? Math.Abs(w) / 1_000_000.0 : null);
            }
        }
        return (mains, battery);
    }

    private List<DiskReading> ReadDisks()
    {
        var disks = new List<DiskReading>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var line in ReadLines("proc/mounts"))
        {
            var fields = line.Split(' ');
            if (fields.Length < 3 || !fields[0].StartsWith("/dev/", StringComparison.Ordinal) || fields[0].StartsWith("/dev/loop", StringComparison.Ordinal) || !seen.Add(fields[0]))
                continue;
            try
            {
                var mount = fields[1].Replace("\\040", " ");
                var drive = new DriveInfo(mount);
                if (drive.TotalSize > 0) disks.Add(new(mount, drive.TotalSize, drive.TotalSize - drive.TotalFreeSpace, drive.AvailableFreeSpace));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { }
        }
        return disks;
    }

    private static List<NetworkReading> ReadNetworks()
    {
        var result = new List<NetworkReading>();
        foreach (var card in NetworkInterface.GetAllNetworkInterfaces())
        {
            // Konteynerlerin sanal kartları listeyi doldurmasın
            if (card.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                card.Name.StartsWith("veth", StringComparison.Ordinal) || card.Name.StartsWith("br-", StringComparison.Ordinal) ||
                card.Name.StartsWith("podman", StringComparison.Ordinal) || card.Name.StartsWith("docker", StringComparison.Ordinal))
                continue;
            try
            {
                var stats = card.GetIPStatistics();
                var name = card.Name switch
                {
                    "tailscale0" => "Tailscale",
                    ['w', 'l', ..] => "Wi-Fi",
                    ['e', 'n' or 't', ..] => "Kablolu ağ",
                    _ => card.Name
                };
                // Tailscale gibi tünellerde Linux durumu "Unknown" bildirir
                result.Add(new(name, card.OperationalStatus is OperationalStatus.Up or OperationalStatus.Unknown, stats.BytesReceived, stats.BytesSent));
            }
            catch (NetworkInformationException) { }
        }
        return [.. result.OrderByDescending(n => n.IsUp).ThenBy(n => n.Name, StringComparer.CurrentCulture)];
    }

    private string? ReadText(string path)
    {
        try { return File.ReadAllText(Path.Combine(root, path)).Trim(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    private string[] ReadLines(string path) => ReadText(path)?.Split('\n') ?? [];

    private Dictionary<string, string> ReadKeyValues(string path, char separator) =>
        ReadLines(path)
            .Select(l => l.Split(separator, 2, StringSplitOptions.TrimEntries))
            .Where(p => p.Length == 2)
            .GroupBy(p => p[0], StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First()[1], StringComparer.Ordinal);

    private string[] Directories(string path)
    {
        try { return [.. Directory.GetDirectories(Path.Combine(root, path)).Order(StringComparer.Ordinal)]; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }

    private static string[] Files(string directory, string pattern)
    {
        try { return Directory.GetFiles(directory, pattern); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }

    private static long? ParseLong(string? text) =>
        long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : null;

    private static double? ParseDouble(string? text) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : null;
}
