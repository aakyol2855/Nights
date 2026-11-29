using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Nights.Infrastructure.Security;
using Nights.Services.Interfaces;

namespace Nights.Services.Implementations;

/// <summary>
/// Enjeksiyona tamamen kapalı, tek seferlik (Create If Not Exists) demo veritabanı hazırlayıcı.
/// - Katı allowlist regex (^[a-z0-9_]{3,40}$) ile veritabanı ve izole kullanıcı adı üretir.
/// - Ana NightsDb veya sistem veritabanlarına yetki vermez; demo kullanıcısı yalnızca kendi Demo_{slug} veritabanında db_owner olur.
/// - Mevcut veritabanı varsa sıfırlamaz/silmez, verileri korur.
/// - sa parolası konteynere ASLA verilmez ve hiçbir parola loglanmaz.
/// </summary>
public sealed partial class DemoDatabaseProvisioner : IDemoDatabaseProvisioner
{
    private readonly IConfiguration _configuration;
    private readonly ILogger<DemoDatabaseProvisioner> _logger;

    [GeneratedRegex(@"^[a-z0-9_]{3,40}$")]
    private static partial Regex SafeDbCoreRegex();

    [GeneratedRegex(@"^[a-zA-Z0-9._,-:]{1,120}$")]
    private static partial Regex SafeSqlHostRegex();

    private static readonly string[] ForbiddenSqlTokens = [";", "'", "\"", "--", "/*", "*/", "[", "]", "\0", "\r", "\n"];

    public DemoDatabaseProvisioner(
        IConfiguration configuration,
        ILogger<DemoDatabaseProvisioner> logger)
    {
        _configuration = configuration;
        _logger = logger;
    }

    public static bool TryBuildSafeIdentifiers(string? rawSlug, out string databaseName, out string loginName)
    {
        databaseName = string.Empty;
        loginName = string.Empty;

        if (string.IsNullOrWhiteSpace(rawSlug))
            return false;

        foreach (var forbidden in ForbiddenSqlTokens)
        {
            if (rawSlug.Contains(forbidden, StringComparison.Ordinal))
                return false;
        }

        var normalized = rawSlug.Trim().ToLowerInvariant().Replace('-', '_');
        if (!SafeDbCoreRegex().IsMatch(normalized))
            return false;

        databaseName = $"Demo_{normalized}";
        loginName = $"demo_usr_{normalized}";
        return true;
    }

    public async Task<DemoDatabaseProvisionResult> EnsureDemoDatabaseAsync(string slug, CancellationToken ct = default)
    {
        if (!TryBuildSafeIdentifiers(slug, out var dbName, out var loginName))
        {
            _logger.LogWarning("[DemoDbProvisioner] Geçersiz veya güvensiz demo slug reddedildi.");
            return new DemoDatabaseProvisionResult
            {
                Success = false,
                Message = "Geçersiz demo veritabanı tanımlayıcısı."
            };
        }

        try
        {
            var adminConnStr = ConnectionStringResolver.Resolve(
                _configuration.GetConnectionString("DefaultConnection"));

            var masterBuilder = new SqlConnectionStringBuilder(adminConnStr)
            {
                InitialCatalog = "master"
            };

            // Demo kullanıcısı için ana sa parolasından ayrı, HMAC-SHA256 ile türetilmiş güçlü izole parola
            var isolatedPassword = DeriveIsolatedDemoPassword(masterBuilder.Password, dbName);

            var createdNew = false;

            await using (var conn = new SqlConnection(masterBuilder.ConnectionString))
            {
                await conn.OpenAsync(ct);

                // 1. Veritabanı var mı parametreli sorguyla kontrol et (Create If Not Exists)
                bool dbExists;
                await using (var checkCmd = conn.CreateCommand())
                {
                    checkCmd.CommandText = "SELECT COUNT(1) FROM sys.databases WHERE name = @dbName";
                    checkCmd.Parameters.AddWithValue("@dbName", dbName);
                    dbExists = Convert.ToInt32(await checkCmd.ExecuteScalarAsync(ct)) > 0;
                }

                if (!dbExists)
                {
                    // dbName kesin olarak ^Demo_[a-z0-9_]{3,40}$ allowlist'inden geçmiştir
                    await using var createDbCmd = conn.CreateCommand();
                    createDbCmd.CommandText = $"CREATE DATABASE [{dbName}];";
                    await createDbCmd.ExecuteNonQueryAsync(ct);
                    createdNew = true;
                    _logger.LogInformation("[DemoDbProvisioner] İlk seferlik demo veritabanı oluşturuldu: {DbName}", dbName);
                }

                // 2. İzole SQL Login var mı parametreli kontrol et (sadece kendi veritabanına yetkili)
                bool loginExists;
                await using (var checkLoginCmd = conn.CreateCommand())
                {
                    checkLoginCmd.CommandText = "SELECT COUNT(1) FROM sys.server_principals WHERE name = @loginName AND type = 'S'";
                    checkLoginCmd.Parameters.AddWithValue("@loginName", loginName);
                    loginExists = Convert.ToInt32(await checkLoginCmd.ExecuteScalarAsync(ct)) > 0;
                }

                if (!loginExists)
                {
                    // Parola yalnızca alfanümerik + güvenli semboller içerir; yine de tek tırnak kaçışı uygulanır
                    var escapedPwd = isolatedPassword.Replace("'", "''");
                    await using var createLoginCmd = conn.CreateCommand();
                    createLoginCmd.CommandText =
                        $"CREATE LOGIN [{loginName}] WITH PASSWORD = N'{escapedPwd}', DEFAULT_DATABASE = [{dbName}], CHECK_EXPIRATION = OFF, CHECK_POLICY = OFF;";
                    await createLoginCmd.ExecuteNonQueryAsync(ct);

                    // Başka veritabanlarının metadata görünürlüğünü kapat (NightsDb & diğer demolar gizli)
                    await using var denyViewCmd = conn.CreateCommand();
                    denyViewCmd.CommandText = $"DENY VIEW ANY DATABASE TO [{loginName}];";
                    await denyViewCmd.ExecuteNonQueryAsync(ct);
                }
            }

            // 3. Hedef Demo_{slug} veritabanı içinde yalnızca bu kullanıcıya db_owner yetkisi tanımla
            var targetAdminBuilder = new SqlConnectionStringBuilder(adminConnStr)
            {
                InitialCatalog = dbName
            };

            await using (var targetConn = new SqlConnection(targetAdminBuilder.ConnectionString))
            {
                await targetConn.OpenAsync(ct);

                bool userExists;
                await using (var checkUserCmd = targetConn.CreateCommand())
                {
                    checkUserCmd.CommandText = "SELECT COUNT(1) FROM sys.database_principals WHERE name = @loginName";
                    checkUserCmd.Parameters.AddWithValue("@loginName", loginName);
                    userExists = Convert.ToInt32(await checkUserCmd.ExecuteScalarAsync(ct)) > 0;
                }

                if (!userExists)
                {
                    await using var createUserCmd = targetConn.CreateCommand();
                    createUserCmd.CommandText =
                        $"CREATE USER [{loginName}] FOR LOGIN [{loginName}]; ALTER ROLE [db_owner] ADD MEMBER [{loginName}];";
                    await createUserCmd.ExecuteNonQueryAsync(ct);
                }
            }

            // 4. Konteynerin kullanacağı izole bağlantı dizesini SqlConnectionStringBuilder ile oluştur
            var configuredDemoSqlHost = _configuration["DemoOrchestrator:DemoSqlServerHost"]?.Trim();
            var containerSqlHost = !string.IsNullOrWhiteSpace(configuredDemoSqlHost) && SafeSqlHostRegex().IsMatch(configuredDemoSqlHost)
                ? configuredDemoSqlHost
                : "host.containers.internal,1433";

            var containerConnBuilder = new SqlConnectionStringBuilder
            {
                DataSource = containerSqlHost,
                InitialCatalog = dbName,
                UserID = loginName,
                Password = isolatedPassword,
                TrustServerCertificate = true,
                Encrypt = false,
                MultipleActiveResultSets = true,
                ConnectTimeout = 30
            };

            return new DemoDatabaseProvisionResult
            {
                Success = true,
                CreatedNew = createdNew,
                DatabaseName = dbName,
                LoginName = loginName,
                ContainerConnectionString = containerConnBuilder.ConnectionString,
                Message = createdNew
                    ? $"Demo veritabanı ilk kez oluşturuldu ({dbName})."
                    : $"Mevcut demo veritabanı korundu ({dbName})."
            };
        }
        catch (Exception ex)
        {
            _logger.LogError("[DemoDbProvisioner] Demo veritabanı hazırlanırken hata oluştu (Db={DbName}): {Err}",
                dbName, ContainerCliHelper.SanitizeSensitiveOutput(ex.Message, 240));
            return new DemoDatabaseProvisionResult
            {
                Success = false,
                DatabaseName = dbName,
                Message = "Demo veritabanı hazırlanırken bir hata oluştu."
            };
        }
    }

    private static string DeriveIsolatedDemoPassword(string masterSecret, string dbName)
    {
        var keyBytes = Encoding.UTF8.GetBytes($"divan-demo-iso-v1:{masterSecret}");
        var dataBytes = Encoding.UTF8.GetBytes(dbName);
        using var hmac = new HMACSHA256(keyBytes);
        var hash = hmac.ComputeHash(dataBytes);
        // MSSQL güçlü parola politikasına uyumlu, ayraç/tırnak içermeyen 28 karakterlik parola
        var b64 = Convert.ToBase64String(hash)
            .Replace('+', 'A')
            .Replace('/', 'z')
            .Replace('=', '9');
        return $"Dv!{b64[..22]}7a";
    }
}
