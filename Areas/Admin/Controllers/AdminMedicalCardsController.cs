using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Nights.Data;
using Nights.Models.Entities;
using Nights.Security;
using Nights.Services.Implementations;

namespace Nights.Areas.Admin.Controllers;

/// <summary>Tıp kartı paketleri: yükleme, açma/kapama, silme ve gelen hata bildirimleri.</summary>
[Area("Admin")]
[Authorize(Policy = Permissions.Admin.Access)]
[Authorize(Policy = Permissions.TipKartlari.Manage)]
public class AdminMedicalCardsController(ApplicationDbContext db, MedicalCardPackageService packages) : Controller
{
    public sealed record PackRow(int Id, string Title, bool IsActive, DateTime? CompletedAtUtc, DateTime CreatedAtUtc, int Cards, int Hidden, int Images);
    public sealed record CardRow(int Id, string Subject, string Front, string Answer, string Info, bool IsHidden);
    public sealed record ReportRow(int Id, string? Text, DateTime CreatedAtUtc, string? User, string CardKey, CardRow Card);
    public sealed record PageModel(IReadOnlyList<PackRow> Packs, IReadOnlyList<ReportRow> Reports, string? Search, IReadOnlyList<CardRow> Found);

    [HttpGet]
    public async Task<IActionResult> Index(string? q, CancellationToken ct)
    {
        var packs = await db.MedicalCardPacks.AsNoTracking().OrderByDescending(p => p.Id)
            .Select(p => new PackRow(p.Id, p.Title, p.IsActive, p.CompletedAtUtc, p.CreatedAtUtc,
                p.Cards.Count, p.Cards.Count(c => c.IsHidden), p.Cards.Count(c => c.ImageHash != null)))
            .ToListAsync(ct);

        q = string.IsNullOrWhiteSpace(q) ? null : q.Trim();
        var found = new List<CardRow>();
        if (q == "gizli")
            found = await Rows(db.MedicalCards.Where(c => c.IsHidden)).ToListAsync(ct);
        else if (q != null)
        {
            var plain = MedicalCardPackageService.Normalize(q);
            found = await Rows(db.MedicalCards.Where(c => (plain != "" && c.FrontNormalized.Contains(plain)) || c.Answer.Contains(q))).ToListAsync(ct);
        }
        return View(new PageModel(packs, await GetReportsAsync(ct), q, found));

        static IQueryable<CardRow> Rows(IQueryable<MedicalCard> cards) => cards.AsNoTracking().OrderBy(c => c.Front).Take(40)
            .Select(c => new CardRow(c.Id, c.Subject, c.Front, c.Answer, c.Info, c.IsHidden));
    }

    private Task<List<ReportRow>> GetReportsAsync(CancellationToken ct) =>
        (from r in db.MedicalCardReports.AsNoTracking()
         where r.ResolvedAtUtc == null
         join c in db.MedicalCards on r.CardKey equals c.Key
         orderby r.CreatedAtUtc descending
         select new ReportRow(r.Id, r.Text, r.CreatedAtUtc, db.Users.Where(u => u.Id == r.UserId).Select(u => u.UserName).FirstOrDefault(),
             c.Key, new CardRow(c.Id, c.Subject, c.Front, c.Answer, c.Info, c.IsHidden)))
        .Take(200).ToListAsync(ct);

    // ---- yükleme: tarayıcı dosyayı küçük parçalarla, birer birer gönderir ----

    [HttpGet]
    public IActionResult UploadStatus(string id) => Run(() => Json(new { received = packages.GetReceived(id) }));

    [HttpPost]
    [RequestSizeLimit(MedicalCardPackageService.MaxChunkBytes)]
    public Task<IActionResult> UploadChunk(string id, long offset, CancellationToken ct) => RunAsync(async () =>
    {
        // Parça önce tümüyle alınır: bağlantı yarıda koparsa diske eksik parça yazılmaz
        using var chunk = new MemoryStream();
        await Request.Body.CopyToAsync(chunk, ct);
        return Json(new { received = await packages.AppendAsync(id, offset, chunk.ToArray(), ct) });
    });

    [HttpPost]
    public Task<IActionResult> Preview(string id, CancellationToken ct) => RunAsync(async () => Json(await packages.PreviewAsync(id, ct)));

    [HttpPost]
    public Task<IActionResult> Apply(string id) => RunAsync(async () => Json(await packages.ApplyAsync(id, User.Identity?.Name ?? "Admin")));

    private IActionResult Run(Func<IActionResult> action)
    {
        try { return action(); }
        catch (MedicalCardPackageService.PackageException ex) { return UnprocessableEntity(new { message = ex.Message }); }
    }

    private async Task<IActionResult> RunAsync(Func<Task<IActionResult>> action)
    {
        try { return await action(); }
        catch (MedicalCardPackageService.PackageException ex) { return UnprocessableEntity(new { message = ex.Message }); }
    }

    // ---- yönetim ----

    [HttpPost]
    public async Task<IActionResult> TogglePack(int id, CancellationToken ct)
    {
        await packages.TogglePackAsync(id, ct);
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> DeletePack(int id)
    {
        if (await packages.DeletePackAsync(id, User.Identity?.Name ?? "Admin") is { } title)
            TempData["SuccessMessage"] = $"\"{title}\" paketi silindi.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> ToggleCard(int id, string? q, CancellationToken ct)
    {
        await packages.ToggleCardAsync(id, ct);
        return RedirectToAction(nameof(Index), new { q });
    }

    [HttpPost]
    public async Task<IActionResult> ResolveReport(int id, CancellationToken ct)
    {
        await db.MedicalCardReports.Where(r => r.Id == id).ExecuteUpdateAsync(s => s.SetProperty(r => r.ResolvedAtUtc, DateTime.UtcNow), ct);
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Düzeltme paketi hazırlatmak için açık bildirimler. Bildirenin adı dosyaya yazılmaz.</summary>
    [HttpGet]
    public async Task<IActionResult> Reports(CancellationToken ct)
    {
        var rows = (await GetReportsAsync(ct)).Select(r => new { kart = r.CardKey, ders = r.Card.Subject, on = r.Card.Front, ad = r.Card.Answer, bilgi = r.Card.Info, bildirim = r.Text });
        var json = JsonSerializer.SerializeToUtf8Bytes(rows, new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        return File(json, "application/json", "tip-kartlari-hatalar.json");
    }
}
