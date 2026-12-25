using Microsoft.AspNetCore.Identity;

namespace Nights.Services.Interfaces;

public interface IAccountDataService
{
    /// <summary>Kullanıcıya ait bütün kayıtları okunabilir JSON olarak verir.</summary>
    Task<byte[]> ExportAsync(IdentityUser user, CancellationToken ct = default);

    /// <summary>Hesabı ve ona bağlı kayıtları, yüklenen görselleriyle birlikte kalıcı olarak siler.</summary>
    Task<(bool Success, string Message)> DeleteAccountAsync(IdentityUser user, string performedBy, CancellationToken ct = default);
}
