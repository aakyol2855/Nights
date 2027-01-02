using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Nights.Data;
using static Nights.Infrastructure.Ui;

namespace Nights.Services.Games;

/// <summary>
/// Misafirlerin seçtiği rumuzu denetler: uzunluk, karakter, uygunsuz söz ve kayıtlı kullanıcı adı taklidi.
/// </summary>
public sealed partial class GuestNickService(IServiceScopeFactory scopeFactory, IMemoryCache cache)
{
    private const int MinLength = 2;
    private const int MaxLength = 24;
    private const string TakenNamesKey = "Divan.GuestNick.Taken";

    [GeneratedRegex(@"^[\p{L}\p{N}][\p{L}\p{N} ._-]*$")]
    private static partial Regex AllowedRegex();

    [GeneratedRegex(@"(.)\1+")]
    private static partial Regex RepeatedRegex();

    // Adın herhangi bir yerinde geçmesi yeterli olanlar. Kısa kökler burada olmaz: "Nazım", "Amina" gibi adlara takılır.
    private static readonly string[] BannedRoots =
    [
        "orospu", "orosbu", "siktir", "amcik", "yarrak", "pezevenk", "gotveren", "aminako", "aminakoy",
        "fuck", "nigger", "nigga", "faggot", "bitch", "hitler"
    ];

    // Yalnızca tek başına kelime olarak geçerse uygunsuz olanlar
    private static readonly HashSet<string> BannedWords = new(StringComparer.Ordinal)
    {
        "sik", "sikis", "amk", "amq", "aq", "piç", "göt", "oç", "ibne", "kahpe", "gavat", "kaltak", "yavşak", "şerefsiz",
        "nazi", "seks", "sex", "porno", "porn", "penis", "dick", "cunt", "whore", "slut", "ass", "shit"
    };

    private static readonly string[] ReservedNames =
        ["admin", "administrator", "moderator", "yonetici", "sistem", "system", "divan", "vahap", "abdulvahab", "abdulvahabakyol", "vahapakyol"];

    /// <summary>Uygunsa null, değilse oyuncuya gösterilecek nedeni döndürür. Boş rumuz serbesttir.</summary>
    public async Task<string?> ValidateAsync(string? rawNick, CancellationToken ct = default)
    {
        var nick = (rawNick ?? string.Empty).Trim();
        if (nick.Length == 0) return null;
        if (nick.Length is < MinLength or > MaxLength)
            return T($"Rumuz {MinLength} ile {MaxLength} karakter arasında olmalı.", $"A nickname must be {MinLength} to {MaxLength} characters.");
        if (!AllowedRegex().IsMatch(nick))
            return T("Rumuzda yalnızca harf, rakam, boşluk, nokta, alt çizgi ve tire kullanılabilir.", "A nickname can only use letters, digits, spaces, dots, underscores and hyphens.");
        if (IsOffensive(nick))
            return T("Bu rumuz uygun değil. Lütfen başka bir rumuz seç.", "This nickname is not suitable. Please choose another one.");
        if ((await GetTakenNamesAsync(ct)).Contains(Fold(nick)))
            return T("Bu rumuz kullanılamıyor. Lütfen başka bir rumuz seç.", "This nickname is not available. Please choose another one.");
        return null;
    }

    public static bool IsOffensive(string text)
    {
        var turkish = CultureInfo.GetCultureInfo("tr-TR");
        var words = text.ToLower(turkish).Split([' ', '.', '_', '-'], StringSplitOptions.RemoveEmptyEntries);
        if (words.Any(BannedWords.Contains)) return true;

        var folded = Squeeze(Fold(text));
        return BannedRoots.Any(root => folded.Contains(Squeeze(root), StringComparison.Ordinal));
    }

    private static string Squeeze(string text) => RepeatedRegex().Replace(text, "$1");

    /// <summary>"Vahap", "VAHAP", "v.a.h.a.p" ve "V4hap" aynı ada indirgenir; taklit böyle yakalanır.</summary>
    private static string Fold(string text)
    {
        var result = new StringBuilder(text.Length);
        foreach (var c in text.Normalize(NormalizationForm.FormKD))
        {
            if (!char.IsLetterOrDigit(c)) continue;
            result.Append(char.ToLowerInvariant(c) switch
            {
                'ı' or 'İ' or '1' => 'i',
                '0' => 'o',
                '3' => 'e',
                '4' => 'a',
                '5' => 's',
                '7' => 't',
                var lower => lower
            });
        }
        return result.ToString();
    }

    private async Task<HashSet<string>> GetTakenNamesAsync(CancellationToken ct)
    {
        if (cache.TryGetValue(TakenNamesKey, out HashSet<string>? names) && names != null) return names;

        using var scope = scopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var userNames = await context.Users.AsNoTracking().Select(u => u.UserName).ToListAsync(ct);
        names = userNames
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .Select(n => Fold(GameScoreService.SanitizeRegisteredUserName(n)))
            .Concat(ReservedNames.Select(Fold))
            .ToHashSet(StringComparer.Ordinal);
        cache.Set(TakenNamesKey, names, new MemoryCacheEntryOptions { AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(2), Size = 1 });
        return names;
    }
}
