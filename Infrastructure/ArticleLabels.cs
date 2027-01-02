using System.Globalization;
using System.Text.RegularExpressions;
using Nights.Services.Implementations;

namespace Nights.Infrastructure;

/// <summary>
/// Bir yazının kategorileri ve hashtagleri veritabanında virgülle ayrılmış durur.
/// "Tefekkür" ile "tefekkur" aynı etiket sayılır; böylece liste yinelenen adlarla dolmaz.
/// </summary>
public static partial class ArticleLabels
{
    public const string DefaultCategory = "Genel";
    public const int MaxStored = 1000;
    private const int MaxLength = 40;
    private const int MaxCount = 24;
    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");

    public static string Key(string label) => MedicalCardPackageService.Normalize(label);

    public static List<string> Categories(string? stored) => Split(stored, CategorySeparator());

    public static List<string> Tags(string? stored) =>
        Split(stored, TagSeparator()).Select(t => t.ToLower(Turkish)).ToList();

    /// <summary>Var olan bir adın farklı yazılışı yerine kayıtlı olanı kullanır.</summary>
    public static string? Join(IEnumerable<string> labels, IEnumerable<string> known)
    {
        var names = known.DistinctBy(Key).ToDictionary(Key);
        var result = labels.Select(l => names.GetValueOrDefault(Key(l), l)).DistinctBy(Key).Take(MaxCount).ToList();
        return result.Count == 0 ? null : string.Join(',', result);
    }

    public static bool Has(IEnumerable<string> labels, string label) => labels.Any(l => Key(l) == Key(label));

    private static List<string> Split(string? stored, Regex separator) => separator.Split(stored ?? "")
        .Select(x => x.Trim()).Select(x => x.Length > MaxLength ? x[..MaxLength].TrimEnd() : x)
        .Where(x => Key(x).Length > 0).DistinctBy(Key).ToList();

    [GeneratedRegex(@"[,;\r\n]|\s&\s")]
    private static partial Regex CategorySeparator();

    [GeneratedRegex(@"[,;#\r\n]")]
    private static partial Regex TagSeparator();
}
