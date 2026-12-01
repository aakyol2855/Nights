using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Nights.Services.Interfaces;

namespace Nights.Controllers;

/// <summary>
/// Teknik SEO ve GEO/LLMO uç noktaları (/robots.txt, /sitemap.xml, /llms.txt).
/// Tüm veri erişimi ISeoService üzerinden yürütülür.
/// </summary>
[AllowAnonymous]
public class SeoController : Controller
{
    private readonly ISeoService _seoService;

    public SeoController(ISeoService seoService)
    {
        _seoService = seoService;
    }

    [HttpGet("/robots.txt")]
    [ResponseCache(Duration = 3600, Location = ResponseCacheLocation.Any)]
    public IActionResult RobotsTxt()
    {
        var baseUrl = _seoService.GetCanonicalBaseUrl(Request);
        var content = _seoService.BuildRobotsTxt(baseUrl);
        return Content(content, "text/plain", Encoding.UTF8);
    }

    [HttpGet("/sitemap.xml")]
    [ResponseCache(Duration = 600, Location = ResponseCacheLocation.Any)]
    public async Task<IActionResult> SitemapXml(CancellationToken ct)
    {
        var baseUrl = _seoService.GetCanonicalBaseUrl(Request);
        var xml = await _seoService.BuildSitemapXmlAsync(baseUrl, ct);
        return Content(xml, "application/xml", Encoding.UTF8);
    }

    [HttpGet("/llms.txt")]
    [ResponseCache(Duration = 600, Location = ResponseCacheLocation.Any)]
    public async Task<IActionResult> LlmsTxt(CancellationToken ct)
    {
        var baseUrl = _seoService.GetCanonicalBaseUrl(Request);
        var markdown = await _seoService.BuildLlmsTxtAsync(baseUrl, ct);
        return Content(markdown, "text/plain", Encoding.UTF8);
    }
}
