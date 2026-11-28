using System.Text.RegularExpressions;

namespace Nights.Infrastructure.Security;

/// <summary>
/// Bağlantı dizelerindeki ${DBPASS} / ${DB_PASSWORD} yer tutucularını
/// ortam değişkenlerinden güvenli biçimde çözer. Parola asla loga veya hata mesajına yazılmaz.
/// </summary>
public static partial class ConnectionStringResolver
{
    [GeneratedRegex(@"\$\{(DBPASS|DB_PASSWORD)\}", RegexOptions.IgnoreCase)]
    private static partial Regex DbPassPlaceholderRegex();

    public static string Resolve(string? rawConnectionString)
    {
        if (string.IsNullOrWhiteSpace(rawConnectionString))
        {
            throw new InvalidOperationException(
                "ConnectionStrings:DefaultConnection yapılandırılmamış.");
        }

        if (!DbPassPlaceholderRegex().IsMatch(rawConnectionString))
        {
            return rawConnectionString;
        }

        var dbPass = Environment.GetEnvironmentVariable("DBPASS");
        if (string.IsNullOrEmpty(dbPass))
        {
            dbPass = Environment.GetEnvironmentVariable("DB_PASSWORD");
        }

        if (string.IsNullOrEmpty(dbPass))
        {
            throw new InvalidOperationException(
                "Veritabanı bağlantı dizesindeki ${DBPASS} yer tutucusu çözülemedi. " +
                "Lütfen 'DBPASS' (veya 'DB_PASSWORD') ortam değişkenini tanımlayarak uygulamayı başlatın.");
        }

        return DbPassPlaceholderRegex().Replace(rawConnectionString, _ => dbPass);
    }
}
