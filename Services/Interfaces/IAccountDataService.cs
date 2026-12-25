using Microsoft.AspNetCore.Identity;

namespace Nights.Services.Interfaces;

public interface IAccountDataService
{
    /// <summary>Kullanıcıya ait bütün kayıtları okunabilir bir PDF belgesi olarak verir.</summary>
    Task<byte[]> ExportPdfAsync(IdentityUser user, bool english, CancellationToken ct = default);

    /// <summary>Hesabı ve ona bağlı kayıtları, yüklenen görselleriyle birlikte kalıcı olarak siler.</summary>
    Task<(bool Success, string Message)> DeleteAccountAsync(IdentityUser user, string performedBy, CancellationToken ct = default);
}
