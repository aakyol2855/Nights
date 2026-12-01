namespace Nights.Services.Interfaces;

/// <summary>
/// Teknik SEO ve Yapay Zeka Keşfedilebilirliği (GEO / LLMO) üretim servisi.
/// robots.txt, sitemap.xml ve llms.txt çıktılarını katmanlı mimari üzerinden üretir.
/// </summary>
public interface ISeoService
{
    string GetCanonicalBaseUrl(HttpRequest? request = null);
    string BuildRobotsTxt(string baseUrl);
    Task<string> BuildSitemapXmlAsync(string baseUrl, CancellationToken ct = default);
    Task<string> BuildLlmsTxtAsync(string baseUrl, CancellationToken ct = default);
}
