using System.Text.Json;
using System.Text.Json.Nodes;

namespace Nights.Services.Games;

/// <summary>
/// Minare-Mystica'nın hesaba kaydettiği ilerlemenin profil sayfasında gösterilen özeti.
/// Alan ve başarım adları oyunun deposundaki src/profile/progress.ts ile aynıdır.
/// </summary>
public sealed class MinareMysticaStats
{
    public sealed record Achievement(string Title, string Description, DateTime? EarnedAtUtc);

    public const int PuzzleCount = 15;

    private static readonly (string Id, string Title, string Desc, string TitleEn, string DescEn)[] Catalog =
    [
        ("first_win", "İlk zafer", "Bir maç kazan.", "First victory", "Win a match."),
        ("online_win", "Düello ustası", "Çevrimiçi bir maç kazan.", "Duelist", "Win an online match."),
        ("online_10", "Arena efsanesi", "Çevrimiçi 10 maç kazan.", "Arena legend", "Win 10 online matches."),
        ("race_hard", "Göğe koşan", "Zor yarışı kazan.", "Sky runner", "Win a hard race."),
        ("endless_20", "Bulutların üstü", "Sonsuz kulede 20 metreye çık.", "Above the clouds", "Reach 20 metres in the endless tower."),
        ("endless_40", "Yıldızlara yakın", "Sonsuz kulede 40 metreye çık.", "Close to the stars", "Reach 40 metres in the endless tower."),
        ("survival_clean", "Tek çizik yok", "Hayatta kalmayı hiç can kaybetmeden kazan.", "Not a scratch", "Win survival without losing a life."),
        ("scales_win", "Denge ustası", "Kristal terazisini kazan.", "Master of balance", "Win the crystal scales."),
        ("puzzle_5", "Çırak mimar", "5 bulmaca adası çöz.", "Apprentice builder", "Solve 5 puzzle islands."),
        ("puzzle_all", "Baş mimar", "Bütün bulmaca adalarını çöz.", "Master builder", "Solve every puzzle island."),
        ("all_wizards", "Büyücüler meclisi", "Dört büyücüyle de oyna.", "Council of wizards", "Play with all four wizards."),
        ("matches_50", "Kule bağımlısı", "50 maç tamamla.", "Hooked on towers", "Finish 50 matches.")
    ];

    private static readonly Dictionary<string, string> ModeNames = new()
    {
        ["race"] = "Yarış", ["survival"] = "Hayatta kalma", ["puzzle"] = "Bulmaca",
        ["endless"] = "Sonsuz kule", ["scales"] = "Kristal terazisi"
    };

    private static readonly Dictionary<string, string> ModeNamesEn = new()
    {
        ["race"] = "Race", ["survival"] = "Survival", ["puzzle"] = "Puzzle",
        ["endless"] = "Endless tower", ["scales"] = "Crystal scales"
    };

    private static readonly Dictionary<string, string> WizardNames = new()
    {
        ["azure"] = "Alaz Mavi", ["ember"] = "Kızıl Kor", ["emerald"] = "Zümrüt Dal", ["amethyst"] = "Gölge Mor"
    };

    public int Matches { get; private init; }
    public int Wins { get; private init; }
    public int OnlineWins { get; private init; }
    public int Bricks { get; private init; }
    public int Seconds { get; private init; }
    public int SolvedPuzzles { get; private init; }
    public string? FavouriteMode { get; private init; }
    public string? FavouriteWizard { get; private init; }
    public double BestEndless { get; private init; }
    public int BestScales { get; private init; }
    public int BestSurvival { get; private init; }
    /// <summary>Kolay, orta ve zor yarıştaki en hızlı galibiyet; 0 = henüz yok.</summary>
    public IReadOnlyList<double> BestRace { get; private init; } = [0, 0, 0];
    public IReadOnlyList<Achievement> Achievements { get; private init; } = [];
    public int EarnedCount => Achievements.Count(a => a.EarnedAtUtc != null);

    /// <summary>Kayıt oyuncunun tarayıcısından geldiği için eksik veya bozuk her alan sıfır sayılır.</summary>
    public static MinareMysticaStats Read(string? json, bool english = false)
    {
        JsonNode? root = null;
        try
        {
            root = string.IsNullOrEmpty(json) ? null : JsonNode.Parse(json);
        }
        catch (JsonException)
        {
            // boş özet gösterilir
        }

        var devices = Child(root, "counts") is JsonObject counts ? counts.Select(c => c.Value).ToList() : [];
        Dictionary<string, double> Sum(string key, IEnumerable<string> names) =>
            names.ToDictionary(n => n, n => devices.Sum(d => Number(Child(Child(d, key), n))));
        string? Top(Dictionary<string, double> values, Dictionary<string, string> names)
        {
            var best = values.MaxBy(v => v.Value);
            return best.Value > 0 ? names[best.Key] : null;
        }

        var played = Sum("played", ModeNames.Keys);
        var best = Child(root, "best");
        var race = Child(best, "race");
        var earned = Child(root, "achievements");
        return new MinareMysticaStats
        {
            Matches = Whole(played.Values.Sum()),
            Wins = Whole(Sum("won", ModeNames.Keys).Values.Sum()),
            OnlineWins = Whole(devices.Sum(d => Number(Child(d, "onlineWon")))),
            Bricks = Whole(devices.Sum(d => Number(Child(d, "bricks")))),
            Seconds = Whole(devices.Sum(d => Number(Child(d, "seconds")))),
            SolvedPuzzles = Child(root, "solved") is JsonArray solved ? Math.Min(solved.Count, PuzzleCount) : 0,
            FavouriteMode = Top(played, english ? ModeNamesEn : ModeNames),
            FavouriteWizard = Top(Sum("wizards", WizardNames.Keys), WizardNames),
            BestEndless = Number(Child(best, "endless")),
            BestScales = Whole(Number(Child(best, "scales"))),
            BestSurvival = Whole(Number(Child(best, "survival"))),
            BestRace = [Number(Child(race, "easy")), Number(Child(race, "normal")), Number(Child(race, "hard"))],
            Achievements = Catalog.Select(a => new Achievement(
                english ? a.TitleEn : a.Title, english ? a.DescEn : a.Desc, Date(Child(earned, a.Id)))).ToList()
        };
    }

    private static JsonNode? Child(JsonNode? node, string key) => node is JsonObject o ? o[key] : null;

    private static double Number(JsonNode? node) =>
        node is JsonValue v && v.TryGetValue<double>(out var n) && double.IsFinite(n) ? Math.Clamp(n, 0, 1e15) : 0;

    private static int Whole(double value) => (int)Math.Min(value, 1e9);

    private static DateTime? Date(JsonNode? node)
    {
        var ms = Number(node);
        // 2100'den sonrası bozuk veridir
        return ms is > 0 and < 4_102_444_800_000 ? DateTimeOffset.FromUnixTimeMilliseconds((long)ms).UtcDateTime : null;
    }
}
