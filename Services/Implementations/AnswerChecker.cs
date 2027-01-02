using System.Text.RegularExpressions;
using Nights.Models.Entities;

namespace Nights.Services.Implementations;

public enum AnswerVerdict { Wrong, Close, Right }

/// <summary>
/// Yazılan cevabı kartla karşılaştırır. Büyük harf, aksan, noktalama, "to" ve tanımlıklar fark etmez;
/// kartın anlamlarından birini yazmak yeter. Küçük yazım hatası "yakın" sayılır, ama yazılan şey
/// başka bir kartın cevabıysa ("gelmek" yerine "gülmek") yanlıştır.
/// </summary>
public static partial class AnswerChecker
{
    public const int MaxLength = 300;

    /// <param name="toForeign">true: Türkçesi gösterildi, yabancı karşılığı yazıldı</param>
    /// <param name="words">O yöndeki bütün kartların cevapları: <see cref="Words"/></param>
    public static AnswerVerdict Check(Flashcard card, string? answer, bool toForeign, IReadOnlySet<string> words)
    {
        if (string.IsNullOrWhiteSpace(answer) || answer.Length > MaxLength) return AnswerVerdict.Wrong;
        var accepted = Words([card], toForeign);

        var whole = Judge(Key(answer, toForeign), accepted, words);
        if (whole != AnswerVerdict.Wrong) return whole;

        // Birkaç anlam birden yazıldıysa hepsi doğru olmalı, yoksa deneyerek tutturulurdu
        var parts = Separators().Split(answer).Select(p => Key(p, toForeign)).Where(p => p.Length > 0).ToList();
        return parts.Count > 1 ? parts.Min(p => Judge(p, accepted, words)) : AnswerVerdict.Wrong;
    }

    /// <summary>Kartların doğru sayılan bütün cevapları, karşılaştırma biçiminde.</summary>
    public static HashSet<string> Words(IEnumerable<Flashcard> cards, bool toForeign) => cards
        .Select(c => toForeign ? c.FrontWordOrPhrase : c.BackMeaning)
        .SelectMany(text => Variants(text, toForeign).Append(Key(text, toForeign))).Where(v => v.Length > 0).ToHashSet();

    /// <summary>Tanımlık ve "to" dışındaki ilk harf; yazmalı soruda ipucu olur.</summary>
    public static string FirstLetter(string front) => WithoutArticle(front).FirstOrDefault(char.IsLetterOrDigit) is var c and not '\0' ? char.ToLowerInvariant(c).ToString() : "";

    private static IEnumerable<string> Variants(string text, bool foreign)
    {
        // Ayraç içi açıklamadır: "(iddiayı) çürütmek" için hem "çürütmek" hem "iddiayı çürütmek" geçer, ayraç sonda olsa da
        var bare = Parentheses().Replace(text, " ");
        var moved = Parentheses().Match(text) is { Success: true } note ? $"{note.Value.Trim('(', ')')} {bare}" : bare;
        foreach (var version in new[] { bare, text.Replace("(", "").Replace(")", ""), moved })
        {
            if (foreign) { yield return Key(version, true); continue; }
            foreach (var part in Separators().Split(version))
            {
                yield return Key(part, false);
                // "-e kırgın olmak" için "kırgın olmak" da geçer
                yield return Key(Suffix().Replace(part, " "), false);
            }
        }
    }

    private static AnswerVerdict Judge(string given, IReadOnlySet<string> accepted, IReadOnlySet<string> words)
    {
        if (given.Length == 0) return AnswerVerdict.Wrong;
        if (accepted.Contains(given)) return AnswerVerdict.Right;
        return !words.Contains(given) && accepted.Any(a => a.Length >= 5 && Distance(given, a) <= (a.Length >= 10 ? 2 : 1)) ? AnswerVerdict.Close : AnswerVerdict.Wrong;
    }

    private static string Key(string text, bool foreign) =>
        MedicalCardPackageService.Normalize((foreign ? WithoutArticle(text) : text).Replace('İ', 'i').Replace("œ", "oe").Replace("Œ", "oe").Replace("æ", "ae"));

    private static string WithoutArticle(string text)
    {
        var rest = Article().Replace(text.Trim(), "", 1);
        return rest.Any(char.IsLetterOrDigit) ? rest : text;
    }

    /// <summary>Yan yana iki harfin yer değişmesini de tek hata sayan uzaklık.</summary>
    private static int Distance(string a, string b)
    {
        if (Math.Abs(a.Length - b.Length) > 2) return 3;
        var d = new int[a.Length + 1, b.Length + 1];
        for (var i = 0; i <= a.Length; i++) d[i, 0] = i;
        for (var j = 0; j <= b.Length; j++) d[0, j] = j;
        for (var i = 1; i <= a.Length; i++)
        for (var j = 1; j <= b.Length; j++)
        {
            d[i, j] = Math.Min(Math.Min(d[i - 1, j], d[i, j - 1]) + 1, d[i - 1, j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
            if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1]) d[i, j] = Math.Min(d[i, j], d[i - 2, j - 2] + 1);
        }
        return d[a.Length, b.Length];
    }

    [GeneratedRegex(@"[,;/]")]
    private static partial Regex Separators();

    [GeneratedRegex(@"\([^)]*\)")]
    private static partial Regex Parentheses();

    [GeneratedRegex(@"(?<!\S)-\p{L}+")]
    private static partial Regex Suffix();

    [GeneratedRegex(@"^(?:(?:to|the|an?|les?|la|une?|des)\s+|l['’]\s*)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Article();
}
