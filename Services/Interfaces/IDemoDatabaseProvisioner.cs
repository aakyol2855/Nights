namespace Nights.Services.Interfaces;

public sealed class DemoDatabaseProvisionResult
{
    public bool Success { get; init; }
    public bool CreatedNew { get; init; }
    public bool CreatedNewDatabase { get; init; }
    public bool CreatedNewLogin { get; init; }
    public string DatabaseName { get; init; } = string.Empty;
    public string LoginName { get; init; } = string.Empty;
    public string? ContainerConnectionString { get; init; }
    public string Message { get; init; } = string.Empty;
}

/// <summary>
/// Merkezi MSSQL sunucusu üzerinde her demo projesi için tek seferlik (Create If Not Exists)
/// ve en az yetkili (sadece kendi veritabanına erişebilen) izole veritabanı hazırlama servisi.
/// </summary>
public interface IDemoDatabaseProvisioner
{
    Task<DemoDatabaseProvisionResult> EnsureDemoDatabaseAsync(string slug, bool useSharedDemoNetwork = true, CancellationToken ct = default);
    Task CleanupOrphanedDemoDatabaseAsync(string slug, bool dropDatabase, bool dropLogin, CancellationToken ct = default);
}
