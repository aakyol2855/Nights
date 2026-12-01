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

    public DailyPuzzleService(ApplicationDbContext context, IAuditLogService auditLogService)
    {
        _context = context;
        _auditLogService = auditLogService;
    }

    public async Task<DailyPuzzleViewDto?> GetTodayPuzzleAsync(CancellationToken ct = default)
    {
        var todayUtc = DateTime.UtcNow.Date;
        var puzzle = await _context.DailyPuzzles
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.IsActive && p.PuzzleDate.HasValue && p.PuzzleDate.Value.Date == todayUtc, ct);

        if (puzzle == null)
        {
            var pool = await _context.DailyPuzzles
                .AsNoTracking()
                .Where(p => p.IsActive)
                .OrderBy(p => p.Id)
                .ToListAsync(ct);

            if (pool.Count == 0) return null;
            var seed = todayUtc.DayOfYear + todayUtc.Year * 366;
            puzzle = pool[Math.Abs(seed) % pool.Count];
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
            Cards = cards,
            Hint = puzzle.Hint,
            TodaySolveCount = solveCount
        };
    }

    public async Task<(bool Success, bool IsSolved, string Message, int FinalPower)> SubmitSolutionAsync(
        int puzzleId, int[] playedCardIds, int elapsedMs, string? userId, string playerName, CancellationToken ct = default)
    {
        var puzzle = await _context.DailyPuzzles.AsNoTracking().FirstOrDefaultAsync(p => p.Id == puzzleId && p.IsActive, ct);
        if (puzzle == null)
            return (false, false, "Bulmaca bulunamadı.", 0);

        if (playedCardIds == null || playedCardIds.Length == 0)
            return (false, false, "Lütfen kartları sırayla oynayın.", 0);

        var cards = DeserializeCards(puzzle.CardsJson);
        var expectedOrder = puzzle.SolutionOrderCsv
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s => int.TryParse(s, out var v) ? v : -1)
            .Where(v => v > 0)
            .ToArray();

        // Oynanan kart sırasına göre gerçek gücü simüle et (horn_double aktifleştiğinde sonraki kartları 2x yapar, crit_bonus +4 verir vb.)
        int totalPower = 0;
        bool hornActive = false;
        foreach (var cid in playedCardIds)
        {
            var card = cards.FirstOrDefault(c => c.Id == cid);
            if (card == null) continue;

            if (string.Equals(card.Effect, "horn_double", StringComparison.OrdinalIgnoreCase))
            {
                totalPower = totalPower * 2;
                hornActive = true;
            }
            else if (string.Equals(card.Effect, "crit_bonus", StringComparison.OrdinalIgnoreCase))
            {
                var p = card.Power + 4;
                totalPower += hornActive ? p * 2 : p;
            }
            else if (string.Equals(card.Effect, "spy_boost", StringComparison.OrdinalIgnoreCase))
            {
                var p = card.Power + 6;
                totalPower += hornActive ? p * 2 : p;
            }
            else
            {
                totalPower += hornActive ? card.Power * 2 : card.Power;
            }
        }

        var exactOrderMatch = expectedOrder.Length == playedCardIds.Length && expectedOrder.SequenceEqual(playedCardIds);
        var isSolved = exactOrderMatch || totalPower >= puzzle.EnemyPower;

        if (!isSolved)
        {
            return (true, false, $"Toplam gücün {totalPower} oldu, ancak rakibi ({puzzle.EnemyPower}) geçmek için sıralamayı değiştirmen gerekiyor! Tekrar dene.", totalPower);
        }

        var safeMs = Math.Clamp(elapsedMs, 500, 3_600_000);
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
        return (true, true, $"Tebrikler! {totalPower} güçle rakibi ({puzzle.EnemyPower}) {sec:0.0} saniyede mat ettin!", totalPower);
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
        var scores = await _context.GameScores
            .AsNoTracking()
            .Where(s => s.GameSlug == "mubareze")
            .ToListAsync(ct);

        var grouped = scores
            .GroupBy(s => s.PlayerDisplayName, StringComparer.OrdinalIgnoreCase)
            .Select(g => new
            {
                PlayerName = g.First().PlayerDisplayName,
                Wins = g.Count(),
                BestScore = g.Max(x => x.Score)
            })
            .OrderByDescending(x => x.Wins)
            .ThenByDescending(x => x.BestScore)
            .Take(Math.Clamp(top, 1, 25))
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
        => _context.DailyPuzzles.AsNoTracking().OrderByDescending(p => p.CreatedAtUtc).ToListAsync(ct);

    public async Task<(bool Success, string Message)> CreatePuzzleAsync(
        string title, string description, DateTime? puzzleDate, int enemyPower,
        string cardsJson, string solutionOrderCsv, string? hint, string performedBy, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(cardsJson))
            return (false, "Başlık ve kart tanımları zorunludur.");

        var cards = DeserializeCards(cardsJson);
        if (cards.Count < 2)
            return (false, "En az 2 geçerli kart JSON formatında girilmelidir.");

        var puzzle = new DailyPuzzle
        {
            Title = title.Trim()[..Math.Min(title.Trim().Length, 150)],
            Description = (description ?? string.Empty).Trim()[..Math.Min((description ?? string.Empty).Trim().Length, 500)],
            PuzzleDate = puzzleDate.HasValue ? DateTime.SpecifyKind(puzzleDate.Value.Date, DateTimeKind.Utc) : null,
            EnemyPower = Math.Clamp(enemyPower, 5, 500),
            CardsJson = JsonSerializer.Serialize(cards),
            SolutionOrderCsv = string.IsNullOrWhiteSpace(solutionOrderCsv) ? "1,2,3" : solutionOrderCsv.Trim()[..Math.Min(solutionOrderCsv.Trim().Length, 40)],
            Hint = string.IsNullOrWhiteSpace(hint) ? null : hint.Trim()[..Math.Min(hint.Trim().Length, 300)],
            IsActive = true,
            CreatedAtUtc = DateTime.UtcNow
        };

        _context.DailyPuzzles.Add(puzzle);
        await _context.SaveChangesAsync(ct);

        await _auditLogService.LogAsync("DailyPuzzleCreated", $"Yeni günlük bulmaca eklendi: '{puzzle.Title}'.", "DailyPuzzle", puzzle.Id.ToString(), "Information", performedBy, component: "DailyPuzzleService", ct: ct);
        return (true, "Günlük bulmaca başarıyla eklendi.");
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
