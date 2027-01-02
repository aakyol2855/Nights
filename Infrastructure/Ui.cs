using System.Globalization;
using Microsoft.AspNetCore.Html;

namespace Nights.Infrastructure;

/// <summary>Görünümlerin ortak yardımcıları: iki dilli kısa metin ve tek çizgi kalınlığında simge takımı.</summary>
public static class Ui
{
    /// <summary>Nights.csproj içindeki sürüm.</summary>
    public static string AppVersion { get; } = typeof(Ui).Assembly.GetName().Version?.ToString(3) ?? "?";

    public static bool En => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "en";

    public static string T(string tr, string en) => En ? en : tr;

    /// <summary>İki oyuncunun aynı anda gördüğü kayıtlar iki dilde saklanır; <see cref="Pick"/> görüntüleyenin dilini seçer.</summary>
    public static string Both(string tr, string en) => $"{tr}{Separator}{en}";

    public static string Pick(string text)
    {
        var at = text.IndexOf(Separator);
        return at < 0 ? text : En ? text[(at + 1)..] : text[..at];
    }

    private const char Separator = '\u001f';

    /// <summary>Yazı kategorileri veritabanında Türkçe durur; bilinenlerin İngilizce karşılığı burada gösterilir.</summary>
    public static string Category(string name) => En && CategoriesEn.TryGetValue(ArticleLabels.Key(name), out var en) ? en : name;

    private static readonly Dictionary<string, string> CategoriesEn = new Dictionary<string, string>
    {
        ["Tefekkür"] = "Contemplation",
        ["Hikmet"] = "Wisdom",
        ["Ahlak"] = "Ethics",
        ["Düşünce"] = "Thought",
        ["Dini"] = "Religious",
        ["Din"] = "Religion",
        ["Hikmetli Yazılar"] = "Reflective Writing",
        ["Toplum"] = "Society",
        ["Gönül Sohbetleri"] = "Heartfelt Talks",
        ["Genel"] = "General",
    }.ToDictionary(x => ArticleLabels.Key(x.Key), x => x.Value);

    public static IHtmlContent Icon(string name, string? cssClass = null) => new HtmlString(
        $"<svg class=\"icon{(cssClass == null ? "" : " " + cssClass)}\" viewBox=\"0 0 24 24\" fill=\"none\" stroke=\"currentColor\" stroke-width=\"1.6\" stroke-linecap=\"round\" stroke-linejoin=\"round\" aria-hidden=\"true\">{Shapes[name]}</svg>");

    private static readonly Dictionary<string, string> Shapes = new(StringComparer.Ordinal)
    {
        ["home"] = "<path d='M4 10.5 12 4l8 6.500V20h-5v-6H9v6H4z'/>",
        ["code"] = "<path d='m8 7-5 5 5 5M16 7l5 5-5 5'/>",
        ["archive"] = "<path d='M3 5h18v4H3zM5 9v10h14V9M10 13h4'/>",
        ["image"] = "<rect x='3' y='5' width='18' height='14' rx='1.5'/><circle cx='8.5' cy='10' r='1.5'/><path d='m4 18 5.500-5 3.500 3 3-2.500 4.500 4'/>",
        ["book"] = "<path d='M12 6.500C10 5 7 4.500 3.500 4.500V18c3.500 0 6.500.500 8.500 2 2-1.500 5-2 8.500-2V4.500C17 4.500 14 5 12 6.500zM12 6.500V20'/>",
        ["notebook"] = "<path d='M7 3h12v18H7zM7 3v18M4 7h3M4 12h3M4 17h3M11 8h5M11 12h5'/>",
        ["globe"] = "<circle cx='12' cy='12' r='9'/><path d='M3 12h18M12 3c3 3 3 15 0 18M12 3c-3 3-3 15 0 18'/>",
        ["game"] = "<path d='M7 8h10a5 5 0 0 1 4.800 6.300l-.6 2.200a2.300 2.300 0 0 1-4 .8L15.500 15h-7l-1.700 2.300a2.300 2.300 0 0 1-4-.8l-.6-2.200A5 5 0 0 1 7 8zM8 10.500v3M6.500 12h3M16 11.500h.01M18 13h.01'/>",
        ["tasks"] = "<path d='m4 6 1.500 1.500L8 5M4 12l1.500 1.500L8 11M4 18l1.500 1.500L8 17M11 6.500h9M11 12.500h9M11 18.500h9'/>",
        ["user"] = "<circle cx='12' cy='8' r='4'/><path d='M4.500 20.500a7.500 7.500 0 0 1 15 0'/>",
        ["users"] = "<circle cx='9' cy='8' r='3.500'/><path d='M2.500 20a6.500 6.500 0 0 1 13 0M16 4.800a3.500 3.500 0 0 1 0 6.400M18 14.500a6.500 6.500 0 0 1 3.500 5.500'/>",
        ["shield"] = "<path d='M12 3 5 6v5.500c0 4.300 2.900 7.700 7 9.500 4.100-1.800 7-5.200 7-9.500V6z'/>",
        ["chart"] = "<path d='M4 4v16h16M8 16v-4M12.500 16V8M17 16v-6'/>",
        ["puzzle"] = "<path d='M5 8h4a2 2 0 1 1 4 0h4v4a2 2 0 1 1 0 4v4H5z'/>",
        ["cards"] = "<rect x='3' y='7' width='12' height='14' rx='1.500'/><path d='M8 4h11a2 2 0 0 1 2 2v11'/>",
        ["trash"] = "<path d='M4 7h16M9 7V4h6v3M6 7l1 13h10l1-13M10 11v5M14 11v5'/>",
        ["log"] = "<path d='M6 3h9l4 4v14H6zM15 3v4h4M9 12h7M9 16h5'/>",
        ["wrench"] = "<path d='M14.500 6.500a4 4 0 0 1 5-1l-2.700 2.700 1.500 1.500L21 7a4 4 0 0 1-5.500 4.600L8 19.500a2 2 0 0 1-3-3l7.800-7.300a4 4 0 0 1 1.700-2.700z'/>",
        ["settings"] = "<path d='M4 7h9M17 7h3M4 17h3M11 17h9'/><circle cx='15' cy='7' r='2'/><circle cx='9' cy='17' r='2'/>",
        ["mail"] = "<rect x='3' y='5' width='18' height='14' rx='1.500'/><path d='m4 7 8 6 8-6'/>",
        ["search"] = "<circle cx='11' cy='11' r='6.500'/><path d='m16 16 4.500 4.500'/>",
        ["logout"] = "<path d='M14 4H5v16h9M10 12h11M17.500 8.500 21 12l-3.500 3.500'/>",
        ["lock"] = "<rect x='5' y='11' width='14' height='9' rx='1.500'/><path d='M8 11V8a4 4 0 0 1 8 0v3'/>",
        ["cpu"] = "<rect x='6' y='6' width='12' height='12' rx='1.500'/><path d='M10 10h4v4h-4zM9 3v3M15 3v3M9 18v3M15 18v3M3 9h3M3 15h3M18 9h3M18 15h3'/>",
        ["key"] = "<circle cx='8' cy='15' r='4.500'/><path d='M11.500 11.500 20 3M16 7l3 3'/>",
        ["bell"] = "<path d='M6 16V11a6 6 0 0 1 12 0v5l2 2H4zM10 21h4'/>",
        ["calendar"] = "<rect x='4' y='5' width='16' height='15' rx='1.500'/><path d='M4 10h16M8 3v4M16 3v4'/>",
        ["clock"] = "<circle cx='12' cy='12' r='9'/><path d='M12 7v5l3.500 2'/>",
        ["pin"] = "<path d='M12 21c4-5 6.500-8 6.500-11.500a6.500 6.500 0 0 0-13 0C5.500 13 8 16 12 21z'/><circle cx='12' cy='9.500' r='2.300'/>",
        ["trophy"] = "<path d='M7 4h10v5a5 5 0 0 1-10 0zM7 6H4a3 3 0 0 0 3 4M17 6h3a3 3 0 0 1-3 4M12 14v4M8 20h8'/>",
        ["swords"] = "<path d='m5 4 11 11M19 4 8 15M4 15l5 5M20 15l-5 5M7 17l-3 3M17 17l3 3'/>",
        ["comment"] = "<path d='M4 5h16v11H10l-4 4v-4H4z'/>",
        ["pen"] = "<path d='m4 20 1-4.500L16.500 4 20 7.500 8.500 19zM14 6.500l3.500 3.500'/>",
        ["plus"] = "<path d='M12 5v14M5 12h14'/>",
        ["check"] = "<path d='m5 12.500 4.500 4.500L19 7'/>",
        ["close"] = "<path d='m6 6 12 12M18 6 6 18'/>",
        ["warning"] = "<path d='M12 4 2.500 20h19zM12 10v4.500M12 17.300h.01'/>",
        ["info"] = "<circle cx='12' cy='12' r='9'/><path d='M12 11v5.500M12 7.700h.01'/>",
        ["link"] = "<path d='M10 14a4 4 0 0 0 5.700 0l3-3A4 4 0 0 0 13 5.300l-1 1M14 10a4 4 0 0 0-5.700 0l-3 3a4 4 0 0 0 5.700 5.700l1-1'/>",
        ["save"] = "<path d='M5 4h11l3 3v13H5zM8 4v5h7V4M8 20v-6h8v6'/>",
        ["refresh"] = "<path d='M20 11a8 8 0 0 0-14.500-4L4 9M4 4v5h5M4 13a8 8 0 0 0 14.500 4L20 15M20 20v-5h-5'/>",
        ["download"] = "<path d='M12 4v11M7.500 11 12 15.500 16.500 11M4 20h16'/>",
        ["arrow"] = "<path d='M4 12h16M14 6l6 6-6 6'/>",
        ["back"] = "<path d='M20 12H4M10 6l-6 6 6 6'/>",
        ["caret"] = "<path d='m7 10 5 5 5-5'/>",
        ["menu"] = "<path d='M4 7h16M4 12h16M4 17h16'/>",
        ["flame"] = "<path d='M12 3c1 4 6 6 6 11a6 6 0 0 1-12 0c0-2 1-3.500 2-4.500.5 1.500 1.500 2 2.500 2C10 9 10.500 5.500 12 3z'/>",
        ["star"] = "<path d='m12 3 2.700 5.700 6.300.8-4.600 4.300 1.200 6.200L12 17l-5.600 3 1.200-6.200L3 9.500l6.300-.8z'/>",
        ["eye"] = "<path d='M2.500 12S6 5.500 12 5.500 21.500 12 21.500 12 18 18.500 12 18.500 2.500 12 2.500 12z'/><circle cx='12' cy='12' r='2.800'/>",
        ["play"] = "<path d='M7 4.500v15l12-7.500z'/>",
        ["bat"] = "<path d='M12 8.500 10.300 5.500v4C8.500 7.500 5.500 6.800 2 7.500c1.600 1.500 2.300 3.600 2.300 6.500 1.800-.9 3.300-.6 4.200.8 1.300.3 2.600 1.900 3.500 4.700.900-2.800 2.200-4.400 3.500-4.700.900-1.400 2.400-1.700 4.200-.8 0-2.900.7-5 2.300-6.500-3.500-.7-6.500 0-8.300 2v-4z'/>",
        ["minaret"] = "<path d='M12 2v2.500M9.500 9 12 4.500 14.500 9zM10.500 9v3.500M13.500 9v3.500M8.500 12.500h7V15h-7zM10 15v6M14 15v6M7 21h10'/>",
        ["eclipse"] = "<circle cx='12' cy='12' r='5'/><path d='M12 2v2.500M12 19.500V22M2 12h2.500M19.500 12H22M5 5l1.700 1.700M17.300 17.300 19 19M19 5l-1.700 1.700M6.700 17.300 5 19'/>",
        ["server"] = "<rect x='4' y='4' width='16' height='7' rx='1.500'/><rect x='4' y='13' width='16' height='7' rx='1.500'/><path d='M8 7.500h.01M8 16.500h.01'/>",
    };
}
