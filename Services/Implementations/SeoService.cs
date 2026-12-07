using System.Text;
using System.Xml.Linq;
using Microsoft.Extensions.Caching.Memory;
using Nights.Services.Games;
using Nights.Services.Interfaces;

namespace Nights.Services.Implementations;

public sealed class SeoService : ISeoService
{
    private const string DefaultProductionBaseUrl = "https://aakyol.com.tr";
    private const string SitemapCacheKey = "divan_seo_sitemap_xml";
    private const string LlmsCacheKey = "divan_seo_llms_txt";

    private readonly IProjectService _projectService;
    private readonly INoteService _noteService;
    private readonly IMemoryService _memoryService;
    private readonly IArticleNoteService _articleNoteService;
    private readonly IGameRegistryService _gameRegistry;
    private readonly IMemoryCache _cache;
    private readonly IConfiguration _configuration;
    private readonly IHostEnvironment _env;

    public SeoService(
        IProjectService projectService,
        INoteService noteService,
        IMemoryService memoryService,
        IArticleNoteService articleNoteService,
        IGameRegistryService gameRegistry,
        IMemoryCache cache,
        IConfiguration configuration,
        IHostEnvironment env)
    {
        _projectService = projectService;
        _noteService = noteService;
        _memoryService = memoryService;
        _articleNoteService = articleNoteService;
        _gameRegistry = gameRegistry;
        _cache = cache;
        _configuration = configuration;
        _env = env;
    }

    public string GetCanonicalBaseUrl(HttpRequest? request = null)
    {
        var configured = _configuration["Seo:BaseUrl"];
        string resolved;

        if (!string.IsNullOrWhiteSpace(configured))
        {
            resolved = configured.Trim().TrimEnd('/');
        }
        else if (!_env.IsDevelopment())
        {
            // Üretim ortamında iç IP (örn. Tailscale/localhost:5000) sızıntısını önlemek için sabit canonical domain kullanılır
            resolved = DefaultProductionBaseUrl;
        }
        else if (request != null && request.Host.HasValue &&
            !request.Host.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase) &&
            !request.Host.Host.Equals("127.0.0.1", StringComparison.OrdinalIgnoreCase))
        {
            resolved = $"{request.Scheme}://{request.Host}".TrimEnd('/');
        }
        else
        {
            resolved = DefaultProductionBaseUrl;
        }

        // Üretim ortamında canonical, OG ve JSON-LD URL'leri kesinlikle https:// şemasıyla üretilir
        if (!_env.IsDevelopment() && resolved.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
        {
            resolved = "https://" + resolved["http://".Length..];
        }

        return resolved;
    }

    public string BuildRobotsTxt(string baseUrl)
    {
        var cleanBase = string.IsNullOrWhiteSpace(baseUrl) ? DefaultProductionBaseUrl : baseUrl.TrimEnd('/');
        var sb = new StringBuilder();

        string[] allowedBots =
        [
            "Googlebot",
            "Google-Extended",
            "OAI-SearchBot",
            "GPTBot",
            "ClaudeBot",
            "PerplexityBot",
            "*"
        ];

        foreach (var bot in allowedBots)
        {
            sb.AppendLine($"User-agent: {bot}");
            sb.AppendLine("Allow: /");
            sb.AppendLine("Disallow: /Admin");
            sb.AppendLine("Disallow: /yonetim-x9k2m");
            sb.AppendLine("Disallow: /Identity");
            sb.AppendLine("Disallow: /api/");
            sb.AppendLine("Disallow: /Tasniflow");
            sb.AppendLine();
        }

        sb.AppendLine($"Sitemap: {cleanBase}/sitemap.xml");
        sb.AppendLine($"# AI / LLM Context: {cleanBase}/llms.txt");
        return sb.ToString();
    }

    public async Task<string> BuildSitemapXmlAsync(string baseUrl, CancellationToken ct = default)
    {
        var cleanBase = string.IsNullOrWhiteSpace(baseUrl) ? DefaultProductionBaseUrl : baseUrl.TrimEnd('/');
        var cacheKey = $"{SitemapCacheKey}_{cleanBase}";

        return await _cache.GetOrCreateAsync(cacheKey, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(10);

            XNamespace ns = "http://www.sitemaps.org/schemas/sitemap/0.9";
            var urlset = new XElement(ns + "urlset");
            var today = DateTime.UtcNow.ToString("yyyy-MM-dd");

            void AddUrl(string path, string lastMod, string changeFreq, string priority)
            {
                var loc = path.StartsWith("http", StringComparison.OrdinalIgnoreCase)
                    ? path
                    : $"{cleanBase}{(path.StartsWith('/') ? path : "/" + path)}";

                urlset.Add(new XElement(ns + "url",
                    new XElement(ns + "loc", loc),
                    new XElement(ns + "lastmod", lastMod),
                    new XElement(ns + "changefreq", changeFreq),
                    new XElement(ns + "priority", priority)));
            }

            // Ana kamuya açık sayfalar
            AddUrl("/", today, "weekly", "1.0");
            AddUrl("/Projects", today, "weekly", "0.9");
            AddUrl("/Oyunhane", today, "weekly", "0.85");
            AddUrl("/Oyunhane/GunlukBulmaca", today, "daily", "0.85");
            AddUrl("/Oyunhane/GunlukSudoku", today, "daily", "0.85");
            AddUrl("/Oyunhane/Sudoku1v1", today, "weekly", "0.8");
            AddUrl("/yazilar", today, "weekly", "0.85");
            AddUrl("/DilKartlari", today, "weekly", "0.8");
            AddUrl("/Notes", today, "daily", "0.8");
            AddUrl("/Memories", today, "daily", "0.75");
            AddUrl("/Journal/Rss", today, "daily", "0.6");

            // Yayınlanmış Notlar & Yazılar (/yazilar/{slug})
            var articles = await _articleNoteService.GetPublishedArticlesAsync(ct: ct);
            foreach (var art in articles)
            {
                var mod = (art.UpdatedAtUtc ?? art.CreatedAtUtc).ToUniversalTime().ToString("yyyy-MM-dd");
                AddUrl($"/yazilar/{art.Slug}", mod, "monthly", "0.8");
            }

            // Aktif Projeler
            var projects = await _projectService.GetActiveProjectsAsync();
            foreach (var p in projects)
            {
                var mod = p.CreatedAt.ToUniversalTime().ToString("yyyy-MM-dd");
                AddUrl($"/Projects/Detail/{p.Id}", mod, "monthly", "0.8");
            }

            // Oyunhane Modülleri (Mübareze, Sudoku vb.)
            foreach (var game in _gameRegistry.GetActiveGames())
            {
                AddUrl($"/Oyunhane/Play/{game.Slug}", today, "weekly", "0.8");
            }

            // Yalnızca Herkese Açık (Public) Varaklar / Günlük Yazıları
            var publicNotes = await _noteService.GetPublicNotesForRssAsync(100);
            foreach (var note in publicNotes)
            {
                var mod = (note.UpdatedAt ?? note.CreatedAt).ToUniversalTime().ToString("yyyy-MM-dd");
                AddUrl($"/Notes/Detail/{note.Id}", mod, "monthly", "0.75");
            }

            var doc = new XDocument(new XDeclaration("1.0", "utf-8", null), urlset);
            return doc.Declaration + Environment.NewLine + doc.Root;
        }) ?? string.Empty;
    }

    public async Task<string> BuildLlmsTxtAsync(string baseUrl, CancellationToken ct = default)
    {
        var cleanBase = string.IsNullOrWhiteSpace(baseUrl) ? DefaultProductionBaseUrl : baseUrl.TrimEnd('/');
        var cacheKey = $"{LlmsCacheKey}_{cleanBase}";

        return await _cache.GetOrCreateAsync(cacheKey, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(10);

            var projects = await _projectService.GetActiveProjectsAsync();
            var publicNotes = await _noteService.GetPublicNotesForRssAsync(15);
            var approvedMemories = await _memoryService.GetApprovedMemoriesAsync();
            var games = _gameRegistry.GetActiveGames();

            var sb = new StringBuilder();
            sb.AppendLine("# DİVAN (Nights) — Abdulvahab Akyol");
            sb.AppendLine();
            sb.AppendLine("> Abdulvahab Akyol (Full-Stack .NET & Yazılım Geliştirici) tarafından geliştirilen kişisel dijital arşiv, canlı proje laboratuvarı, teknik varaklar (günlük) ve strateji oyun platformu.");
            sb.AppendLine();
            sb.AppendLine("## Sahibi & Geliştirici");
            sb.AppendLine("- **Ad Soyad:** Abdulvahab Akyol");
            sb.AppendLine("- **Uzmanlık:** Full-Stack .NET (ASP.NET Core, C#, EF Core, SQL Server), Linux/Container Orkestrasyonu (Podman/Docker, YARP), Web Güvenliği ve Modern Arayüz Mimarisi");
            sb.AppendLine($"- **Web Sitesi:** {cleanBase}");
            sb.AppendLine();
            sb.AppendLine("## Platform Modülleri");
            sb.AppendLine($"- [Ana Sayfa]({cleanBase}/): DİVAN dijital arşivine giriş, öne çıkan projeler ve son kamuya açık varaklar.");
            sb.AppendLine($"- [İmalathane / Projeler]({cleanBase}/Projects): Geliştirilen yazılım projeleri, teknik mimari dokümanları ve izole container tabanlı canlı demo laboratuvarı.");
            sb.AppendLine($"- [Oyunhane]({cleanBase}/Oyunhane): Mübareze Osmanlı temalı sıra tabanlı kart/strateji oyunu (Yapay Zeka & PvP) ve Sudoku.");
            sb.AppendLine($"- [Varaklar / Günlük]({cleanBase}/Notes): Herkese açık teknik notlar, yazılım mimarisi yazıları ve RSS akışı.");
            sb.AppendLine($"- [Albüm-i Hâtıra]({cleanBase}/Memories): Onaylı ziyaretçi anıları, fotoğraf zaman çizelgesi ve yorumlar ({approvedMemories.Count} onaylı anı).");
            sb.AppendLine();

            if (projects.Any())
            {
                sb.AppendLine("## Öne Çıkan Projeler");
                foreach (var p in projects.Take(12))
                {
                    var tech = string.IsNullOrWhiteSpace(p.TechStack) ? string.Empty : $" ({p.TechStack})";
                    var summary = string.IsNullOrWhiteSpace(p.Summary) ? string.Empty : $": {p.Summary}";
                    sb.AppendLine($"- [{p.Title}]({cleanBase}/Projects/Detail/{p.Id}){tech}{summary}");
                }
                sb.AppendLine();
            }

            if (games.Any())
            {
                sb.AppendLine("## Oyunhane & Mübareze");
                foreach (var g in games)
                {
                    sb.AppendLine($"- [{g.Title}]({cleanBase}/Oyunhane/Play/{g.Slug}): {g.Description}");
                }
                sb.AppendLine();
            }

            if (publicNotes.Any())
            {
                sb.AppendLine("## Son Kamuya Açık Teknik Varaklar");
                foreach (var n in publicNotes.Take(10))
                {
                    sb.AppendLine($"- [{n.Title}]({cleanBase}/Notes/Detail/{n.Id}) ({n.CreatedAt:yyyy-MM-dd})");
                }
                sb.AppendLine();
            }

            sb.AppendLine("## İndeksleme & Beslemeler");
            sb.AppendLine($"- [Sitemap XML]({cleanBase}/sitemap.xml)");
            sb.AppendLine($"- [Robots.txt]({cleanBase}/robots.txt)");
            sb.AppendLine($"- [RSS Akışı (Public Varaklar)]({cleanBase}/Journal/Rss)");

            return sb.ToString();
        }) ?? string.Empty;
    }
}
