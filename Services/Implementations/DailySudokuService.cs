using Microsoft.EntityFrameworkCore;
using Nights.Data;
using Nights.Models.Entities;
using Nights.Services.Games;
using Nights.Services.Interfaces;

namespace Nights.Services.Implementations;

public sealed class DailySudokuService : IDailySudokuService
{
    private readonly ApplicationDbContext _context;

    public DailySudokuService(ApplicationDbContext context)
    {
        _context = context;
    }

    public DateTime GetTodayTurkeyDate() => AuditLogService.ToTurkeyTime(DateTime.UtcNow).Date;

    public (int[] Puzzle, int[] Solution) GenerateDeterministicSudoku(string difficulty, int seed)
    {
        var rng = new Random(seed);
        var solution = new int[81];
        FillBoard(solution, 0, rng);

        var clues = difficulty switch
        {
            "easy" => 40,
            "hard" => 28,
            _ => 34
        };

        var puzzle = (int[])solution.Clone();
        var indices = Enumerable.Range(0, 81).OrderBy(_ => rng.Next()).ToArray();
        var toRemove = 81 - clues;
        for (int i = 0; i < toRemove && i < indices.Length; i++)
        {
            puzzle[indices[i]] = 0;
        }

        return (puzzle, solution);
    }

    public async Task<DailySudokuTodayDto> GetTodayPuzzleAsync(string? userId, CancellationToken ct = default)
    {
        var today = GetTodayTurkeyDate();
        var seed = today.Year * 10000 + today.Month * 100 + today.Day;
        var diffPool = new[] { "easy", "medium", "hard" };
        var diff = diffPool[Math.Abs(seed) % diffPool.Length];
        var diffLabel = diff switch { "easy" => "Kolay", "hard" => "Zor", _ => "Orta" };

        var (puzzle, solution) = GenerateDeterministicSudoku(diff, seed);

        DailySudokuAttempt? existing = null;
        if (!string.IsNullOrWhiteSpace(userId))
        {
            existing = await _context.DailySudokuAttempts
                .AsNoTracking()
                .FirstOrDefaultAsync(a => a.UserId == userId && a.PuzzleDate == today, ct);
        }

        return new DailySudokuTodayDto
        {
            PuzzleDate = today,
            Difficulty = diff,
            DifficultyLabel = diffLabel,
            Puzzle = puzzle,
            Solution = solution,
            AlreadyPlayed = existing != null,
            IsCompleted = existing?.IsCompleted ?? false,
            IsFailed = existing?.IsFailed ?? false,
            ElapsedSeconds = existing?.ElapsedSeconds,
            MistakeCount = existing?.MistakeCount,
            Score = existing?.Score
        };
    }

    public async Task<(bool Success, string Message)> SubmitTodayAttemptAsync(
        string userId, bool isCompleted, bool isFailed, int elapsedSeconds, int mistakeCount, int score, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(userId))
            return (false, "Günlük Sudoku sonucunu kaydetmek için giriş yapmalısınız.");

        var today = GetTodayTurkeyDate();
        var alreadyExists = await _context.DailySudokuAttempts
            .AsNoTracking()
            .AnyAsync(a => a.UserId == userId && a.PuzzleDate == today, ct);

        if (alreadyExists)
            return (false, "Bugünün Günlük Sudoku hakkınızı zaten kullandınız.");

        var seed = today.Year * 10000 + today.Month * 100 + today.Day;
        var diff = new[] { "easy", "medium", "hard" }[Math.Abs(seed) % 3];

        var attempt = new DailySudokuAttempt
        {
            UserId = userId,
            PuzzleDate = today,
            Difficulty = diff,
            IsCompleted = isCompleted && !isFailed,
            IsFailed = isFailed,
            ElapsedSeconds = Math.Clamp(elapsedSeconds, 1, 14400),
            MistakeCount = Math.Clamp(mistakeCount, 0, 3),
            Score = isCompleted && !isFailed ? Math.Clamp(score, 0, 5000) : 0,
            PlayedAtUtc = DateTime.UtcNow
        };

        _context.DailySudokuAttempts.Add(attempt);
        await _context.SaveChangesAsync(ct);

        return (true, attempt.IsCompleted
            ? "Tebrikler! Bugünün Günlük Sudoku bulmacası takviminize işlendi."
            : "Bugünün Günlük Sudoku hakkınız tamamlandı. Yarın yeni bulmacada görüşmek üzere!");
    }

    public async Task<List<DailySudokuCalendarDayDto>> GetMonthlyCalendarAsync(string userId, int year, int month, CancellationToken ct = default)
    {
        var today = GetTodayTurkeyDate();
        var safeYear = Math.Clamp(year, 2024, 2100);
        var safeMonth = Math.Clamp(month, 1, 12);
        var firstDay = new DateTime(safeYear, safeMonth, 1);
        var daysInMonth = DateTime.DaysInMonth(safeYear, safeMonth);
        var lastDay = new DateTime(safeYear, safeMonth, daysInMonth);

        var attempts = string.IsNullOrWhiteSpace(userId)
            ? new Dictionary<DateTime, DailySudokuAttempt>()
            : await _context.DailySudokuAttempts
                .AsNoTracking()
                .Where(a => a.UserId == userId && a.PuzzleDate >= firstDay && a.PuzzleDate <= lastDay)
                .ToDictionaryAsync(a => a.PuzzleDate.Date, ct);

        var list = new List<DailySudokuCalendarDayDto>(daysInMonth);
        for (int d = 1; d <= daysInMonth; d++)
        {
            var dt = new DateTime(safeYear, safeMonth, d);
            string status;
            DailySudokuAttempt? att = null;
            if (dt > today)
            {
                status = "Future";
            }
            else if (attempts.TryGetValue(dt, out att))
            {
                status = att.IsCompleted ? "Completed" : "Failed";
            }
            else
            {
                status = "None";
            }

            list.Add(new DailySudokuCalendarDayDto
            {
                Day = d,
                Date = dt,
                Status = status,
                Difficulty = att?.Difficulty,
                ElapsedSeconds = att?.ElapsedSeconds
            });
        }

        return list;
    }

    public async Task<int> GetCurrentStreakAsync(string userId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(userId)) return 0;

        var completedDates = await _context.DailySudokuAttempts
            .AsNoTracking()
            .Where(a => a.UserId == userId && a.IsCompleted)
            .OrderByDescending(a => a.PuzzleDate)
            .Select(a => a.PuzzleDate.Date)
            .Take(60)
            .ToListAsync(ct);

        if (completedDates.Count == 0) return 0;

        var today = GetTodayTurkeyDate();
        var cursor = completedDates[0] == today ? today : (completedDates[0] == today.AddDays(-1) ? today.AddDays(-1) : DateTime.MinValue);
        if (cursor == DateTime.MinValue) return 0;

        var set = completedDates.ToHashSet();
        int streak = 0;
        while (set.Contains(cursor))
        {
            streak++;
            cursor = cursor.AddDays(-1);
        }

        return streak;
    }

    public async Task<List<DailySudokuLeaderboardEntryDto>> GetTodayLeaderboardAsync(int take = 10, string? currentUserId = null, CancellationToken ct = default)
    {
        var today = GetTodayTurkeyDate();
        var limit = Math.Clamp(take, 1, 50);

        var attempts = await _context.DailySudokuAttempts
            .AsNoTracking()
            .Where(a => a.PuzzleDate == today && a.IsCompleted && !a.IsFailed)
            .OrderBy(a => a.MistakeCount)
            .ThenBy(a => a.ElapsedSeconds)
            .ThenByDescending(a => a.Score)
            .ThenBy(a => a.PlayedAtUtc)
            .Take(limit)
            .ToListAsync(ct);

        if (attempts.Count == 0)
            return new List<DailySudokuLeaderboardEntryDto>();

        var userIds = attempts.Select(a => a.UserId).Distinct().ToList();

        var userNames = await _context.Users
            .AsNoTracking()
            .Where(u => userIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.UserName ?? u.Email ?? "Üye", ct);

        var avatarKeys = await _context.UserProfiles
            .AsNoTracking()
            .Where(p => userIds.Contains(p.UserId))
            .ToDictionaryAsync(p => p.UserId, p => p.AvatarKey, ct);

        var result = new List<DailySudokuLeaderboardEntryDto>(attempts.Count);
        for (int i = 0; i < attempts.Count; i++)
        {
            var att = attempts[i];
            var rawName = userNames.GetValueOrDefault(att.UserId, "Üye");
            var safeName = GameScoreService.SanitizeRegisteredUserName(rawName);
            var avatar = ProfileService.ResolveAvatarInfo(avatarKeys.GetValueOrDefault(att.UserId));
            var diffLabel = att.Difficulty switch { "easy" => "Kolay", "hard" => "Zor", _ => "Orta" };

            result.Add(new DailySudokuLeaderboardEntryDto
            {
                Rank = i + 1,
                UserId = att.UserId,
                PlayerName = safeName,
                AvatarIcon = avatar.Icon,
                AvatarBg = avatar.BgGradient,
                Difficulty = att.Difficulty,
                DifficultyLabel = diffLabel,
                MistakeCount = att.MistakeCount,
                ElapsedSeconds = att.ElapsedSeconds,
                Score = att.Score,
                IsCurrentUser = !string.IsNullOrWhiteSpace(currentUserId) &&
                                string.Equals(att.UserId, currentUserId, StringComparison.Ordinal)
            });
        }

        return result;
    }

    private static bool FillBoard(int[] board, int pos, Random rng)
    {
        if (pos == 81) return true;
        int row = pos / 9;
        int col = pos % 9;
        var nums = Enumerable.Range(1, 9).OrderBy(_ => rng.Next()).ToArray();

        foreach (var num in nums)
        {
            if (IsValidPlacement(board, row, col, num))
            {
                board[pos] = num;
                if (FillBoard(board, pos + 1, rng)) return true;
                board[pos] = 0;
            }
        }
        return false;
    }

    private static bool IsValidPlacement(int[] board, int row, int col, int num)
    {
        for (int i = 0; i < 9; i++)
        {
            if (board[row * 9 + i] == num || board[i * 9 + col] == num) return false;
        }
        int br = (row / 3) * 3;
        int bc = (col / 3) * 3;
        for (int r = 0; r < 3; r++)
        {
            for (int c = 0; c < 3; c++)
            {
                if (board[(br + r) * 9 + (bc + c)] == num) return false;
            }
        }
        return true;
    }
}
