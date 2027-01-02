using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Nights.Data;
using Nights.Models.Entities;
using static Nights.Infrastructure.Ui;

namespace Nights.Services.Implementations;

/// <summary>
/// Üyenin dil seviyesi ve seviye sınavı. İlk seçim ve alta inmek serbesttir; bir üst seviye sınavla açılır.
/// </summary>
public sealed partial class LanguageLevelService(ApplicationDbContext db, IMemoryCache cache)
{
    public const int Highest = 6;
    public const int QuestionCount = 20;
    public const int PassCount = 16;
    private const int FromTarget = 6;
    private static readonly string[] Names = ["A1", "A2", "B1", "B2", "C1", "C2"];

    public static string Name(int level) => Names[Math.Clamp(level, 1, Highest) - 1];

    public static string Describe(int level) => level switch
    {
        1 => T("Yeni başlıyorum", "I am just starting"),
        2 => T("Basit cümleler kurabiliyorum", "I can make simple sentences"),
        3 => T("Günlük konuşmaları anlıyorum", "I follow everyday conversations"),
        4 => T("Rahat konuşup okuyabiliyorum", "I speak and read comfortably"),
        5 => T("Zor metinleri anlıyorum", "I understand difficult texts"),
        _ => T("Ana dilim gibi kullanıyorum", "I use it like my first language")
    };

    public Task<List<UserLanguageLevel>> GetLevelsAsync(string userId, CancellationToken ct) =>
        db.UserLanguageLevels.AsNoTracking().Where(x => x.UserId == userId).OrderByDescending(x => x.UpdatedAtUtc).ToListAsync(ct);

    /// <summary>Dilde kartı olan seviyeler ve kart sayıları.</summary>
    public async Task<SortedDictionary<int, int>> GetCountsAsync(int languageId, CancellationToken ct) =>
        new(await FlashcardService.Visible(db).Where(f => f.LanguageId == languageId)
            .GroupBy(f => f.DifficultyLevel).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count, ct));

    /// <summary>Seviyeyi kaydeder. Sınav gerekiyorsa hiçbir şeyi değiştirmez ve false döner.</summary>
    public async Task<bool> SetLevelAsync(string userId, int languageId, int level, CancellationToken ct)
    {
        if (level is < 1 or > Highest || !await db.Languages.AnyAsync(l => l.Id == languageId && l.IsActive, ct)) return false;
        var row = await db.UserLanguageLevels.FirstOrDefaultAsync(x => x.UserId == userId && x.LanguageId == languageId, ct);
        if (row == null) db.UserLanguageLevels.Add(row = new UserLanguageLevel { UserId = userId, LanguageId = languageId });
        else if (level > Math.Max(row.Level, row.ProvenLevel)) return false;
        row.Level = level;
        row.UpdatedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return true;
    }

    // ---------------------------------------------------------------- sınav

    public sealed record Question(string Prompt, string? Hint, string Instruction, IReadOnlyList<string> Options, int Correct, string Front, string Meaning);
    public sealed record Exam(string Id, int LanguageId, int Level, IReadOnlyList<Question> Questions);
    public sealed record Mistake(Question Question, string? Chosen);
    public sealed record Result(int Level, int Correct, int Total, bool Passed, IReadOnlyList<Mistake> Mistakes);

    /// <summary>Üst seviyede ve şimdiki seviyede sınava yetecek kadar kart var mı.</summary>
    public static bool HasExam(IReadOnlyDictionary<int, int> counts, int level) =>
        level < Highest && counts.GetValueOrDefault(level) >= QuestionCount && counts.GetValueOrDefault(level + 1) >= QuestionCount;

    /// <summary>Soruların çoğu bitirilen seviyeden, birkaçı geçilmek istenen seviyeden gelir. Cevaplar yalnızca sunucuda durur.</summary>
    public async Task<Exam?> StartExamAsync(string userId, int languageId, CancellationToken ct)
    {
        var level = await db.UserLanguageLevels.Where(x => x.UserId == userId && x.LanguageId == languageId).Select(x => x.Level).FirstOrDefaultAsync(ct);
        if (level == 0 || !HasExam(await GetCountsAsync(languageId, ct), level)) return null;

        var cards = await FlashcardService.Visible(db)
            .Where(f => f.LanguageId == languageId && (f.DifficultyLevel == level || f.DifficultyLevel == level + 1)).ToListAsync(ct);
        var current = cards.Where(c => c.DifficultyLevel == level).ToArray();
        var target = cards.Where(c => c.DifficultyLevel == level + 1).ToArray();
        Random.Shared.Shuffle(current);
        Random.Shared.Shuffle(target);

        var questions = current.Take(QuestionCount - FromTarget).Select((c, i) => Ask(c, current, i))
            .Concat(target.Take(FromTarget).Select((c, i) => Ask(c, target, i))).ToArray();
        Random.Shared.Shuffle(questions);

        var exam = new Exam(Guid.NewGuid().ToString("N"), languageId, level + 1, questions);
        cache.Set(CacheKey(userId), exam, TimeSpan.FromMinutes(45));
        return exam;
    }

    /// <summary>Sınavı puanlar; her sınav yalnızca bir kez değerlendirilir.</summary>
    public async Task<Result?> FinishExamAsync(string userId, string examId, IReadOnlyList<int> answers, CancellationToken ct)
    {
        if (!cache.TryGetValue(CacheKey(userId), out Exam? exam) || exam!.Id != examId) return null;
        cache.Remove(CacheKey(userId));

        var mistakes = new List<Mistake>();
        for (var i = 0; i < exam.Questions.Count; i++)
        {
            var q = exam.Questions[i];
            var answer = i < answers.Count ? answers[i] : -1;
            if (answer != q.Correct) mistakes.Add(new Mistake(q, answer >= 0 && answer < q.Options.Count ? q.Options[answer] : null));
        }
        var correct = exam.Questions.Count - mistakes.Count;
        var passed = correct >= PassCount;
        if (passed)
        {
            await db.UserLanguageLevels.Where(x => x.UserId == userId && x.LanguageId == exam.LanguageId)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.Level, exam.Level)
                    .SetProperty(x => x.ProvenLevel, x => x.ProvenLevel > exam.Level ? x.ProvenLevel : exam.Level)
                    .SetProperty(x => x.UpdatedAtUtc, DateTime.UtcNow), ct);
        }
        return new Result(exam.Level, correct, exam.Questions.Count, passed, mistakes);
    }

    private static string CacheKey(string userId) => $"dil_sinav_{userId}";

    internal static Question Ask(Flashcard card, IReadOnlyList<Flashcard> pool, int index)
    {
        // Anlamı örtüşen kart yanlış şık olamaz; önce aynı konudan, sonra aynı türden seçilir
        var meanings = Meanings(card);
        var wrong = pool.Where(c => c.Id != card.Id && !Meanings(c).Overlaps(meanings))
            .OrderBy(c => (c.IsPhrase == card.IsPhrase ? 0 : 2) + (c.Category == card.Category ? 0 : 1)).ThenBy(_ => Random.Shared.Next())
            .DistinctBy(c => c.BackMeaning).DistinctBy(c => c.FrontWordOrPhrase).Take(3).ToList();

        var gap = index % 3 == 2 ? Blank(card) : null;
        var toForeign = gap != null || index % 3 == 1;
        string Face(Flashcard c) => toForeign ? c.FrontWordOrPhrase : c.BackMeaning;

        var options = wrong.Append(card).Select(Face).ToArray();
        Random.Shared.Shuffle(options);
        return new Question(
            gap ?? (toForeign ? card.BackMeaning : card.FrontWordOrPhrase),
            gap != null ? card.ExampleTranslation : null,
            gap != null ? T("Boşluğa hangisi gelir?", "Which one fills the gap?")
                : toForeign ? T("Bunun karşılığı hangisi?", "How do you say this?") : T("Ne demek?", "What does it mean?"),
            options, Array.IndexOf(options, Face(card)), card.FrontWordOrPhrase, card.BackMeaning);
    }

    /// <summary>Örnek cümlede kart aynen geçiyorsa yerini boş bırakır.</summary>
    private static string? Blank(Flashcard card)
    {
        if (card.ExampleSentence == null || card.ExampleTranslation == null) return null;
        var word = new Regex($@"(?<!\p{{L}}){Regex.Escape(card.FrontWordOrPhrase)}(?!\p{{L}})", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        return word.Count(card.ExampleSentence) == 1 ? word.Replace(card.ExampleSentence, "_____") : null;
    }

    private static HashSet<string> Meanings(Flashcard card) =>
        Separators().Split(card.BackMeaning).Select(MedicalCardPackageService.Normalize).Where(m => m.Length > 0).ToHashSet();

    [GeneratedRegex(@"[,;/()]")]
    private static partial Regex Separators();
}
