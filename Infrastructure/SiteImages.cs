using Microsoft.Extensions.FileProviders;

namespace Nights.Infrastructure;

/// <summary>
/// Sonradan eklenen site görselleri: wwwroot/images/divan klasörüne adı belli bir dosya konunca
/// (webp, jpg veya png) ilgili yerde kendiliğinden görünür, yoksa eski görsel kalır.
/// </summary>
public sealed class SiteImages(IWebHostEnvironment env)
{
    private const string Folder = "images/divan";
    private static readonly string[] Extensions = [".webp", ".jpg", ".jpeg", ".png"];

    /// <summary>Görselin adresi; dosya yoksa null. Dosya değişince adres de değişir, tarayıcı eskisini göstermez.</summary>
    public string? Find(string name)
    {
        foreach (var ext in Extensions)
        {
            var file = env.WebRootFileProvider.GetFileInfo($"{Folder}/{name}{ext}");
            if (file.Exists) return $"/{Folder}/{name}{ext}?v={file.LastModified.ToUnixTimeSeconds()}";
        }
        return null;
    }

    public string Pick(string name, string fallback) => Find(name) ?? fallback;

    /// <summary>Hakkımda sayfası ancak Türkçe metin ve fotoğraf birlikte geldiğinde açılır.</summary>
    public bool AboutReady => Text("hakkimda-tr") != null && Find("vahap") != null;

    /// <summary>Aynı klasördeki Markdown metni; dosya yoksa veya boşsa null.</summary>
    public string? Text(string name)
    {
        IFileInfo file = env.WebRootFileProvider.GetFileInfo($"{Folder}/{name}.md");
        if (!file.Exists || file.Length == 0) return null;
        using var reader = new StreamReader(file.CreateReadStream());
        var text = reader.ReadToEnd().Trim();
        return text.Length == 0 ? null : text;
    }
}
