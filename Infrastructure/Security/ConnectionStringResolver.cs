using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;

namespace Nights.Infrastructure.Security;

/// <summary>
/// Bağlantı dizelerindeki ${DBPASS} / ${DB_PASSWORD} yer tutucularını
/// yalnızca eşleşen ortam değişkeninden güvenli biçimde çözer.
/// Farklı projelerin (örn. DB_PASSWORD) parolalarının yanlışlıkla enjekte edilmesini önler.
/// Parola asla loga veya hata mesajına yazılmaz.
/// </summary>
public static partial class ConnectionStringResolver
{
    [GeneratedRegex(@"\$\{(?<name>DBPASS|DB_PASSWORD|NIGHTS_DBPASS)\}", RegexOptions.IgnoreCase)]
    private static partial Regex DbPassPlaceholderRegex();

    public static string Resolve(string? rawConnectionString)
    {
        if (string.IsNullOrWhiteSpace(rawConnectionString))
        {
            throw new InvalidOperationException(
                "ConnectionStrings:DefaultConnection yapılandırılmamış.");
        }

        var resolved = !DbPassPlaceholderRegex().IsMatch(rawConnectionString)
            ? rawConnectionString
            : DbPassPlaceholderRegex().Replace(rawConnectionString, match =>
            {
                var varName = match.Groups["name"].Value.ToUpperInvariant();
                var value = Environment.GetEnvironmentVariable(varName);

                // ${DBPASS} için yalnızca projeye özel NIGHTS_DBPASS opsiyonel önceliği desteklenir;
                // başka projelerin kullandığı DB_PASSWORD değişkenine sessiz fallback yapılmaz.
                if (string.IsNullOrEmpty(value) && varName == "DBPASS")
                {
                    value = Environment.GetEnvironmentVariable("NIGHTS_DBPASS");
                }

                if (string.IsNullOrEmpty(value))
                {
                    throw new InvalidOperationException(
                        $"Veritabanı bağlantı dizesindeki ${{{varName}}} yer tutucusu çözülemedi. " +
                        $"Lütfen '{varName}' ortam değişkenini tanımlayarak uygulamayı başlatın (örn: export {varName}='...').");
                }

                return value;
            });

        // SEC-15: Ana veritabanı bağlantısında TLS şifrelemesini (Encrypt=True; TrustServerCertificate=True) zorunlu kıl
        var sqlBuilder = new SqlConnectionStringBuilder(resolved)
        {
            Encrypt = true,
            TrustServerCertificate = true
        };
        return sqlBuilder.ConnectionString;
    }
}
