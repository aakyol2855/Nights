using Microsoft.Net.Http.Headers;
using Nights.Services.Games.Modules;

namespace Nights.Infrastructure.Middleware;

/// <summary>
/// Eski sayfa adreslerini (/Projects, /Oyunhane/Play/…) tek adımda yeni küçük harfli Türkçe adrese 301 ile taşır.
/// Yalnızca sayfa açan GET/HEAD isteklerine bakar; formlar, API, SignalR ve görsel yolları aynen kalır.
/// </summary>
public sealed class LegacyUrlMiddleware(RequestDelegate next)
{
    private static readonly Dictionary<string, string> Moved = new(StringComparer.OrdinalIgnoreCase)
    {
        ["/Projects"] = "/projeler",
        ["/Projects/Index"] = "/projeler",
        ["/Memories"] = "/hatiralar",
        ["/Memories/Index"] = "/hatiralar",
        ["/Articles"] = "/yazilar",
        ["/Notes"] = "/not-defteri",
        ["/Notes/Index"] = "/not-defteri",
        ["/Notes/Rss"] = "/rss",
        ["/Journal/Rss"] = "/rss",
        ["/DilKartlari"] = "/dil-kartlari",
        ["/Flashcards"] = "/dil-kartlari",
        ["/Oyunhane/GunlukBulmaca"] = "/oyunhane/gunluk-bulmaca",
        ["/Oyunhane/GunlukSudoku"] = "/oyunhane/gunluk-sudoku",
        ["/Oyunhane/Sudoku1v1"] = "/oyunhane/sudoku-arena",
        ["/Oyunhane/SudokuArena"] = "/oyunhane/sudoku-arena",
        ["/Home/Privacy"] = "/gizlilik",
    };

    private static readonly (string Old, string New)[] MovedPrefixes =
    [
        ("/Projects/Detail/", "/projeler/"),
        ("/Notes/Detail/", "/not-defteri/"),
        ("/Oyunhane/Play/", "/oyunhane/"),
    ];

    // Bu bölümlerde büyük harfli yazım da tek adrese toplanır
    private static readonly string[] Sections =
        ["/projeler", "/hatiralar", "/yazilar", "/not-defteri", "/dil-kartlari", "/oyunhane", "/hakkimda", "/rss"];

    public Task InvokeAsync(HttpContext context)
    {
        var request = context.Request;
        if ((HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method)) &&
            Target(request.Path.Value) is { } target)
        {
            context.Response.StatusCode = StatusCodes.Status301MovedPermanently;
            context.Response.Headers[HeaderNames.Location] = new PathString(target).ToUriComponent() + request.QueryString.ToUriComponent();
            return Task.CompletedTask;
        }
        return next(context);
    }

    /// <summary>Taşınmış bir adresse yenisini, değilse null döner. Dönen adres bir daha taşınmaz.</summary>
    public static string? Target(string? path)
    {
        if (string.IsNullOrEmpty(path) || path == "/") return null;
        var clean = path.TrimEnd('/');

        string? target = Moved.GetValueOrDefault(clean);
        if (target == null)
        {
            foreach (var (old, fresh) in MovedPrefixes)
            {
                if (clean.Length > old.Length && clean.StartsWith(old, StringComparison.OrdinalIgnoreCase))
                {
                    target = fresh + clean[old.Length..].ToLowerInvariant();
                    break;
                }
            }
        }
        if (target == null)
        {
            var lower = clean.ToLowerInvariant();
            if (lower != clean && Sections.Any(s => lower == s || lower.StartsWith(s + "/", StringComparison.Ordinal)))
                target = lower;
        }

        // Adı değişen oyun da ikinci bir yönlendirmeye kalmadan doğru yere gider
        return (target ?? clean) == $"/oyunhane/{MinareMysticaGameModule.OldSlug}"
            ? $"/oyunhane/{MinareMysticaGameModule.GameSlug}"
            : target;
    }
}
