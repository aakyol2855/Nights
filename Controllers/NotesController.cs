using System.Security.Claims;
using System.Text;
using System.Xml.Linq;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Nights.Infrastructure.Security;
using Nights.Models.Entities;
using Nights.Models.ViewModels;
using Nights.Services.Implementations;
using Nights.Services.Interfaces;

namespace Nights.Controllers;

public class NotesController : Controller
{
    private readonly INoteService _noteService;
    private readonly IAuditLogService _auditLogService;
    private readonly ISeoService _seoService;
    private readonly ITurnstileService _turnstileService;
    private readonly ILogger<NotesController> _logger;

    public NotesController(
        INoteService noteService,
        IAuditLogService auditLogService,
        ISeoService seoService,
        ITurnstileService turnstileService,
        ILogger<NotesController> logger)
    {
        _noteService = noteService;
        _auditLogService = auditLogService;
        _seoService = seoService;
        _turnstileService = turnstileService;
        _logger = logger;
    }

    [HttpGet]
    [AllowAnonymous]
    public async Task<IActionResult> Index(int page = 1, string? tag = null)
    {
        var isAdmin = DivanPermissions.IsAnyAdmin(User);
        var hasJournalAccess = DivanPermissions.HasJournalAccess(User);
        var normTag = NoteService.NormalizeSingleTag(tag);

        var (notes, totalCount, totalPages) = await _noteService.GetNotesPagedAsync(
            page, 15, includeHalfPrivate: hasJournalAccess, tag: normTag);

        var availableTags = await _noteService.GetAvailableTagsAsync(includeHalfPrivate: hasJournalAccess);

        // OpenGraph (yalnızca genel sayfa bilgisi; HalfPrivate içerik sızdırılmaz)
        ViewData["OgTitle"] = normTag != null ? $"#{normTag} — Varaklar (Günlük)" : "Varaklar — DİVAN Günlük";
        ViewData["OgDescription"] = "DİVAN dijital arşivindeki herkese açık (Public) teknik notlar, yazılar ve düşünceler.";
        ViewData["OgType"] = "website";

        var viewModel = new NoteListViewModel
        {
            Notes = notes,
            AvailableTags = availableTags,
            ActiveTag = normTag,
            CanCreate = hasJournalAccess,
            CanSeeHalfPrivate = hasJournalAccess,
            IsAdmin = isAdmin,
            CurrentPage = page,
            TotalPages = totalPages,
            TotalCount = totalCount
        };

        return View(viewModel);
    }

    [HttpGet]
    [AllowAnonymous]
    public async Task<IActionResult> Detail(int id)
    {
        var note = await _noteService.GetByIdAsync(id);
        if (note == null) return NotFound();

        var hasJournalAccess = DivanPermissions.HasJournalAccess(User);
        if (note.Visibility == NoteVisibility.HalfPrivate && !hasJournalAccess)
        {
            // HalfPrivate notlar doğrudan URL ile de yetkisiz kullanıcılara sızdırılmaz
            return NotFound();
        }

        if (note.Visibility == NoteVisibility.Public)
        {
            var snippet = note.Content.Length > 180 ? note.Content[..177] + "..." : note.Content;
            ViewData["OgTitle"] = note.Title;
            ViewData["OgDescription"] = snippet;
            ViewData["OgType"] = "article";
        }
        else
        {
            ViewData["DisableOpenGraph"] = true;
        }

        ViewBag.ReadingMinutes = NoteService.EstimateReadingMinutes(note.WordCount);
        ViewBag.ParsedTags = NoteService.ParseTags(note.Tags);
        ViewBag.NoteComments = note.Visibility == NoteVisibility.Public
            ? await _noteService.GetApprovedCommentsForNoteAsync(note.Id)
            : new List<NoteCommentDisplayDto>();
        return View(note);
    }

    [HttpPost("/Notes/AddComment")]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AddComment(
        [FromForm] int? noteId,
        [FromForm] int? articleNoteId,
        [FromForm] string? authorName,
        [FromForm] string? content,
        CancellationToken ct = default)
    {
        var isAuthenticated = User.Identity?.IsAuthenticated == true;
        var isAdmin = DivanPermissions.IsAnyAdmin(User);
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        var isEn = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("en", StringComparison.OrdinalIgnoreCase);

        // Giriş yapmamış ziyaretçiler için Cloudflare Turnstile doğrulaması
        if (!isAuthenticated)
        {
            var turnstileToken = Request.Form["cf-turnstile-response"].ToString();
            var isHuman = await _turnstileService.VerifyTokenAsync(turnstileToken, ip);
            if (!isHuman)
            {
                _logger.LogWarning("[NotesController] Misafir yorumunda Turnstile başarısız. IP={Ip}", ip);
                return Json(new
                {
                    success = false,
                    message = isEn
                        ? "Security verification failed, please try again."
                        : "Güvenlik doğrulaması başarısız oldu, lütfen tekrar deneyin."
                });
            }
        }

        var userId = isAuthenticated ? User.FindFirstValue(ClaimTypes.NameIdentifier) : null;
        var resolvedAuthor = isAuthenticated
            ? (User.Identity?.Name?.Contains('@') == true ? User.Identity!.Name!.Split('@')[0] : (User.Identity?.Name ?? "Üye"))
            : (authorName ?? string.Empty).Trim();

        var (success, isApproved, message, comment) = await _noteService.AddCommentAsync(
            noteId, articleNoteId, resolvedAuthor, content ?? string.Empty, userId, isAdmin, ip, ct);

        if (!success)
            return Json(new { success = false, message });

        var localizedMsg = isApproved
            ? (isEn ? "Your comment has been published." : "Yorumunuz doğrudan yayınlandı.")
            : (isEn ? "Your comment has been received and will be published after moderator approval." : "Yorumunuz alındı, yönetici onayından sonra yayınlanacaktır.");

        return Json(new
        {
            success = true,
            isApproved,
            message = localizedMsg,
            comment = comment == null ? null : new
            {
                id = comment.Id,
                authorName = comment.AuthorName,
                content = comment.Content,
                avatarIcon = comment.AvatarIcon,
                avatarBg = comment.AvatarBg,
                initialLetter = comment.InitialLetter,
                createdAtTr = AuditLogService.ToTurkeyTime(comment.CreatedAtUtc).ToString("dd.MM.yyyy HH:mm")
            }
        });
    }

    [HttpGet("/Journal/Rss")]
    [HttpGet("/Notes/Rss")]
    [AllowAnonymous]
    [ResponseCache(Duration = 300, Location = ResponseCacheLocation.Any)]
    public async Task<IActionResult> Rss()
    {
        // RSS akışında YALNIZCA Public ve silinmemiş notlar yayınlanır
        var publicNotes = await _noteService.GetPublicNotesForRssAsync(25);
        var baseUrl = _seoService.GetCanonicalBaseUrl(Request);

        var channel = new XElement("channel",
            new XElement("title", "DİVAN — Varaklar (Public Journal)"),
            new XElement("link", $"{baseUrl}/Notes"),
            new XElement("description", "DİVAN kişisel dijital arşivinden herkese açık teknik notlar ve yazılar."),
            new XElement("language", "tr-TR"),
            new XElement("lastBuildDate", DateTime.UtcNow.ToString("R")));

        foreach (var note in publicNotes)
        {
            var itemUrl = $"{baseUrl}/Notes/Detail/{note.Id}";
            var summary = note.Content.Length > 320 ? note.Content[..317] + "..." : note.Content;
            var item = new XElement("item",
                new XElement("title", note.Title),
                new XElement("link", itemUrl),
                new XElement("guid", new XAttribute("isPermaLink", "true"), itemUrl),
                new XElement("pubDate", note.CreatedAt.ToUniversalTime().ToString("R")),
                new XElement("description", summary));

            foreach (var tag in NoteService.ParseTags(note.Tags))
            {
                item.Add(new XElement("category", tag));
            }

            channel.Add(item);
        }

        var rssDoc = new XDocument(
            new XDeclaration("1.0", "utf-8", null),
            new XElement("rss", new XAttribute("version", "2.0"), channel));

        var xml = rssDoc.Declaration + Environment.NewLine + rssDoc.Root;
        return Content(xml, "application/rss+xml", Encoding.UTF8);
    }

    [HttpPost]
    [Authorize]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create([FromForm] NoteCreateInputModel model)
    {
        var isAdmin = DivanPermissions.IsAnyAdmin(User);
        if (!DivanPermissions.HasJournalAccess(User))
        {
            _logger.LogWarning("[NotesController] Yetkisiz not oluşturma denemesi. User={User}", User.Identity?.Name);
            await _auditLogService.LogAsync(
                category: "SecurityWarning",
                summary: "Yetkisiz not oluşturma denemesi engellendi.",
                targetEntityType: "Note",
                logLevel: "Warning",
                component: "NotesController");
            return Json(new { success = false, message = "Not ekleme yetkiniz bulunmuyor." });
        }

        if (!ModelState.IsValid)
        {
            var firstError = ModelState.Values
                .SelectMany(v => v.Errors)
                .Select(e => e.ErrorMessage)
                .FirstOrDefault() ?? "Geçersiz form verisi.";
            return Json(new { success = false, message = firstError });
        }

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
        var authorName = User.Identity?.Name ?? "Misafir";

        var (success, message, note) = await _noteService.CreateNoteAsync(
            model.Title, model.Content, model.IsPinned, model.Visibility, model.Tags, userId, authorName, isAdmin);

        return Json(new { success, message, noteId = note?.Id });
    }

    [HttpPost]
    [Authorize]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit([FromForm] NoteEditInputModel model)
    {
        var isAdmin = DivanPermissions.IsAnyAdmin(User);
        if (!DivanPermissions.HasJournalAccess(User))
        {
            _logger.LogWarning("[NotesController] Yetkisiz not düzenleme denemesi. User={User}", User.Identity?.Name);
            await _auditLogService.LogAsync(
                category: "SecurityWarning",
                summary: $"Yetkisiz not düzenleme denemesi engellendi. Not #{model.Id}",
                targetEntityType: "Note",
                targetEntityId: model.Id.ToString(),
                logLevel: "Warning",
                component: "NotesController");
            return Json(new { success = false, message = "Yetkiniz bulunmuyor." });
        }

        if (!ModelState.IsValid)
        {
            return Json(new { success = false, message = "Geçersiz veri." });
        }

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
        var (success, message) = await _noteService.UpdateNoteAsync(
            model.Id, model.Title, model.Content, model.IsPinned, model.Visibility, model.Tags, userId, isAdmin);

        return Json(new { success, message });
    }

    [HttpPost]
    [Authorize]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        var isAdmin = DivanPermissions.IsAnyAdmin(User);
        if (!DivanPermissions.HasJournalAccess(User))
        {
            _logger.LogWarning("[NotesController] Yetkisiz not silme denemesi. User={User}", User.Identity?.Name);
            await _auditLogService.LogAsync(
                category: "SecurityWarning",
                summary: $"Yetkisiz not silme denemesi engellendi. Not #{id}",
                targetEntityType: "Note",
                targetEntityId: id.ToString(),
                logLevel: "Warning",
                component: "NotesController");
            return Json(new { success = false, message = "Yetkiniz bulunmuyor." });
        }

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
        var (success, message) = await _noteService.DeleteNoteAsync(id, userId, isAdmin);

        return Json(new { success, message });
    }
}
