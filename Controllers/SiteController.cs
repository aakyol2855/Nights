using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Nights.Data;
using Nights.Infrastructure;
using Nights.Models.Entities;
using Nights.Services.Interfaces;
using static Nights.Infrastructure.Ui;

namespace Nights.Controllers;

/// <summary>Bir modüle ait olmayan sayfalar: arama, iletişim, gizlilik ve durum kodu sayfaları.</summary>
[AllowAnonymous]
public class SiteController(
    ISearchService search,
    ISettingService settings,
    ITurnstileService turnstile,
    IAuditLogService audit,
    SiteImages images,
    IArticleNoteService articles,
    ApplicationDbContext db) : Controller
{
    public sealed class SearchViewModel
    {
        public string Query { get; init; } = string.Empty;
        public IReadOnlyList<SearchGroup> Groups { get; init; } = [];
    }

    public sealed class ContactForm
    {
        [Required, StringLength(80, MinimumLength = 2)]
        public string Name { get; set; } = string.Empty;

        [Required, EmailAddress, StringLength(256)]
        public string Email { get; set; } = string.Empty;

        [Required, StringLength(120, MinimumLength = 3)]
        public string Subject { get; set; } = string.Empty;

        [Required, StringLength(4000, MinimumLength = 10)]
        public string Body { get; set; } = string.Empty;

        /// <summary>Bot tuzağı: insanlar bu alanı görmez.</summary>
        public string? WebsiteUrl { get; set; }
    }

    [HttpGet("/ara")]
    public async Task<IActionResult> Search(string? q, CancellationToken ct)
    {
        var query = (q ?? string.Empty).Trim();
        if (query.Length > 80) query = query[..80];

        ViewData["DisableOpenGraph"] = true;
        return View(new SearchViewModel
        {
            Query = query,
            Groups = query.Length >= 2 ? await search.SearchAsync(query, User, ct) : []
        });
    }

    [HttpGet("/gizlilik")]
    [HttpGet("/Home/Privacy")]
    public IActionResult Privacy() => View();

    public sealed record AboutPage(string Html, bool OnlyTurkish);

    /// <summary>Metin ve fotoğraf wwwroot/images/divan klasörüne konana kadar 404 döner.</summary>
    [HttpGet("/hakkimda")]
    public IActionResult About()
    {
        if (!images.AboutReady) return NotFound();
        var english = En ? images.Text("hakkimda-en") : null;
        ViewData["OgImage"] = images.Find("vahap");
        return View(new AboutPage(articles.RenderSafeMarkdownHtml(english ?? images.Text("hakkimda-tr")!), En && english == null));
    }

    [HttpGet("/iletisim")]
    public IActionResult Contact()
    {
        var email = User.FindFirstValue(ClaimTypes.Email) ?? (User.Identity?.Name?.Contains('@') == true ? User.Identity.Name : null);
        return View(new ContactForm { Email = email ?? string.Empty });
    }

    [HttpPost("/iletisim")]
    [EnableRateLimiting("comment-policy")]
    public async Task<IActionResult> Contact([FromForm] ContactForm form, CancellationToken ct)
    {
        if (!(await settings.GetSettingsAsync()).ContactFormEnabled)
            return RedirectToAction(nameof(Contact));

        var ip = HttpContext.Connection.RemoteIpAddress?.ToString();
        if (!string.IsNullOrEmpty(form.WebsiteUrl) ||
            !await turnstile.VerifyTokenAsync(Request.Form["cf-turnstile-response"].ToString(), ip))
        {
            ModelState.AddModelError(string.Empty, T("Güvenlik doğrulaması başarısız oldu, lütfen tekrar dene.", "Security check failed, please try again."));
        }

        if (!ModelState.IsValid)
        {
            Explain(nameof(form.Name), T("Adını yaz (en az 2 harf).", "Enter your name (at least 2 letters)."));
            Explain(nameof(form.Email), T("Geçerli bir e-posta adresi yaz.", "Enter a valid email address."));
            Explain(nameof(form.Subject), T("Konu yaz (en az 3 harf).", "Enter a subject (at least 3 letters)."));
            Explain(nameof(form.Body), T("Mesajını yaz (en az 10 harf).", "Write your message (at least 10 letters)."));
            return View(form);
        }

        db.ContactMessages.Add(new ContactMessage
        {
            Name = form.Name.Trim(),
            Email = form.Email.Trim(),
            Subject = form.Subject.Trim(),
            Body = form.Body.Trim(),
            UserId = User.FindFirstValue(ClaimTypes.NameIdentifier)
        });
        await db.SaveChangesAsync(ct);
        await audit.LogAsync("ContactMessageReceived", "İletişim formundan yeni mesaj geldi.", "ContactMessage",
            ipAddress: ip, component: "SiteController", ct: ct);

        TempData["ContactSent"] = true;
        return RedirectToAction(nameof(Contact));
    }

    private void Explain(string field, string message)
    {
        if (ModelState[field] is not { Errors.Count: > 0 } entry) return;
        entry.Errors.Clear();
        entry.Errors.Add(message);
    }

    // Yeniden çalıştırma isteğin kendi yöntemini korur (POST da gelebilir); bu sayfa hiçbir şey değiştirmez
    [Route("/hata/{code:int}")]
    [IgnoreAntiforgeryToken]
    [DisableRateLimiting]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> Status(int code)
    {
        if (code is < 400 or > 599) code = 404;
        Response.StatusCode = code;
        ViewData["DisableOpenGraph"] = true;
        ViewBag.MaintenanceMessage = code == 503 ? (await settings.GetSettingsAsync()).MaintenanceMessage : null;
        return View(code);
    }
}
