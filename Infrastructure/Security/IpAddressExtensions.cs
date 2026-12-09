using System.Net;
using System.Net.Sockets;

namespace Nights.Infrastructure.Security;

/// <summary>
/// Tailscale CGNAT, yerel ağ (LAN) ve yerel makine IP kontrolleri.
/// </summary>
public static class IpAddressExtensions
{
    public const string DefaultAllowedLanCidr = "192.168.1.0/24";

    /// <summary>
    /// SEC-03: IP adresinin yalnızca Tailscale CGNAT ağına (100.64.0.0/10),
    /// Loopback'e (127.0.0.0/8, ::1) veya yapılandırmadan okunan yerel LAN alt ağına
    /// (varsayılan 192.168.1.0/24) ait olup olmadığını doğrular.
    /// Geniş 10.0.0.0/8 ve 172.16.0.0/12 (Podman/Docker container ağları) kabul edilmez.
    /// </summary>
    public static bool IsTailscaleOrLocalhost(this IPAddress? ip, string? allowedLanCidr = DefaultAllowedLanCidr)
    {
        if (ip == null) return false;

        // 1. IPv6 veya IPv4 Loopback (127.0.0.0/8, ::1)
        if (IPAddress.IsLoopback(ip)) return true;

        // 2. IPv6 ile haritalanmış IPv4 adresi kontrolü (::ffff:100.x.x.x vb.)
        if (ip.AddressFamily == AddressFamily.InterNetworkV6)
        {
            if (ip.IsIPv4MappedToIPv6)
            {
                ip = ip.MapToIPv4();
                if (IPAddress.IsLoopback(ip)) return true;
            }
            else
            {
                return false;
            }
        }

        var bytes = ip.GetAddressBytes();
        if (bytes.Length != 4) return false;

        // IPv4 Loopback (127.0.0.0/8)
        if (bytes[0] == 127)
            return true;

        // 3. Tailscale CGNAT (100.64.0.0/10): İlk bayt 100, ikinci bayt 64-127 arası
        if (bytes[0] == 100 && (bytes[1] >= 64 && bytes[1] <= 127))
            return true;

        // 4. Yapılandırmadan okunan yerel LAN alt ağı (örn. 192.168.1.0/24)
        if (!string.IsNullOrWhiteSpace(allowedLanCidr) &&
            IPNetwork.TryParse(allowedLanCidr.Trim(), out var lanNetwork) &&
            lanNetwork.BaseAddress.AddressFamily == AddressFamily.InterNetwork &&
            lanNetwork.Contains(ip))
        {
            return true;
        }

        return false;
    }
}
