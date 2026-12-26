using Nights.Models.Entities;

namespace Nights.Services.Interfaces;

/// <summary>Yönetim menüsündeki "bekleyen iş" sayıları.</summary>
public sealed record AdminBadges(int PendingMemories, int PendingComments, int UnreadMessages);

public sealed record DayCount(DateOnly Day, int Views, int Visitors);
public sealed record PathCount(string Path, int Views);
public sealed record NamedCount(string Name, int Count);

public sealed class AdminOverview
{
    public required AdminBadges Badges { get; init; }
    public required IReadOnlyList<Memory> RecentPendingMemories { get; init; }

    public int UserCount { get; init; }
    public int LockedUserCount { get; init; }
    public int TwoFactorUserCount { get; init; }
    public int FailedLogins24h { get; init; }
    public required IReadOnlyList<SystemAuditLog> SecurityEvents { get; init; }

    public required IReadOnlyList<DayCount> Visits { get; init; }
    public required IReadOnlyList<PathCount> TopPages { get; init; }

    public required IReadOnlyList<NamedCount> Content { get; init; }
    public required IReadOnlyList<NamedCount> GamesThisWeek { get; init; }

    public long UploadBytes { get; init; }
    public long DiskFreeBytes { get; init; }
    public long MemoryBytes { get; init; }
    public DateTime StartedAtUtc { get; init; }
    public required string Version { get; init; }
}

public interface IAdminOverviewService
{
    Task<AdminBadges> GetBadgesAsync(CancellationToken ct = default);
    Task<AdminOverview> GetOverviewAsync(CancellationToken ct = default);
}
