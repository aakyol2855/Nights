using System.Collections.Concurrent;
using Microsoft.AspNetCore.SignalR;

namespace Nights.Infrastructure.Security;

/// <summary>
/// SignalR çağrıları HTTP hız sınırına takılmaz; bu filtre bağlantı başına çağrı sayısını,
/// ayrıca adres başına açılan oda sayısını sınırlar.
/// </summary>
public sealed class HubThrottleFilter : IHubFilter
{
    private const double CallsPerSecond = 15;
    private const double Burst = 60;
    private const int RoomsPerWindow = 8;
    private const long RoomWindowMs = 5 * 60 * 1000;

    private sealed class Bucket
    {
        public double Tokens = Burst;
        public long LastMs = Environment.TickCount64;
    }

    private static readonly object BucketKey = new();
    private readonly ConcurrentDictionary<string, (int Count, long UntilMs)> _rooms = new(StringComparer.Ordinal);

    public async ValueTask<object?> InvokeMethodAsync(
        HubInvocationContext context,
        Func<HubInvocationContext, ValueTask<object?>> next)
    {
        if (!TryTake(context.Context))
            throw new HubException("Çok hızlı işlem yapıyorsunuz, lütfen biraz bekleyin.");

        if (context.HubMethodName.StartsWith("Create", StringComparison.Ordinal) && !TryOpenRoom(context.Context))
            throw new HubException("Kısa sürede çok fazla oda açtınız, birkaç dakika sonra tekrar deneyin.");

        return await next(context);
    }

    private static bool TryTake(HubCallerContext caller)
    {
        Bucket bucket;
        lock (caller.Items)
        {
            if (!caller.Items.TryGetValue(BucketKey, out var stored))
                caller.Items[BucketKey] = stored = new Bucket();
            bucket = (Bucket)stored!;
        }

        lock (bucket)
        {
            var now = Environment.TickCount64;
            bucket.Tokens = Math.Min(Burst, bucket.Tokens + (now - bucket.LastMs) / 1000d * CallsPerSecond);
            bucket.LastMs = now;
            if (bucket.Tokens < 1) return false;
            bucket.Tokens -= 1;
            return true;
        }
    }

    private bool TryOpenRoom(HubCallerContext caller)
    {
        var now = Environment.TickCount64;
        if (_rooms.Count > 1000)
        {
            foreach (var old in _rooms.Where(r => r.Value.UntilMs < now).Select(r => r.Key))
                _rooms.TryRemove(old, out _);
        }

        var ip = caller.GetHttpContext()?.Connection.RemoteIpAddress?.ToString() ?? "?";
        var entry = _rooms.AddOrUpdate(
            ip,
            _ => (1, now + RoomWindowMs),
            (_, current) => current.UntilMs < now ? (1, now + RoomWindowMs) : (current.Count + 1, current.UntilMs));
        return entry.Count <= RoomsPerWindow;
    }
}
