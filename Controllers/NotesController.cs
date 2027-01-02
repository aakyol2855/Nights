using System.Security.Claims;
using System.Text;
using System.Xml.Linq;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Logging;
using Nights.Infrastructure.Security;
using Nights.Models.Entities;
using Nights.Models.ViewModels;
using Nights.Security;
using Nights.Services.Implementations;
using Nights.Services.Interfaces;
using static Nights.Infrastructure.Ui;

namespace Nights.Controllers;

public class NotesController : Controller
{
    private readonly INoteService _noteService;
    private readonly IAuditLogService _auditLogService;
    private readonly ISeoService _seoService;
    private readonly ISettingService _settings;
    private readonly IArticleNoteService _articles;
    private readonly ILogger<NotesController> _logger;

    public NotesController(
        INoteService noteService,
        IAuditLogService auditLogService,
        ISeoService seoService,
        ISettingService settings,
        IArticleNoteService articles,
        ILogger<NotesController> logger)
    {
        _noteService = noteService;
        _auditLogService = auditLogService;
        _seoService = seoService;
        _settings = settings;
        _articles = articles;
        _logger = logger;
    }

    [HttpGet("/not-defteri")]
    [AllowAnonymous]
    public async Task<IActionResult> Index(int page = 1, string? tag = null)
    {
        var isAdmin = DivanPermissions.IsAnyAdmin(User);
        var hasNoteRead = Permissions.HasPermission(User, Permissions.Notlar.Read);
        var canCreate = User.Identity?.IsAuthenticated == true && Permissions.HasPermission(User, Permissions.Notlar.Write);
        var normTag = NoteService.NormalizeSingleTag(tag);

        var (notes, totalCount, totalPages) = await _noteService.GetNotesPagedAsync(
            page, 15, includeHalfPrivate: hasNoteRead, tag: normTag);

        var availableTags = await _noteService.GetAvailableTagsAsync(includeHalfPrivate: hasNoteRead);

        // OpenGraph (yalnızca genel sayfa bilgisi; HalfPrivate içerik sızdırılmaz)
        ViewData["OgTitle"] = normTag != null ? $"#{normTag} — {T("Not Defteri", "Notebook")}" : T("Not Defteri — DİVAN", "Notebook — DİVAN");
        ViewData["OgDescription"] = T("DİVAN'daki herkese açık teknik notlar ve düşünceler.", "Public technical notes and thoughts on DİVAN.");
        ViewData["OgType"] = "website";

        var viewModel = new NoteListViewModel
        {
            Notes = notes,
            AvailableTags = availableTags,
            ActiveTag = normTag,
            CanCreate = canCreate,
            CanDelete = User.Identity?.IsAuthenticated == true && Permissions.HasPermission(User, Permissions.Notlar.Delete),
            CanSeeHalfPrivate = hasNoteRead,
            IsAdmin = isAdmin,
            CurrentPage = page,
            TotalPages = totalPages,
            TotalCount = totalCount
        };

        return View(viewModel);
    }

    [HttpGet("/not-defteri/{id:int}")]
    [AllowAnonymous]
    public async Task<IActionResult> Detail(int id)
    {
        var note = await _noteService.GetByIdAsync(id);
        if (note == null) return NotFound();

        var hasNoteRead = Permissions.HasPermission(User, Permissions.Notlar.Read);
        if (note.Visibility == NoteVisibility.HalfPrivate && !hasNoteRead)
        {
            // HalfPrivate notlar doğrudan URL ile de yetkisiz kullanıcılara sızdırılmaz
            return NotFound();
        }

        var parsedTags = NoteService.ParseTags(note.Tags);
        if (note.Visibility == NoteVisibility.Public)
        {
            var normalizedContent = string.Join(" ", (note.Content ?? string.Empty)
                .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            var metaDesc = normalizedContent.Length > 155
                ? normalizedContent[..152].TrimEnd() + "..."
                : normalizedContent;

            ViewData["Title"] = note.Title;
            ViewData["MetaDescription"] = metaDesc;
            ViewData["OgTitle"] = $"{note.Title} — DİVAN";
            ViewData["OgDescription"] = metaDesc;
            ViewData["OgType"] = "article";
            ViewData["CanonicalUrl"] = $"{_seoService.GetCanonicalBaseUrl(Request)}/not-defteri/{note.Id}";

            // Benzer / Diğer güncel herkese açık 3 yazı (iç linkleme)
            var candidateNotes = await _noteService.GetPublicNotesForRssAsync(12);
            var tagSet = parsedTags.ToHashSet(StringComparer.OrdinalIgnoreCase);
            ViewBag.RelatedNotes = candidateNotes
                .Where(n => n.Id != note.Id)
                .OrderByDescending(n => NoteService.ParseTags(n.Tags).Count(t => tagSet.Contains(t)))
                .ThenByDescending(n => n.CreatedAt)
                .Take(3)
                .ToList();
        }
        else
        {
            ViewData["Title"] = note.Title;
            ViewData["DisableOpenGraph"] = true;
            ViewBag.RelatedNotes = new List<Note>();
        }

        ViewBag.ReadingMinutes = NoteService.EstimateReadingMinutes(note.WordCount);
        ViewBag.ParsedTags = parsedTags;
        ViewBag.NoteComments = note.Visibility == NoteVisibility.Public
            ? await _noteService.GetApprovedCommentsForNoteAsync(note.Id)
            : new List<NoteCommentDisplayDto>();
        return View(note);
    }

    [HttpPost("/Notes/AddComment")]
    [Authorize(Policy = Permissions.Sohbetler.Comment)]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("comment-policy")]
    public async Task<IActionResult> AddComment(
        [FromForm] int? noteId,
        [FromForm] int? articleNoteId,
        [FromForm] string? authorName,
        [FromForm] string? content,
        CancellationToken ct = default)
    {
        var isAdmin = DivanPermissions.IsAnyAdmin(User);
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        var isEn = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("en", StringComparison.OrdinalIgnoreCase);

        if (!isAdmin && !(await _settings.GetSettingsAsync()).CommentsEnabled)
            return Json(new { success = false, message = isEn ? "Comments are currently closed." : "Yorumlar şu an kapalı." });

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var resolvedAuthor = PublicName.Of(User.Identity?.Name);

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
                avatarImagePath = comment.AvatarImagePath,
                initialLetter = comment.InitialLetter,
                createdAtTr = AuditLogService.ToTurkeyTime(comment.CreatedAtUtc).ToString("dd.MM.yyyy HH:mm")
            }
        });
    }

    [HttpGet("/rss")]
    [AllowAnonymous]
    [ResponseCache(Duration = 300, Location = ResponseCacheLocation.Any)]
    public async Task<IActionResult> Rss()
    {
        // RSS akışında YALNIZCA Public ve silinmemiş notlar yayınlanır
        var publicNotes = await _noteService.GetPublicNotesForRssAsync(25);
        var baseUrl = _seoService.GetCanonicalBaseUrl(Request);

        var channel = new XElement("channel",
            new XElement("title", "DİVAN: Yazılar ve notlar"),
            new XElement("link", $"{baseUrl}/not-defteri"),
            new XElement("description", "DİVAN'da yayımlanan yazılar ve herkese açık notlar."),
            new XElement("language", "tr-TR"),
            new XElement("lastBuildDate", DateTime.UtcNow.ToString("R")));

        var noteItems = publicNotes.Select(n => (
            Date: n.CreatedAt.ToUniversalTime(), n.Title, Url: $"{baseUrl}/not-defteri/{n.Id}", Guid: $"{baseUrl}/Notes/Detail/{n.Id}",
            Summary: n.Content.Length > 320 ? n.Content[..317] + "..." : n.Content, Tags: NoteService.ParseTags(n.Tags).ToArray()));
        var articleItems = (await _articles.GetLatestAsync(25)).Select(a => (
            Date: a.CreatedAtUtc, a.Title, Url: $"{baseUrl}/yazilar/{a.Slug}", Guid: $"{baseUrl}/yazilar/{a.Slug}",
            a.Summary, Tags: new[] { a.Category }));

        foreach (var (date, title, itemUrl, guid, summary, tags) in noteItems.Concat(articleItems).OrderByDescending(i => i.Date).Take(30))
        {
            var item = new XElement("item",
                new XElement("title", title),
                new XElement("link", itemUrl),
                // Kimlik eski adreste kalır; yoksa okuyucular bütün notları yeni sanıp bir daha gösterir
                new XElement("guid", new XAttribute("isPermaLink", "true"), guid),
                new XElement("pubDate", date.ToString("R")),
                new XElement("description", summary));
            foreach (var tag in tags) item.Add(new XElement("category", tag));
            channel.Add(item);
        }

        var rssDoc = new XDocument(
            new XDeclaration("1.0", "utf-8", null),
            new XElement("rss", new XAttribute("version", "2.0"), channel));

        var xml = rssDoc.Declaration + Environment.NewLine + rssDoc.Root;
        return Content(xml, "application/rss+xml", Encoding.UTF8);
    }

    [HttpPost]
    [Authorize(Policy = Permissions.Notlar.Write)]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("write-policy")]
    public async Task<IActionResult> Create([FromForm] NoteCreateInputModel model)
    {
        var isAdmin = DivanPermissions.IsAnyAdmin(User);
        if (!Permissions.HasPermission(User, Permissions.Notlar.Write))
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
                .FirstOrDefault() ?? T("Geçersiz form verisi.", "Invalid form data.");
            return Json(new { success = false, message = firstError });
        }

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
        var authorName = PublicName.Of(User.Identity?.Name);

        var (success, message, note) = await _noteService.CreateNoteAsync(
            model.Title, model.Content, model.IsPinned, model.Visibility, model.Tags, userId, authorName, isAdmin);

        return Json(new { success, message, noteId = note?.Id });
    }

    [HttpPost]
    [Authorize(Policy = Permissions.Notlar.Write)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit([FromForm] NoteEditInputModel model)
    {
        var isAdmin = DivanPermissions.IsAnyAdmin(User);
        if (!Permissions.HasPermission(User, Permissions.Notlar.Write))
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
            return Json(new { success = false, message = T("Geçersiz veri.", "Invalid data.") });
        }

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
        var (success, message) = await _noteService.UpdateNoteAsync(
            model.Id, model.Title, model.Content, model.IsPinned, model.Visibility, model.Tags, userId, isAdmin);

        return Json(new { success, message });
    }

    [HttpPost]
    [Authorize(Policy = Permissions.Notlar.Delete)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        var isAdmin = DivanPermissions.IsAnyAdmin(User);
        if (!Permissions.HasPermission(User, Permissions.Notlar.Delete))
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
