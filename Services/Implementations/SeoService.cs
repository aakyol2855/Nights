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
    private readonly Nights.Infrastructure.SiteImages _images;
    private readonly IHostEnvironment _env;

    public SeoService(
        IProjectService projectService,
        INoteService noteService,
        IMemoryService memoryService,
        IArticleNoteService articleNoteService,
        IGameRegistryService gameRegistry,
        IMemoryCache cache,
        IConfiguration configuration,
        Nights.Infrastructure.SiteImages images,
        IHostEnvironment env)
    {
        _projectService = projectService;
        _noteService = noteService;
        _memoryService = memoryService;
        _articleNoteService = articleNoteService;
        _gameRegistry = gameRegistry;
        _cache = cache;
        _configuration = configuration;
        _images = images;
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
            AddUrl("/projeler", today, "weekly", "0.9");
            AddUrl("/oyunhane", today, "weekly", "0.85");
            AddUrl("/oyunhane/gunluk-bulmaca", today, "daily", "0.85");
            AddUrl("/oyunhane/gunluk-sudoku", today, "daily", "0.85");
            AddUrl("/oyunhane/sudoku-arena", today, "weekly", "0.8");
            AddUrl("/yazilar", today, "weekly", "0.85");
            AddUrl("/dil-kartlari", today, "weekly", "0.8");
            AddUrl("/not-defteri", today, "daily", "0.8");
            AddUrl("/hatiralar", today, "daily", "0.75");
            if (_images.AboutReady) AddUrl("/hakkimda", today, "monthly", "0.7");
            AddUrl("/iletisim", today, "yearly", "0.4");
            AddUrl("/gizlilik", today, "yearly", "0.3");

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
                AddUrl($"/projeler/{p.Id}", mod, "monthly", "0.8");
            }

            // Oyunhane Modülleri (Mübareze, Sudoku vb.)
            foreach (var game in _gameRegistry.GetActiveGames())
            {
                AddUrl($"/oyunhane/{game.Slug}", today, "weekly", "0.8");
            }

            // Yalnızca Herkese Açık (Public) Varaklar / Günlük Yazıları
            var publicNotes = await _noteService.GetPublicNotesForRssAsync(100);
            foreach (var note in publicNotes)
            {
                var mod = (note.UpdatedAt ?? note.CreatedAt).ToUniversalTime().ToString("yyyy-MM-dd");
                AddUrl($"/not-defteri/{note.Id}", mod, "monthly", "0.75");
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
            sb.AppendLine("> Abdulvahab Akyol (Full-Stack .NET & Yazılım Geliştirici) tarafından geliştirilen kişisel dijital arşiv, canlı proje laboratuvarı, teknik notlar ve strateji oyun platformu.");
            sb.AppendLine();
            sb.AppendLine("## Sahibi & Geliştirici");
            sb.AppendLine("- **Ad Soyad:** Abdulvahab Akyol");
            sb.AppendLine("- **Uzmanlık:** Full-Stack .NET (ASP.NET Core, C#, EF Core, SQL Server), Linux/Container Orkestrasyonu (Podman/Docker, YARP), Web Güvenliği ve Modern Arayüz Mimarisi");
            sb.AppendLine($"- **Web Sitesi:** {cleanBase}");
            sb.AppendLine();
            sb.AppendLine("## Platform Modülleri");
            sb.AppendLine($"- [Ana Sayfa]({cleanBase}/): DİVAN dijital arşivine giriş, öne çıkan projeler ve son eklenen yazı ve notlar.");
            sb.AppendLine($"- [Projeler]({cleanBase}/projeler): Geliştirilen yazılım projeleri, teknik mimari dokümanları ve izole container tabanlı canlı demo laboratuvarı.");
            sb.AppendLine($"- [Oyunhane]({cleanBase}/oyunhane): Mübareze Osmanlı temalı sıra tabanlı kart/strateji oyunu (Yapay Zeka & PvP) ve Sudoku.");
            sb.AppendLine($"- [Not Defteri]({cleanBase}/not-defteri): Herkese açık teknik notlar.");
            sb.AppendLine($"- [Yazılar]({cleanBase}/yazilar): Hikmetli yazılar ve okuma arşivi.");
            sb.AppendLine($"- [Dil Kartları]({cleanBase}/dil-kartlari): Kelime kartları ve aralıklı tekrar.");
            sb.AppendLine($"- [Hatıralar]({cleanBase}/hatiralar): Onaylı ziyaretçi hatıraları, fotoğraf zaman çizelgesi ve yorumlar ({approvedMemories.Count} onaylı hatıra).");
            sb.AppendLine();

            if (projects.Any())
            {
                sb.AppendLine("## Öne Çıkan Projeler");
                foreach (var p in projects.Take(12))
                {
                    var tech = string.IsNullOrWhiteSpace(p.TechStack) ? string.Empty : $" ({p.TechStack})";
                    var summary = string.IsNullOrWhiteSpace(p.Summary) ? string.Empty : $": {p.Summary}";
                    sb.AppendLine($"- [{p.Title}]({cleanBase}/projeler/{p.Id}){tech}{summary}");
                }
                sb.AppendLine();
            }

            if (games.Any())
            {
                sb.AppendLine("## Oyunhane & Mübareze");
                foreach (var g in games)
                {
                    sb.AppendLine($"- [{g.Title}]({cleanBase}/oyunhane/{g.Slug}): {g.Description}");
                }
                sb.AppendLine();
            }

            if (publicNotes.Any())
            {
                sb.AppendLine("## Son Herkese Açık Notlar");
                foreach (var n in publicNotes.Take(10))
                {
                    sb.AppendLine($"- [{n.Title}]({cleanBase}/not-defteri/{n.Id}) ({n.CreatedAt:yyyy-MM-dd})");
                }
                sb.AppendLine();
            }

            sb.AppendLine("## İndeksleme & Beslemeler");
            sb.AppendLine($"- [Sitemap XML]({cleanBase}/sitemap.xml)");
            sb.AppendLine($"- [Robots.txt]({cleanBase}/robots.txt)");
            sb.AppendLine($"- [RSS Akışı]({cleanBase}/rss)");

            return sb.ToString();
        }) ?? string.Empty;
    }
}
