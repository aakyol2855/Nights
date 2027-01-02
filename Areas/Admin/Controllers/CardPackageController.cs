using Microsoft.AspNetCore.Mvc;
using Nights.Services.Implementations;

namespace Nights.Areas.Admin.Controllers;

/// <summary>Parçalı yükleme uçları: tıp kartı, dil kartı ve demo imajı sayfaları ortak kullanır.</summary>
public abstract class CardPackageController(ChunkedUploads uploads) : Controller
{
    // ---- yükleme: tarayıcı dosyayı küçük parçalarla, birer birer gönderir ----

    [HttpGet]
    public IActionResult UploadStatus(string id) => Run(() => Json(new { received = uploads.GetReceived(id) }));

    [HttpPost]
    [RequestSizeLimit(ChunkedUploads.MaxChunkBytes)]
    public Task<IActionResult> UploadChunk(string id, long offset, CancellationToken ct) => RunAsync(async () =>
    {
        // Parça önce tümüyle alınır: bağlantı yarıda koparsa diske eksik parça yazılmaz
        using var chunk = new MemoryStream();
        await Request.Body.CopyToAsync(chunk, ct);
        return Json(new { received = await uploads.AppendAsync(id, offset, chunk.ToArray(), ct) });
    });

    protected IActionResult Run(Func<IActionResult> action)
    {
        try { return action(); }
        catch (CardPackageException ex) { return UnprocessableEntity(new { message = ex.Message }); }
    }

    protected async Task<IActionResult> RunAsync(Func<Task<IActionResult>> action)
    {
        try { return await action(); }
        catch (CardPackageException ex) { return UnprocessableEntity(new { message = ex.Message }); }
    }
}
