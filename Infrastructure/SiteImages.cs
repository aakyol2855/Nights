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

    /// <summary>Oyunun gerçek ekran görüntüsünden üretilen önizleme (images/games/previews).</summary>
    public string? Preview(string slug)
        => (Ui.En ? PreviewFile(slug + "-en") : null) ?? PreviewFile(slug);

    private string? PreviewFile(string name)
    {
        var file = env.WebRootFileProvider.GetFileInfo($"images/games/previews/{name}.webp");
        return file.Exists ? $"/images/games/previews/{name}.webp?v={file.LastModified.ToUnixTimeSeconds()}" : null;
    }

    public string Pick(string name, string fallback) => Find(name) ?? fallback;

    /// <summary>
    /// Yazının görseli: kategorileri "Hikmet,Ahlak" ise önce kategori-hikmet-ahlak, sonra kategori-hikmet ve kategori-ahlak aranır.
    /// </summary>
    public string? Category(string? category) =>
        CategoryFile(category) ?? ArticleLabels.Categories(category).Select(CategoryFile).FirstOrDefault(x => x != null);

    private string? CategoryFile(string? category)
    {
        if (string.IsNullOrWhiteSpace(category)) return null;
        var folded = category.ToLower(new System.Globalization.CultureInfo("tr-TR"))
            .Replace('ı', 'i').Replace('ş', 's').Replace('ğ', 'g').Replace('ü', 'u').Replace('ö', 'o').Replace('ç', 'c').Replace('â', 'a').Replace('î', 'i');
        var slug = new string(folded.Select(c => char.IsAsciiLetterOrDigit(c) ? c : '-').ToArray());
        return Find("kategori-" + string.Join('-', slug.Split('-', StringSplitOptions.RemoveEmptyEntries)));
    }

    /// <summary>Mübareze'nin senaryo ve coğrafya görselleri; olmayanlar listede yer almaz.</summary>
    public string MubarezeJson => System.Text.Json.JsonSerializer.Serialize(new Dictionary<string, string?>
    {
        ["plevne_defense"] = Find("senaryo-plevne"),
        ["vienna_siege"] = Find("senaryo-viyana"),
        ["mohacs_charge"] = Find("senaryo-mohac"),
        ["MountainPass"] = Find("cografya-sarp-gecit"),
        ["SwampMarsh"] = Find("cografya-bataklik"),
        ["MistyValley"] = Find("cografya-puslu-vadi"),
        ["OpenSteppe"] = Find("cografya-acik-bozkir")
    }.Where(p => p.Value != null).ToDictionary());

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
