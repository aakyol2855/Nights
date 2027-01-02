using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Nights.Data;
using Nights.Models.Entities;
using Nights.Services.Interfaces;

namespace Nights.Services.Implementations;

/// <summary>
/// "Kendimi dene" testi. Üyenin seviyesini değiştirmez; bilemediği kartları zorlandıklarına ekler.
/// Soruların çoğu kendi seviyesinden, birkaçı önceki seviyelerden gelir.
/// </summary>
public sealed class LanguageTestService(ApplicationDbContext db, IMemoryCache cache, IFlashcardService flashcards)
{
    public const int QuestionCount = 20;
    private const int FromLower = 6;
    private const int Written = 10;

    /// <param name="Choice">Şıklı soru; yazmalı soruda boştur</param>
    public sealed record Question(Flashcard Card, LanguageLevelService.Question? Choice, bool ToForeign);
    public sealed record Test(string Id, int LanguageId, int Level, IReadOnlyList<Question> Questions);
    public sealed record Mistake(Question Question, string? Given);
    public sealed record LevelScore(int Level, int Correct, int Total);
    public sealed record Result(int Level, IReadOnlyList<LevelScore> Scores, IReadOnlyList<Mistake> Mistakes, int CloseCount);

    private sealed record Graded(int TestId, ConcurrentDictionary<int, bool> Disputable);

    public static bool CanTest(IReadOnlyDictionary<int, int> counts, int level) => counts.GetValueOrDefault(level) >= QuestionCount;

    public Task<List<UserLanguageTest>> GetHistoryAsync(string userId, int languageId, CancellationToken ct) =>
        db.UserLanguageTests.AsNoTracking().Where(x => x.UserId == userId && x.LanguageId == languageId)
            .OrderByDescending(x => x.Id).Take(5).ToListAsync(ct);

    public async Task<Test> StartAsync(string userId, int languageId, int level, CancellationToken ct)
    {
        var cards = await FlashcardService.Visible(db).Include(f => f.Language)
            .Where(f => f.LanguageId == languageId && f.DifficultyLevel <= level).ToListAsync(ct);
        var pools = cards.GroupBy(c => c.DifficultyLevel).ToDictionary(g => g.Key, g => g.ToArray());
        var lower = cards.Where(c => c.DifficultyLevel < level).ToArray();
        Random.Shared.Shuffle(lower);
        Random.Shared.Shuffle(pools[level]);

        // Her önceki seviyeden sırayla bir kart alınır ki hepsi yoklansın
        var picked = lower.GroupBy(c => c.DifficultyLevel).SelectMany(g => g.Select((c, i) => (Card: c, Turn: i)))
            .OrderBy(x => x.Turn).ThenBy(_ => Random.Shared.Next()).Take(FromLower).Select(x => x.Card).ToList();
        picked.AddRange(pools[level].Take(QuestionCount - picked.Count));

        // Uzun kalıpları birebir yazmak haksızlık olur; yazmalı sorular kelimelerden seçilir
        var written = picked.Where(c => !c.IsPhrase).OrderBy(_ => Random.Shared.Next()).Take(Written).Select(c => c.Id).ToHashSet();
        var turn = 0;
        var questions = picked.Select(c => written.Contains(c.Id)
            ? new Question(c, null, turn++ % 2 == 1)
            : new Question(c, LanguageLevelService.Ask(c, pools[c.DifficultyLevel], turn++), false)).ToArray();
        Random.Shared.Shuffle(questions);

        var test = new Test(Guid.NewGuid().ToString("N"), languageId, level, questions);
        cache.Set(TestKey(userId), test, TimeSpan.FromMinutes(45));
        return test;
    }

    /// <summary>Testi bir kez puanlar. Süresi dolmuşsa ya da hiç cevap yoksa null döner, hiçbir şey kaydedilmez.</summary>
    public async Task<Result?> FinishAsync(string userId, int languageId, string testId, IReadOnlyDictionary<int, string?> answers, CancellationToken ct)
    {
        if (!cache.TryGetValue(TestKey(userId), out Test? test) || test!.Id != testId || test.LanguageId != languageId
            || answers.Values.All(string.IsNullOrWhiteSpace)) return null;
        cache.Remove(TestKey(userId));

        var (meanings, fronts) = await GetWordsAsync(languageId, ct);
        var mistakes = new List<Mistake>();
        var known = new List<int>();
        var close = 0;
        for (var i = 0; i < test.Questions.Count; i++)
        {
            var q = test.Questions[i];
            var answer = answers.GetValueOrDefault(i)?.Trim();
            if (q.Choice is { } choice)
            {
                var index = int.TryParse(answer, out var n) && n >= 0 && n < choice.Options.Count ? n : -1;
                if (index != choice.Correct) mistakes.Add(new Mistake(q, index < 0 ? null : choice.Options[index]));
                continue;
            }
            var verdict = AnswerChecker.Check(q.Card, answer, q.ToForeign, q.ToForeign ? fronts : meanings);
            if (verdict == AnswerVerdict.Wrong) mistakes.Add(new Mistake(q, string.IsNullOrEmpty(answer) ? null : answer));
            else known.Add(q.Card.Id);
            if (verdict == AnswerVerdict.Close) close++;
        }

        var wrong = mistakes.Select(m => m.Question.Card.Id).ToHashSet();
        var scores = test.Questions.GroupBy(q => q.Card.DifficultyLevel).OrderByDescending(g => g.Key)
            .Select(g => new LevelScore(g.Key, g.Count(q => !wrong.Contains(q.Card.Id)), g.Count())).ToList();
        var own = scores.First(s => s.Level == test.Level);
        var row = new UserLanguageTest
        {
            UserId = userId, LanguageId = languageId, Level = test.Level, OwnCorrect = own.Correct, OwnTotal = own.Total,
            LowerCorrect = scores.Sum(s => s.Correct) - own.Correct, LowerTotal = test.Questions.Count - own.Total
        };
        db.UserLanguageTests.Add(row);
        // Şıkkı tutturmak bilmek sayılmaz: yalnızca yazarak bilinenler öğrenildi olur
        await flashcards.RecordManyAsync(userId, known.ToDictionary(id => id, _ => "Mastered").Concat(wrong.ToDictionary(id => id, _ => "Hard")).ToDictionary(), ct);

        cache.Set(ResultKey(userId), new Graded(row.Id, new(mistakes.Where(m => m.Question.Choice == null && m.Given != null)
            .Select(m => KeyValuePair.Create(m.Question.Card.Id, m.Question.Card.DifficultyLevel == test.Level)))), TimeSpan.FromHours(1));
        return new Result(test.Level, scores, mistakes, close);
    }

    /// <summary>Eş anlamlı bir cevabı üye kendisi doğru saydırır; her soru bir kez düzeltilebilir.</summary>
    public async Task<bool> AcceptAsync(string userId, int cardId, CancellationToken ct)
    {
        if (!cache.TryGetValue(ResultKey(userId), out Graded? graded) || !graded!.Disputable.TryRemove(cardId, out var own)) return false;
        await db.UserLanguageTests.Where(x => x.Id == graded.TestId && x.UserId == userId)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.OwnCorrect, x => x.OwnCorrect + (own ? 1 : 0))
                .SetProperty(x => x.LowerCorrect, x => x.LowerCorrect + (own ? 0 : 1)), ct);
        await flashcards.RecordManyAsync(userId, new Dictionary<int, string> { [cardId] = "Mastered" }, ct);
        return true;
    }

    /// <summary>Tek karta yazılan cevabı kontrol eder, kaydetmez. Kart yoksa ya da kapalıysa null.</summary>
    public async Task<AnswerVerdict?> CheckAsync(int cardId, string? answer, bool toForeign, CancellationToken ct)
    {
        if (await FlashcardService.Visible(db).FirstOrDefaultAsync(f => f.Id == cardId, ct) is not { } card) return null;
        var (meanings, fronts) = await GetWordsAsync(card.LanguageId, ct);
        return AnswerChecker.Check(card, answer, toForeign, toForeign ? fronts : meanings);
    }

    private async Task<(HashSet<string> Meanings, HashSet<string> Fronts)> GetWordsAsync(int languageId, CancellationToken ct) =>
        await cache.GetOrCreateAsync($"dil_cevaplar_{languageId}", async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(10);
            var cards = await FlashcardService.Visible(db).Where(f => f.LanguageId == languageId).ToListAsync(ct);
            return (AnswerChecker.Words(cards, false), AnswerChecker.Words(cards, true));
        });

    private static string TestKey(string userId) => $"dil_test_{userId}";
    private static string ResultKey(string userId) => $"dil_test_sonuc_{userId}";
}
