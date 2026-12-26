using Nights.Infrastructure.Security;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Nights.Data;
using Nights.Models.Entities;
using Nights.Services.Interfaces;

namespace Nights.Services.Implementations;

public sealed class DailyPuzzleService : IDailyPuzzleService
{
    private readonly ApplicationDbContext _context;
    private readonly IAuditLogService _auditLogService;
    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true };

    private static readonly PuzzleCardTemplateDto[] CardCatalog =
    [
        new() { Key = "mehter_takimi", Name = "Mehter Takımı", Img = "mehter-takimi.webp", Power = 0, Effect = "horn_double", Description = "Yalnızca kendisinden SONRA oynanan kartların temel gücünü 2 katına çıkarır." },
        new() { Key = "akinci_beyi", Name = "Akıncı Beyi", Img = "akinci-beyi.webp", Power = 5, Effect = "spy_boost", Description = "Güç: 5 | Kendisinden hemen SONRA oynanan ilk karta +6 takviye verir." },
        new() { Key = "ulak", Name = "Ulak", Img = "ulak.webp", Power = 4, Effect = "spy_boost", Description = "Güç: 4 | Kendisinden hemen SONRA oynanan ilk karta +6 takviye verir." },
        new() { Key = "delibasi_suvarisi", Name = "Delibaşı Süvarisi", Img = "delibasi-suvarisi.webp", Power = 9, Effect = "crit_bonus", Description = "Güç: 9 | 3. (son) hamlede oynanırsa +6 kritik bitirici bonus kazanır." },
        new() { Key = "sahi_topu", Name = "Şahi Topu", Img = "sahi-topu.webp", Power = 10, Effect = "crit_bonus", Description = "Güç: 10 | 3. (son) hamlede oynanırsa +6 kritik bitirici bonus kazanır." },
        new() { Key = "has_oda_muhafizi", Name = "Has Oda Muhafızı", Img = "has-oda-muhafizi.webp", Power = 8, Effect = "crit_bonus", Description = "Güç: 8 | 3. (son) hamlede oynanırsa +6 kritik bitirici bonus kazanır." },
        new() { Key = "yeniceri_ortasi", Name = "Yeniçeri Ortası", Img = "yeniceri-ortasi.webp", Power = 7, Effect = "none", Description = "Güç: 7 | Standart seçkin piyade birliği." },
        new() { Key = "balyemez_topu", Name = "Balyemez Topu", Img = "balyemez-topu.webp", Power = 8, Effect = "none", Description = "Güç: 8 | Standart ağır kuşatma topu." },
        new() { Key = "timarli_sipahi", Name = "Tımarlı Sipahi", Img = "timarli-sipahi.webp", Power = 6, Effect = "none", Description = "Güç: 6 | Standart süvari birliği." },
        new() { Key = "sekban_bolugu", Name = "Sekban Bölüğü", Img = "sekban-bolugu.webp", Power = 5, Effect = "none", Description = "Güç: 5 | Standart tüfekli piyade." },
        new() { Key = "yaya_kemankes", Name = "Yaya Kemankeş", Img = "yaya-kemankes.webp", Power = 4, Effect = "none", Description = "Güç: 4 | Standart okçu birliği." }
    ];

    private static readonly string[] AutoTitles =
    [
        "Plevne Tabyası: Tek Turda Mat",
        "Mohaç Ovası: Kusursuz Sıralama",
        "Belgrad Kuşatması: Son Salvo",
        "Preveze Manevrası: 3 Hamlede Zafer",
        "Niş Geçidi: Taktik Üstünlük",
        "Estergon Kalesi: Altın Hamle"
    ];

    public DailyPuzzleService(ApplicationDbContext context, IAuditLogService auditLogService)
    {
        _context = context;
        _auditLogService = auditLogService;
    }

    public IReadOnlyList<PuzzleCardTemplateDto> GetCardCatalog() => CardCatalog;

    private static readonly SemaphoreSlim CreateGate = new(1, 1);

    private Task<DailyPuzzle?> FindPuzzleAsync(DateTime dayUtc, CancellationToken ct) =>
        _context.DailyPuzzles
            .AsNoTracking()
            .OrderBy(p => p.Id)
            .FirstOrDefaultAsync(p => p.IsActive && p.PuzzleDate.HasValue && p.PuzzleDate.Value.Date == dayUtc, ct);

    public async Task<DailyPuzzleViewDto?> GetTodayPuzzleAsync(CancellationToken ct = default)
    {
        var todayUtc = DateTime.UtcNow.Date;
        var puzzle = await FindPuzzleAsync(todayUtc, ct);
        if (puzzle == null)
        {
            // Günün ilk iki ziyaretçisi aynı anda gelirse iki ayrı bulmaca oluşmasın
            await CreateGate.WaitAsync(ct);
            try
            {
                puzzle = await FindPuzzleAsync(todayUtc, ct) ?? await GenerateAndPersistAutoDailyPuzzleAsync(todayUtc, ct);
            }
            finally
            {
                CreateGate.Release();
            }
        }

        var cards = DeserializeCards(puzzle.CardsJson);
        var solveCount = await _context.DailyPuzzleAttempts
            .AsNoTracking()
            .CountAsync(a => a.DailyPuzzleId == puzzle.Id && a.SolvedAtUtc >= todayUtc, ct);

        return new DailyPuzzleViewDto
        {
            Id = puzzle.Id,
            Title = puzzle.Title,
            Description = puzzle.Description,
            EnemyPower = puzzle.EnemyPower,
            MaxSelectableCards = Math.Min(3, cards.Count),
            Cards = cards,
            Hint = puzzle.Hint,
            TodaySolveCount = solveCount
        };
    }

    /// <summary>
    /// Kartları oynanma sırasına (index 0 -> 1 -> 2) göre adım adım hesaplar:
    /// - horn_double: Yalnızca kendisinden SONRA oynanan kartların gücünü 2x yapar (öncekileri etkilemez).
    /// - spy_boost: Kendi gücünü ekler ve hemen SONRA oynanan ilk karta +6 takviye verir.
    /// - crit_bonus: Yalnızca 3. (son) hamlede (step == 2) oynanırsa +6 kritik bitirici bonus verir.
    /// </summary>
    public static int SimulatePlayOrder(IReadOnlyList<PuzzleCardDto> cards, IReadOnlyList<int> playedCardIds)
    {
        int totalPower = 0;
        bool hornActive = false;
        int nextCardBonus = 0;

        for (int step = 0; step < playedCardIds.Count; step++)
        {
            var cid = playedCardIds[step];
            var card = cards.FirstOrDefault(c => c.Id == cid);
            if (card == null) continue;

            if (string.Equals(card.Effect, "horn_double", StringComparison.OrdinalIgnoreCase))
            {
                // Önceki kartları KESİNLİKLE etkilemez; yalnızca bundan sonra oynananları 2x yapar
                hornActive = true;
                nextCardBonus = 0;
                continue;
            }

            int basePower = card.Power + nextCardBonus;
            nextCardBonus = 0;

            if (string.Equals(card.Effect, "crit_bonus", StringComparison.OrdinalIgnoreCase) && step == 2)
            {
                basePower += 6;
            }

            int stepPower = hornActive ? basePower * 2 : basePower;
            totalPower += stepPower;

            if (string.Equals(card.Effect, "spy_boost", StringComparison.OrdinalIgnoreCase))
            {
                nextCardBonus = 6;
            }
        }

        return totalPower;
    }

    private static (int[] BestOrder, int MaxPower) FindOptimal3CardSolution(IReadOnlyList<PuzzleCardDto> cards)
    {
        int pickCount = Math.Min(3, cards.Count);
        int maxPower = -1;
        int[] bestOrder = Array.Empty<int>();

        if (pickCount == 3)
        {
            for (int i = 0; i < cards.Count; i++)
            {
                for (int j = 0; j < cards.Count; j++)
                {
                    if (j == i) continue;
                    for (int k = 0; k < cards.Count; k++)
                    {
                        if (k == i || k == j) continue;
                        var seq = new[] { cards[i].Id, cards[j].Id, cards[k].Id };
                        var p = SimulatePlayOrder(cards, seq);
                        if (p > maxPower)
                        {
                            maxPower = p;
                            bestOrder = seq;
                        }
                    }
                }
            }
        }
        else
        {
            bestOrder = cards.Select(c => c.Id).ToArray();
            maxPower = SimulatePlayOrder(cards, bestOrder);
        }

        return (bestOrder, Math.Max(1, maxPower));
    }

    private async Task<DailyPuzzle> GenerateAndPersistAutoDailyPuzzleAsync(DateTime todayUtc, CancellationToken ct)
    {
        var rng = new Random(todayUtc.Year * 1000 + todayUtc.DayOfYear);

        var horn = CardCatalog.First(c => c.Effect == "horn_double");
        var spies = CardCatalog.Where(c => c.Effect == "spy_boost").ToArray();
        var finishers = CardCatalog.Where(c => c.Effect == "crit_bonus").ToArray();
        var decoys = CardCatalog.Where(c => c.Effect == "none").ToArray();

        var chosenTemplates = new List<PuzzleCardTemplateDto>
        {
            horn,
            spies[rng.Next(spies.Length)],
            finishers[rng.Next(finishers.Length)],
            decoys[rng.Next(decoys.Length)]
        };

        // Görüntüleme sırasını deterministik olarak karıştır
        for (int i = chosenTemplates.Count - 1; i > 0; i--)
        {
            int swap = rng.Next(i + 1);
            (chosenTemplates[i], chosenTemplates[swap]) = (chosenTemplates[swap], chosenTemplates[i]);
        }

        var cards = chosenTemplates.Select((tpl, index) => new PuzzleCardDto
        {
            Id = index + 1,
            Name = tpl.Name,
            Img = tpl.Img,
            Power = tpl.Power,
            Effect = tpl.Effect,
            Description = tpl.Description
        }).ToList();

        var (bestOrder, optimalPower) = FindOptimal3CardSolution(cards);
        var title = AutoTitles[rng.Next(AutoTitles.Length)];

        var puzzle = new DailyPuzzle
        {
            Title = title,
            Description = $"Elindeki 4 karttan yalnızca 3'ünü seçip doğru sırayla oynayarak {optimalPower} hedef gücüne ulaş!",
            PuzzleDate = todayUtc,
            EnemyPower = optimalPower,
            CardsJson = JsonSerializer.Serialize(cards),
            SolutionOrderCsv = string.Join(",", bestOrder),
            Hint = "Mehter Takımı yalnızca kendisinden SONRA oynananları 2x yapar; Casus bir sonraki karta +6 verir; Kritik kart 3. hamlede +6 kazanır.",
            IsActive = true,
            CreatedAtUtc = DateTime.UtcNow
        };

        _context.DailyPuzzles.Add(puzzle);
        await _context.SaveChangesAsync(ct);
        return puzzle;
    }

    public async Task<(bool Success, bool IsSolved, string Message, int FinalPower)> SubmitSolutionAsync(
        int puzzleId, int[] playedCardIds, int elapsedMs, string? userId, string playerName, CancellationToken ct = default)
    {
        var todayUtc = DateTime.UtcNow.Date;
        var puzzle = await _context.DailyPuzzles.AsNoTracking().FirstOrDefaultAsync(p => p.Id == puzzleId && p.IsActive, ct);
        if (puzzle == null)
            return (false, false, "Bulmaca bulunamadı.", 0);

        if (puzzle.PuzzleDate.HasValue && puzzle.PuzzleDate.Value.Date != todayUtc)
            return (false, false, "Yalnızca bugünün aktif günlük bulmacası çözülebilir.", 0);

        var cards = DeserializeCards(puzzle.CardsJson);
        var requiredPicks = Math.Min(3, cards.Count);
        var validCardIds = cards.Select(c => c.Id).ToHashSet();

        if (playedCardIds == null ||
            playedCardIds.Length != requiredPicks ||
            playedCardIds.Distinct().Count() != requiredPicks ||
            !playedCardIds.All(validCardIds.Contains))
        {
            return (false, false, $"Lütfen elindeki geçerli kartlardan tam {requiredPicks} farklı kart seçerek sırayla oyna.", 0);
        }

        if (elapsedMs < 1000 || elapsedMs > 3_600_000)
        {
            return (false, false, "Geçersiz çözüm süresi tespit edildi (1 sn ile 60 dk arasında olmalıdır).", 0);
        }

        var totalPower = SimulatePlayOrder(cards, playedCardIds);
        var isSolved = totalPower >= puzzle.EnemyPower;

        if (!isSolved)
        {
            return (true, false, $"Toplam gücün {totalPower} oldu, hedef güç ({puzzle.EnemyPower}) için kart seçimini veya sırasını değiştirmelisin! Tekrar dene.", totalPower);
        }

        if (!string.IsNullOrWhiteSpace(userId))
        {
            var alreadySolvedToday = await _context.DailyPuzzleAttempts
                .AsNoTracking()
                .AnyAsync(a => a.UserId == userId && (a.DailyPuzzleId == puzzle.Id || a.SolvedAtUtc >= todayUtc), ct);

            if (alreadySolvedToday)
            {
                return (false, false, "Bugünün günlük bulmacasından zaten puan aldınız.", totalPower);
            }
        }

        var safeMs = elapsedMs;
        var safeName = string.IsNullOrWhiteSpace(playerName) ? "Misafir" : playerName.Trim();
        if (safeName.Contains('@')) safeName = safeName.Split('@')[0];
        if (safeName.Length > 100) safeName = safeName[..100];

        _context.DailyPuzzleAttempts.Add(new DailyPuzzleAttempt
        {
            DailyPuzzleId = puzzle.Id,
            UserId = string.IsNullOrWhiteSpace(userId) ? null : userId,
            PlayerName = safeName,
            ElapsedMilliseconds = safeMs,
            SolvedAtUtc = DateTime.UtcNow
        });
        await _context.SaveChangesAsync(ct);

        var sec = Math.Round(safeMs / 1000.0, 1);
        return (true, true, $"Tebrikler! {totalPower} güçle hedefi ({puzzle.EnemyPower}) {sec:0.0} saniyede mat ettin!", totalPower);
    }

    public async Task<List<PuzzleLeaderboardEntryDto>> GetFastestSolversAsync(int top = 10, CancellationToken ct = default)
    {
        var rows = await _context.DailyPuzzleAttempts
            .AsNoTracking()
            .Include(a => a.DailyPuzzle)
            .OrderBy(a => a.ElapsedMilliseconds)
            .ThenByDescending(a => a.SolvedAtUtc)
            .Take(Math.Clamp(top, 1, 25))
            .ToListAsync(ct);

        return rows.Select((r, idx) => new PuzzleLeaderboardEntryDto
        {
            Rank = idx + 1,
            PlayerName = r.PlayerName,
            ElapsedMilliseconds = r.ElapsedMilliseconds,
            PuzzleTitle = r.DailyPuzzle?.Title ?? "Günlük Bulmaca",
            SolvedAtUtc = r.SolvedAtUtc
        }).ToList();
    }

    public async Task<List<MubarezeWinLeaderboardEntryDto>> GetMubarezeTopWinnersAsync(int top = 10, CancellationToken ct = default)
    {
        // Galibiyet, tamamlanmış karşılıklı maçların kazananından sayılır (skor satırı sayısı galibiyet değildir)
        var winners = await _context.MubarezeMatches
            .AsNoTracking()
            .Where(m => m.WinnerUserId != null && m.WinnerUserId != "deleted")
            .GroupBy(m => m.WinnerUserId!)
            .Select(g => new { UserId = g.Key, PlayerName = g.Max(m => m.WinnerUserName), Wins = g.Count() })
            .OrderByDescending(x => x.Wins)
            .Take(Math.Clamp(top, 1, 25))
            .ToListAsync(ct);

        var ids = winners.Select(w => w.UserId).ToList();
        var bestScores = await _context.GameScores
            .AsNoTracking()
            .Where(s => s.GameSlug == "mubareze" && ids.Contains(s.UserId))
            .GroupBy(s => s.UserId)
            .Select(g => new { UserId = g.Key, Best = g.Max(s => s.Score) })
            .ToDictionaryAsync(x => x.UserId, x => x.Best, ct);

        var grouped = winners
            .Select(w => new
            {
                PlayerName = PublicName.Of(w.PlayerName),
                w.Wins,
                BestScore = bestScores.GetValueOrDefault(w.UserId)
            })
            .ToList();

        return grouped.Select((x, idx) => new MubarezeWinLeaderboardEntryDto
        {
            Rank = idx + 1,
            PlayerName = x.PlayerName,
            Wins = x.Wins,
            BestScore = x.BestScore
        }).ToList();
    }

    public Task<List<DailyPuzzle>> GetAllForAdminAsync(CancellationToken ct = default)
        => _context.DailyPuzzles.AsNoTracking().OrderByDescending(p => p.PuzzleDate ?? p.CreatedAtUtc).ToListAsync(ct);

    public async Task<(bool Success, string Message)> CreatePuzzleFromCardKeysAsync(
        string title, string description, DateTime? puzzleDate, int? customEnemyPower,
        string[] selectedCardKeys, string? hint, string performedBy, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(title))
            return (false, "Bulmaca başlığı zorunludur.");

        var templates = (selectedCardKeys ?? Array.Empty<string>())
            .Select(k => CardCatalog.FirstOrDefault(c => c.Key.Equals(k?.Trim(), StringComparison.OrdinalIgnoreCase)))
            .Where(t => t != null)
            .Cast<PuzzleCardTemplateDto>()
            .Take(4)
            .ToList();

        if (templates.Count < 3)
            return (false, "En az 3 (önerilen: 4) geçerli kart seçmelisiniz.");

        var cards = templates.Select((tpl, idx) => new PuzzleCardDto
        {
            Id = idx + 1,
            Name = tpl.Name,
            Img = tpl.Img,
            Power = tpl.Power,
            Effect = tpl.Effect,
            Description = tpl.Description
        }).ToList();

        var (bestOrder, optimalPower) = FindOptimal3CardSolution(cards);
        var enemyPower = customEnemyPower.HasValue && customEnemyPower.Value > 0
            ? Math.Clamp(customEnemyPower.Value, 5, optimalPower)
            : optimalPower;

        var puzzle = new DailyPuzzle
        {
            Title = title.Trim()[..Math.Min(title.Trim().Length, 150)],
            Description = string.IsNullOrWhiteSpace(description)
                ? $"Elindeki {cards.Count} karttan 3'ünü doğru sırayla oynayarak {enemyPower} hedef gücüne ulaş!"
                : description.Trim()[..Math.Min(description.Trim().Length, 500)],
            PuzzleDate = puzzleDate.HasValue ? DateTime.SpecifyKind(puzzleDate.Value.Date, DateTimeKind.Utc) : null,
            EnemyPower = enemyPower,
            CardsJson = JsonSerializer.Serialize(cards),
            SolutionOrderCsv = string.Join(",", bestOrder),
            Hint = string.IsNullOrWhiteSpace(hint) ? null : hint.Trim()[..Math.Min(hint.Trim().Length, 300)],
            IsActive = true,
            CreatedAtUtc = DateTime.UtcNow
        };

        _context.DailyPuzzles.Add(puzzle);
        await _context.SaveChangesAsync(ct);

        await _auditLogService.LogAsync("DailyPuzzleCreated", $"Özel günlük bulmaca eklendi: '{puzzle.Title}' (Hedef: {enemyPower}, Çözüm: {puzzle.SolutionOrderCsv}).", "DailyPuzzle", puzzle.Id.ToString(), "Information", performedBy, component: "DailyPuzzleService", ct: ct);
        return (true, $"Bulmaca kaydedildi! Hesaplanan en yüksek 3-kart gücü: {optimalPower} (Çözüm sırası: {puzzle.SolutionOrderCsv}).");
    }

    public async Task<(bool Success, string Message)> ToggleActiveAsync(int id, string performedBy, CancellationToken ct = default)
    {
        var puzzle = await _context.DailyPuzzles.FindAsync([id], ct);
        if (puzzle == null) return (false, "Bulmaca bulunamadı.");

        puzzle.IsActive = !puzzle.IsActive;
        await _context.SaveChangesAsync(ct);
        return (true, $"Bulmaca {(puzzle.IsActive ? "aktif edildi" : "pasife alındı")}.");
    }

    public async Task<(bool Success, string Message)> DeletePuzzleAsync(int id, string performedBy, CancellationToken ct = default)
    {
        var puzzle = await _context.DailyPuzzles.FindAsync([id], ct);
        if (puzzle == null) return (false, "Bulmaca bulunamadı.");

        _context.DailyPuzzles.Remove(puzzle);
        await _context.SaveChangesAsync(ct);
        return (true, "Bulmaca silindi.");
    }

    public Task<int> GetTotalAttemptsCountAsync(CancellationToken ct = default)
        => _context.DailyPuzzleAttempts.AsNoTracking().CountAsync(ct);

    private static List<PuzzleCardDto> DeserializeCards(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<List<PuzzleCardDto>>(json, JsonOpts) ?? new List<PuzzleCardDto>();
        }
        catch
        {
            return new List<PuzzleCardDto>();
        }
    }
}
