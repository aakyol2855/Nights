namespace Nights.Infrastructure.Security;

/// <summary>
/// Kullanıcı adı sitede e-posta adresiyle aynıdır; herkese açık yerlerde yalnızca "@" öncesi gösterilir.
/// Eski kayıtlarda tam adres saklandığı için hem yazarken hem okurken uygulanır.
/// </summary>
public static class PublicName
{
    public static string Of(string? userName, string fallback = "Üye")
    {
        var name = userName?.Trim();
        if (string.IsNullOrEmpty(name)) return fallback;
        var at = name.IndexOf('@');
        if (at == 0) return fallback;
        return at > 0 ? name[..at] : name;
    }
}
