using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Nights.Security;
using Nights.Services.Implementations;

namespace Nights.Controllers;

/// <summary>Tıp fakültesi tekrar kartları. Yalnızca izin verilen üyelere açıktır.</summary>
[Authorize(Policy = Permissions.TipKartlari.Show)]
[Route("TipKartlari")]
public class MedicalCardsController(MedicalCardService cards) : Controller
{
    private const string Forever = "private, max-age=31536000, immutable";

    public sealed record PageModel(string StorageKey, IReadOnlyList<MedicalCardService.PackInfo> Packs);
    public sealed record ReportInput(string? Key, string? Text);

    private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        // Aynı bilgisayarı iki üye kullanırsa ilerlemeleri karışmasın
        var storageKey = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(UserId)))[..12];
        return View(new PageModel(storageKey, await cards.GetPacksAsync(ct)));
    }

    /// <summary>Sürüm adreste olduğu için yanıt tarayıcıda kalıcı saklanır; içerik değişince adres de değişir.</summary>
    [HttpGet("paket/{id:int}/{version:int}")]
    public async Task<IActionResult> Pack(int id, int version, CancellationToken ct)
    {
        var brotli = Request.Headers.AcceptEncoding.ToString().Contains("br", StringComparison.OrdinalIgnoreCase);
        if (await cards.GetPackBodyAsync(id, brotli, ct) is not { } pack) return NotFound();

        Response.Headers.CacheControl = pack.Version == version ? Forever : "no-store";
        Response.Headers.Vary = "Accept-Encoding";
        Response.Headers.ContentEncoding = brotli ? "br" : "gzip";
        return File(pack.Body, "application/json; charset=utf-8");
    }

    [HttpGet("resim/{hash}")]
    public IActionResult Image(string hash)
    {
        if (cards.ImagePath(hash) is not { } path) return NotFound();
        Response.Headers.CacheControl = Forever;
        return PhysicalFile(path, "image/webp");
    }

    [HttpGet("ilerleme")]
    public async Task<IActionResult> Progress(CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        return Json(await cards.GetProgressAsync(UserId, ct));
    }

    [HttpPost("ilerleme")]
    [EnableRateLimiting("write-policy")]
    [RequestSizeLimit(64 * 1024)]
    public async Task<IActionResult> SaveProgress([FromBody] List<MedicalCardService.ProgressItem> items, CancellationToken ct)
    {
        if (items is not { Count: > 0 and <= MedicalCardService.MaxProgressPerRequest }) return BadRequest(new { success = false });
        await cards.SaveProgressAsync(UserId, items, ct);
        return Json(new { success = true });
    }

    [HttpPost("hata")]
    [EnableRateLimiting("write-policy")]
    [RequestSizeLimit(8 * 1024)]
    public async Task<IActionResult> Report([FromBody] ReportInput input, CancellationToken ct) =>
        await cards.ReportAsync(UserId, input.Key ?? "", input.Text, ct)
            ? Json(new { success = true })
            : NotFound(new { success = false });
}
