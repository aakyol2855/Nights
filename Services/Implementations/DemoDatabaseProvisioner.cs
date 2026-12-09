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
    private static readonly byte[] StartupFallbackKdfKey = RandomNumberGenerator.GetBytes(32);

    private readonly IConfiguration _configuration;
    private readonly ILogger<DemoDatabaseProvisioner> _logger;
    private readonly byte[] _demoKdfKey;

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

        // SEC-04: Demo parola türetiminde ana sa parolası ASLA kullanılmaz;
        // NIGHTS_DEMO_KDF_SECRET tanımlıysa o kullanılır, değilse başlangıçta üretilen 256-bit kriptografik rastgele anahtar kullanılır.
        var envKdfSecret = Environment.GetEnvironmentVariable("NIGHTS_DEMO_KDF_SECRET");
        if (string.IsNullOrWhiteSpace(envKdfSecret))
        {
            envKdfSecret = _configuration["NIGHTS_DEMO_KDF_SECRET"];
        }

        if (!string.IsNullOrWhiteSpace(envKdfSecret))
        {
            _demoKdfKey = SHA256.HashData(Encoding.UTF8.GetBytes($"divan-demo-kdf-v2:{envKdfSecret.Trim()}"));
        }
        else
        {
            _demoKdfKey = StartupFallbackKdfKey;
            _logger.LogInformation(
                "[DemoDbProvisioner] NIGHTS_DEMO_KDF_SECRET ortam değişkeni tanımlı değil; başlangıçta üretilen rastgele 256-bit KDF anahtarı kullanılıyor.");
        }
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

    public async Task<DemoDatabaseProvisionResult> EnsureDemoDatabaseAsync(string slug, bool useSharedDemoNetwork = true, CancellationToken ct = default)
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

        var createdNewDb = false;
        var createdNewLogin = false;

        try
        {
            var adminConnStr = ConnectionStringResolver.Resolve(
                _configuration.GetConnectionString("DefaultConnection"));

            var masterBuilder = new SqlConnectionStringBuilder(adminConnStr)
            {
                InitialCatalog = "master",
                Encrypt = true,
                TrustServerCertificate = true
            };

            // SEC-04: Ana sa parolasından tamamen bağımsız, NIGHTS_DEMO_KDF_SECRET (veya rastgele başlangıç anahtarı) ile türetilmiş parola
            var isolatedPassword = DeriveIsolatedDemoPassword(_demoKdfKey, dbName);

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
                    createdNewDb = true;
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

                // Parola yalnızca alfanümerik + güvenli semboller içerir; yine de tek tırnak kaçışı uygulanır
                var escapedPwd = isolatedPassword.Replace("'", "''");
                if (!loginExists)
                {
                    await using var createLoginCmd = conn.CreateCommand();
                    createLoginCmd.CommandText =
                        $"CREATE LOGIN [{loginName}] WITH PASSWORD = N'{escapedPwd}', DEFAULT_DATABASE = [{dbName}], CHECK_EXPIRATION = OFF, CHECK_POLICY = OFF;";
                    await createLoginCmd.ExecuteNonQueryAsync(ct);
                    createdNewLogin = true;
                }
                else
                {
                    // SEC-04: Mevcut login varsa KDF anahtarı (veya yeni oturum rastgele anahtarı) ile üretilen parolayı senkronize et
                    await using var syncLoginCmd = conn.CreateCommand();
                    syncLoginCmd.CommandText =
                        $"ALTER LOGIN [{loginName}] WITH PASSWORD = N'{escapedPwd}', DEFAULT_DATABASE = [{dbName}], CHECK_EXPIRATION = OFF, CHECK_POLICY = OFF; ALTER LOGIN [{loginName}] ENABLE;";
                    await syncLoginCmd.ExecuteNonQueryAsync(ct);
                }

                // Başka veritabanlarının metadata görünürlüğünü her zaman kapat (NightsDb & diğer demolar gizli)
                await using (var denyViewCmd = conn.CreateCommand())
                {
                    denyViewCmd.CommandText = $"DENY VIEW ANY DATABASE TO [{loginName}];";
                    await denyViewCmd.ExecuteNonQueryAsync(ct);
                }
            }

            // 3. Hedef Demo_{slug} veritabanı içinde yalnızca bu kullanıcıya db_owner yetkisi tanımla
            var targetAdminBuilder = new SqlConnectionStringBuilder(adminConnStr)
            {
                InitialCatalog = dbName,
                Encrypt = true,
                TrustServerCertificate = true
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
                        $"CREATE USER [{loginName}] FOR LOGIN [{loginName}];";
                    await createUserCmd.ExecuteNonQueryAsync(ct);
                }
                else
                {
                    await using var remapUserCmd = targetConn.CreateCommand();
                    remapUserCmd.CommandText =
                        $"ALTER USER [{loginName}] WITH LOGIN = [{loginName}];";
                    await remapUserCmd.ExecuteNonQueryAsync(ct);
                }

                await using (var ensureOwnerCmd = targetConn.CreateCommand())
                {
                    ensureOwnerCmd.CommandText = $"ALTER ROLE [db_owner] ADD MEMBER [{loginName}];";
                    await ensureOwnerCmd.ExecuteNonQueryAsync(ct);
                }
            }

            // 4. Konteynerin kullanacağı izole bağlantı dizesini SqlConnectionStringBuilder ile oluştur
            var defaultSqlHost = useSharedDemoNetwork
                ? "nights-mssql,1433"
                : "host.containers.internal,1433";
            var configuredDemoSqlHost = _configuration["DemoOrchestrator:DemoSqlServerHost"]?.Trim();
            var containerSqlHost = !string.IsNullOrWhiteSpace(configuredDemoSqlHost) && SafeSqlHostRegex().IsMatch(configuredDemoSqlHost)
                ? configuredDemoSqlHost
                : defaultSqlHost;

            var containerConnBuilder = new SqlConnectionStringBuilder
            {
                DataSource = containerSqlHost,
                InitialCatalog = dbName,
                UserID = loginName,
                Password = isolatedPassword,
                Encrypt = true,
                TrustServerCertificate = true,
                MultipleActiveResultSets = true,
                ConnectTimeout = 30
            };

            return new DemoDatabaseProvisionResult
            {
                Success = true,
                CreatedNew = createdNewDb,
                CreatedNewDatabase = createdNewDb,
                CreatedNewLogin = createdNewLogin,
                DatabaseName = dbName,
                LoginName = loginName,
                ContainerConnectionString = containerConnBuilder.ConnectionString,
                Message = createdNewDb
                    ? $"Demo veritabanı ilk kez oluşturuldu ({dbName})."
                    : $"Mevcut demo veritabanı korundu ({dbName})."
            };
        }
        catch (Exception ex)
        {
            _logger.LogError("[DemoDbProvisioner] Demo veritabanı hazırlanırken hata oluştu (Db={DbName}): {Err}",
                dbName, ContainerCliHelper.SanitizeSensitiveOutput(ex.Message, 240));

            if (createdNewDb || createdNewLogin)
            {
                await CleanupOrphanedDemoDatabaseAsync(slug, createdNewDb, createdNewLogin, CancellationToken.None);
            }

            return new DemoDatabaseProvisionResult
            {
                Success = false,
                DatabaseName = dbName,
                Message = "Demo veritabanı hazırlanırken bir hata oluştu."
            };
        }
    }

    public async Task CleanupOrphanedDemoDatabaseAsync(string slug, bool dropDatabase, bool dropLogin, CancellationToken ct = default)
    {
        if ((!dropDatabase && !dropLogin) || !TryBuildSafeIdentifiers(slug, out var dbName, out var loginName))
        {
            return;
        }

        try
        {
            var adminConnStr = ConnectionStringResolver.Resolve(
                _configuration.GetConnectionString("DefaultConnection"));

            var masterBuilder = new SqlConnectionStringBuilder(adminConnStr)
            {
                InitialCatalog = "master",
                Encrypt = true,
                TrustServerCertificate = true
            };

            await using var conn = new SqlConnection(masterBuilder.ConnectionString);
            await conn.OpenAsync(ct);

            if (dropDatabase)
            {
                await using var dropDbCmd = conn.CreateCommand();
                dropDbCmd.CommandText =
                    $"IF DB_ID(@dbName) IS NOT NULL BEGIN ALTER DATABASE [{dbName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{dbName}]; END";
                dropDbCmd.Parameters.AddWithValue("@dbName", dbName);
                await dropDbCmd.ExecuteNonQueryAsync(ct);
                _logger.LogWarning("[DemoDbProvisioner] Başarısız demo başlatma sonrası yetim veritabanı temizlendi: {DbName}", dbName);
            }

            if (dropLogin)
            {
                await using var dropLoginCmd = conn.CreateCommand();
                dropLoginCmd.CommandText =
                    $"IF EXISTS (SELECT 1 FROM sys.server_principals WHERE name = @loginName AND type = 'S') DROP LOGIN [{loginName}];";
                dropLoginCmd.Parameters.AddWithValue("@loginName", loginName);
                await dropLoginCmd.ExecuteNonQueryAsync(ct);
                _logger.LogWarning("[DemoDbProvisioner] Başarısız demo başlatma sonrası yetim SQL login temizlendi: {LoginName}", loginName);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning("[DemoDbProvisioner] Yetim demo DB/login temizliği sırasında uyarı (Db={DbName}): {Err}",
                dbName, ContainerCliHelper.SanitizeSensitiveOutput(ex.Message, 200));
        }
    }

    private static string DeriveIsolatedDemoPassword(byte[] kdfKeyBytes, string dbName)
    {
        var dataBytes = Encoding.UTF8.GetBytes($"divan-demo-db:{dbName}");
        using var hmac = new HMACSHA256(kdfKeyBytes);
        var hash = hmac.ComputeHash(dataBytes);
        // MSSQL güçlü parola politikasına uyumlu, ayraç/tırnak içermeyen 28 karakterlik parola
        var b64 = Convert.ToBase64String(hash)
            .Replace('+', 'A')
            .Replace('/', 'z')
            .Replace('=', '9');
        return $"Dv!{b64[..22]}7a";
    }
}
