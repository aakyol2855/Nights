using System.Globalization;
using System.Text;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Nights.Data;
using Nights.Models.Entities;
using Nights.Services.Interfaces;

namespace Nights.Services.Implementations;

/// <summary>Dil kartı paketlerini inceler ve siteye ekler. Paket: paket.json içeren zip ya da düz JSON.</summary>
public sealed partial class LanguageCardPackageService(ApplicationDbContext db, CardPackageUploads uploads, IMemoryCache cache, IAuditLogService audit)
{
    private const int MaxCards = 5000;
    private const int BatchSize = 100;

    private sealed record PackageFile(
        [property: JsonPropertyName("bicim")] string? Format,
        [property: JsonPropertyName("anahtar")] string? Key,
        [property: JsonPropertyName("ad")] string? Title,
        [property: JsonPropertyName("dil")] string? Language,
        [property: JsonPropertyName("kartlar")] List<CardRow?>? Cards);

    private sealed record CardRow(
        [property: JsonPropertyName("i")] string? Key,
        [property: JsonPropertyName("v")] string? Level,
        [property: JsonPropertyName("k")] string? Category,
        [property: JsonPropertyName("o")] string? Front,
        [property: JsonPropertyName("a")] string? Meaning,
        [property: JsonPropertyName("e")] string? Example,
        [property: JsonPropertyName("c")] string? ExampleTranslation,
        [property: JsonPropertyName("p")] string? Pronunciation,
        [property: JsonPropertyName("t")] int IsPhrase);

    private sealed record Plan(string PackKey, string Title, List<Flashcard> New, List<Flashcard> Changed, int Same, List<string> Similar, List<string> Invalid);

    [GeneratedRegex("^[a-z0-9-]{3,60}$")]
    private static partial Regex PackKeyPattern();

    public async Task<MedicalCardPackageService.Preview> PreviewAsync(string uploadId, CancellationToken ct)
    {
        var plan = await BuildPlanAsync(await uploads.GetCompleteFileAsync(uploadId, ct), ct);
        return new MedicalCardPackageService.Preview(plan.Title, plan.New.Count, plan.Changed.Count, plan.Same, plan.Similar.Count, plan.Invalid.Count, 0,
            plan.Similar.Take(20).ToList(), plan.Invalid.Take(20).ToList(),
            plan.New.Concat(plan.Changed).GroupBy(c => c.DifficultyLevel).OrderBy(g => g.Key)
                .Select(g => $"{LanguageLevelService.Name(g.Key)}: {g.Count()} ({g.Count(c => c.IsPhrase)} kalıp)").ToList());
    }

    private async Task<Plan> BuildPlanAsync(string path, CancellationToken ct)
    {
        var package = await CardPackageUploads.ReadJsonAsync<PackageFile>(path, ct);
        if (package.Format != "dilkart/1") throw new CardPackageException("Bu dosya bir dil kartı paketi değil.");
        if (package.Key == null || !PackKeyPattern().IsMatch(package.Key)) throw new CardPackageException("Paketin anahtarı geçersiz.");
        if (string.IsNullOrWhiteSpace(package.Title) || package.Title.Length > 120) throw new CardPackageException("Paketin adı geçersiz.");
        if (package.Cards is not { Count: > 0 and <= MaxCards }) throw new CardPackageException($"Pakette 1 ile {MaxCards} arasında kart olmalı.");
        var languageId = await db.Languages.Where(l => l.Code == package.Language).Select(l => (int?)l.Id).FirstOrDefaultAsync(ct)
            ?? throw new CardPackageException($"Sitede \"{package.Language}\" kodlu dil yok. Önce bu dili ekle.");

        var existing = await db.Flashcards.AsNoTracking().Where(c => c.LanguageId == languageId)
            .Select(c => new { c.Key, c.ContentHash, c.FrontWordOrPhrase }).ToListAsync(ct);
        var hashes = existing.Where(c => c.Key != null).ToDictionary(c => c.Key!, c => c.ContentHash);
        var fronts = existing.Select(c => MedicalCardPackageService.Normalize(c.FrontWordOrPhrase)).ToHashSet();
        var seen = new HashSet<string>();
        var plan = new Plan(package.Key, package.Title.Trim(), [], [], 0, [], []);
        var same = 0;

        for (var i = 0; i < package.Cards.Count; i++)
        {
            var (card, problem) = ToCard(package.Cards[i], languageId);
            if (card == null)
            {
                plan.Invalid.Add($"{i + 1}. kart ({MedicalCardPackageService.Short(package.Cards[i]?.Front)}): {problem}");
                continue;
            }
            if (!seen.Add(card.Key!)) plan.Similar.Add(card.FrontWordOrPhrase);
            else if (hashes.TryGetValue(card.Key!, out var hash))
            {
                if (hash == card.ContentHash) same++;
                else plan.Changed.Add(card);
            }
            else if (fronts.Add(MedicalCardPackageService.Normalize(card.FrontWordOrPhrase))) plan.New.Add(card);
            else plan.Similar.Add(card.FrontWordOrPhrase);
        }
        return plan with { Same = same };
    }

    private static (Flashcard? Card, string Problem) ToCard(CardRow? row, int languageId)
    {
        static bool Fits(string? value, int max) => !string.IsNullOrWhiteSpace(value) && value.Length <= max;
        static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

        if (row == null) return (null, "boş kayıt");
        if (!MedicalCardService.IsKey(row.Key)) return (null, "kimliği geçersiz");
        var level = Enumerable.Range(1, LanguageLevelService.Highest).FirstOrDefault(n => LanguageLevelService.Name(n) == row.Level);
        if (level == 0) return (null, "seviyesi A1 ile C2 arasında değil");
        if (!Fits(row.Category, 80)) return (null, "konu adı eksik ya da uzun");
        if (!Fits(row.Front, 200) || !Fits(row.Meaning, 300)) return (null, "ön ya da arka yüzü eksik ya da uzun");
        if (MedicalCardPackageService.Normalize(row.Front!).Length == 0) return (null, "ön yüzünde harf yok");
        if (row.Example?.Length > 400 || row.ExampleTranslation?.Length > 400 || row.Pronunciation?.Length > 150) return (null, "örneği ya da okunuşu uzun");

        var card = new Flashcard
        {
            LanguageId = languageId,
            Key = row.Key,
            DifficultyLevel = level,
            Category = row.Category!.Trim(),
            FrontWordOrPhrase = row.Front!.Trim(),
            BackMeaning = row.Meaning!.Trim(),
            ExampleSentence = Clean(row.Example),
            ExampleTranslation = Clean(row.ExampleTranslation),
            PronunciationHint = Clean(row.Pronunciation),
            IsPhrase = row.IsPhrase == 1
        };
        card.ContentHash = MedicalCardPackageService.ShortHash(Encoding.UTF8.GetBytes(string.Join('\u001f', level, card.Category, card.FrontWordOrPhrase,
            card.BackMeaning, card.ExampleSentence, card.ExampleTranslation, card.PronunciationHint, card.IsPhrase)));
        return (card, "");
    }

    /// <summary>Yarıda kalırsa aynı dosya yeniden işlenir; yinelenen istek ilk sonucu alır.</summary>
    public async Task<MedicalCardPackageService.ApplyResult> ApplyAsync(string uploadId, string performedBy)
    {
        var resultKey = $"dilkart_sonuc_{uploadId}";
        await CardPackageUploads.Gate.WaitAsync();
        try
        {
            if (cache.TryGetValue(resultKey, out MedicalCardPackageService.ApplyResult? earlier) && !uploads.Exists(uploadId)) return earlier!;

            var path = await uploads.GetCompleteFileAsync(uploadId, CancellationToken.None);
            var plan = await BuildPlanAsync(path, CancellationToken.None);
            if (plan.New.Count > 0) await AddCardsAsync(plan);
            await UpdateCardsAsync(plan.Changed);
            // Yalnızca ilk kez tamamlanan paketi açar; yöneticinin kapattığı paket kapalı kalır
            await db.FlashcardPacks.Where(p => p.Key == plan.PackKey && p.CompletedAtUtc == null)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.IsActive, true).SetProperty(p => p.CompletedAtUtc, DateTime.UtcNow));

            var result = new MedicalCardPackageService.ApplyResult(plan.New.Count, plan.Changed.Count, 0);
            cache.Set(resultKey, result, TimeSpan.FromHours(1));
            File.Delete(path);
            await audit.LogAsync("FlashcardsImported", $"Dil kartı paketi eklendi: {plan.Title} ({result.Added} yeni, {result.Changed} güncellenen kart).",
                "FlashcardPack", plan.PackKey, username: performedBy, component: "LanguageCardPackageService");
            return result;
        }
        finally
        {
            CardPackageUploads.Gate.Release();
        }
    }

    private async Task AddCardsAsync(Plan plan)
    {
        var pack = await db.FlashcardPacks.FirstOrDefaultAsync(p => p.Key == plan.PackKey);
        if (pack == null)
        {
            db.FlashcardPacks.Add(pack = new FlashcardPack { Key = plan.PackKey, Title = plan.Title });
            await db.SaveChangesAsync();
        }
        var packId = pack.Id;
        db.ChangeTracker.Clear();
        foreach (var batch in plan.New.Chunk(BatchSize))
        {
            foreach (var card in batch) card.PackId = packId;
            db.Flashcards.AddRange(batch);
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();
        }
    }

    private async Task UpdateCardsAsync(List<Flashcard> changed)
    {
        foreach (var batch in changed.Chunk(BatchSize))
        {
            var keys = batch.Select(c => c.Key).ToList();
            var rows = await db.Flashcards.Where(c => keys.Contains(c.Key)).ToDictionaryAsync(c => c.Key!);
            foreach (var source in batch)
            {
                if (!rows.TryGetValue(source.Key!, out var row)) continue;
                row.DifficultyLevel = source.DifficultyLevel;
                row.Category = source.Category;
                row.FrontWordOrPhrase = source.FrontWordOrPhrase;
                row.BackMeaning = source.BackMeaning;
                row.ExampleSentence = source.ExampleSentence;
                row.ExampleTranslation = source.ExampleTranslation;
                row.PronunciationHint = source.PronunciationHint;
                row.IsPhrase = source.IsPhrase;
                row.ContentHash = source.ContentHash;
            }
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();
        }
    }

    public Task TogglePackAsync(int id, CancellationToken ct) =>
        db.FlashcardPacks.Where(p => p.Id == id && p.CompletedAtUtc != null).ExecuteUpdateAsync(s => s.SetProperty(p => p.IsActive, p => !p.IsActive), ct);

    /// <summary>Paketi, kartlarını ve üyelerin o kartlardaki ilerlemesini siler.</summary>
    public async Task<string?> DeletePackAsync(int id, string performedBy)
    {
        await CardPackageUploads.Gate.WaitAsync();
        try
        {
            var title = await db.FlashcardPacks.Where(p => p.Id == id).Select(p => p.Title).FirstOrDefaultAsync();
            if (title == null) return null;
            await db.FlashcardPacks.Where(p => p.Id == id).ExecuteDeleteAsync();
            await audit.LogAsync("FlashcardPackDeleted", $"Dil kartı paketi silindi: {title}.", "FlashcardPack", id.ToString(CultureInfo.InvariantCulture),
                username: performedBy, component: "LanguageCardPackageService");
            return title;
        }
        finally
        {
            CardPackageUploads.Gate.Release();
        }
    }
}
