using Microsoft.EntityFrameworkCore;
using Nights.Data;
using Nights.Models.Entities;
using Nights.Services.Games;
using Nights.Services.Interfaces;
using static Nights.Infrastructure.Ui;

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

        // Hücre yalnızca tahtanın tek çözümü korunuyorsa boşaltılır; aksi halde kurallara uygun
        // başka bir çözüm bulan oyuncu haksız yere "hatalı" sayılır
        var puzzle = (int[])solution.Clone();
        var remaining = 81;
        foreach (var cell in Enumerable.Range(0, 81).OrderBy(_ => rng.Next()).ToArray())
        {
            if (remaining <= clues) break;
            puzzle[cell] = 0;
            if (HasSingleSolution(puzzle)) remaining--;
            else puzzle[cell] = solution[cell];
        }

        return (puzzle, solution);
    }

    private static (string Difficulty, int Seed, int[] Puzzle, int[] Solution)? _dailyBoard;
    private static readonly object DailyBoardLock = new();

    private (string Difficulty, int[] Puzzle, int[] Solution) GetDailyBoard(DateTime day)
    {
        var seed = day.Year * 10000 + day.Month * 100 + day.Day;
        var difficulty = new[] { "easy", "medium", "hard" }[seed % 3];
        lock (DailyBoardLock)
        {
            if (_dailyBoard is not { } board || board.Seed != seed)
            {
                var (puzzle, solution) = GenerateDeterministicSudoku(difficulty, seed);
                _dailyBoard = board = (difficulty, seed, puzzle, solution);
            }
            return (board.Difficulty, board.Puzzle, board.Solution);
        }
    }

    private static bool HasSingleSolution(int[] puzzle)
    {
        Span<int> rows = stackalloc int[9], cols = stackalloc int[9], boxes = stackalloc int[9];
        Span<int> board = stackalloc int[81];
        for (var i = 0; i < 81; i++)
        {
            board[i] = puzzle[i];
            if (puzzle[i] == 0) continue;
            var bit = 1 << puzzle[i];
            rows[i / 9] |= bit;
            cols[i % 9] |= bit;
            boxes[i / 27 * 3 + i % 9 / 3] |= bit;
        }
        return CountSolutions(board, rows, cols, boxes, 0) == 1;
    }

    // En az seçenekli hücreden ilerler ve ikinci çözümü bulunca durur
    private static int CountSolutions(Span<int> board, Span<int> rows, Span<int> cols, Span<int> boxes, int found)
    {
        const int allDigits = 0b11_1111_1110;
        int best = -1, bestMask = 0, bestCount = 10;
        for (var i = 0; i < 81 && bestCount > 1; i++)
        {
            if (board[i] != 0) continue;
            var mask = allDigits & ~(rows[i / 9] | cols[i % 9] | boxes[i / 27 * 3 + i % 9 / 3]);
            var count = System.Numerics.BitOperations.PopCount((uint)mask);
            if (count == 0) return found;
            if (count < bestCount) (best, bestMask, bestCount) = (i, mask, count);
        }
        if (best < 0) return found + 1;

        int row = best / 9, col = best % 9, box = best / 27 * 3 + col / 3;
        for (; bestMask != 0 && found < 2; bestMask &= bestMask - 1)
        {
            var bit = bestMask & -bestMask;
            board[best] = 1;
            rows[row] |= bit; cols[col] |= bit; boxes[box] |= bit;
            found = CountSolutions(board, rows, cols, boxes, found);
            rows[row] &= ~bit; cols[col] &= ~bit; boxes[box] &= ~bit;
            board[best] = 0;
        }
        return found;
    }

    public async Task<DailySudokuTodayDto> GetTodayPuzzleAsync(string? userId, CancellationToken ct = default)
    {
        var today = GetTodayTurkeyDate();
        var (diff, puzzle, _) = GetDailyBoard(today);
        var diffLabel = diff switch { "easy" => T("Kolay", "Easy"), "hard" => T("Zor", "Hard"), _ => T("Orta", "Medium") };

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
            AlreadyPlayed = existing != null,
            IsCompleted = existing?.IsCompleted ?? false,
            IsFailed = existing?.IsFailed ?? false,
            ElapsedSeconds = existing?.ElapsedSeconds,
            MistakeCount = existing?.MistakeCount,
            Score = existing?.Score
        };
    }

    public async Task<DailySudokuSubmitResultDto> SubmitTodayAttemptAsync(
        string? userId, int[] board, int elapsedSeconds, CancellationToken ct = default)
    {
        if (board == null || board.Length != 81 || board.Any(v => v is < 0 or > 9))
        {
            return new DailySudokuSubmitResultDto
            {
                Success = false,
                Message = T("Geçersiz Sudoku tahtası gönderildi (81 hücre gereklidir).", "Invalid Sudoku board (81 cells are required).")
            };
        }

        var today = GetTodayTurkeyDate();
        var (diff, puzzle, solution) = GetDailyBoard(today);

        // Sabit ipucu hücrelerinin değiştirilmediğini sunucu tarafında doğrula
        for (int i = 0; i < 81; i++)
        {
            if (puzzle[i] != 0 && board[i] != puzzle[i])
            {
                return new DailySudokuSubmitResultDto
                {
                    Success = false,
                    Message = T("Sabit başlangıç hücreleri değiştirilemez.", "The given cells cannot be changed.")
                };
            }
        }

        // Gerçek çözümle karşılaştırarak hata sayısını ve tamamlanma durumunu sunucuda hesapla
        int wrongOrEmptyCount = 0;
        for (int i = 0; i < 81; i++)
        {
            if (puzzle[i] == 0 && board[i] != solution[i])
            {
                wrongOrEmptyCount++;
            }
        }

        var safeElapsed = Math.Clamp(elapsedSeconds, 10, 14400);
        var isCompleted = wrongOrEmptyCount == 0;
        var isFailed = !isCompleted;
        var baseScore = diff switch
        {
            "hard" => 1800,
            "medium" => 1200,
            _ => 800
        };
        var verifiedMistakes = Math.Min(3, wrongOrEmptyCount);
        var verifiedScore = isCompleted
            ? Math.Max(100, baseScore - (safeElapsed / 2) + 300)
            : 0;

        if (string.IsNullOrWhiteSpace(userId))
        {
            return new DailySudokuSubmitResultDto
            {
                Success = true,
                IsCompleted = isCompleted,
                IsFailed = isFailed,
                MistakeCount = wrongOrEmptyCount,
                Score = verifiedScore,
                IsSavedPermanently = false,
                Message = isCompleted
                    ? T("Tebrikler! Bugünün Günlük Sudokusunu doğru çözdünüz. Serinizi kaydetmek için giriş yapabilirsiniz.", "Well done! You solved today's Sudoku. Sign in to keep a streak.")
                    : T($"Çözüm doğrulanamadı ({wrongOrEmptyCount} hatalı veya boş hücre bulunuyor).", $"The solution is not right ({wrongOrEmptyCount} wrong or empty cells).")
            };
        }

        var alreadyExists = await _context.DailySudokuAttempts
            .AsNoTracking()
            .AnyAsync(a => a.UserId == userId && a.PuzzleDate == today, ct);

        if (alreadyExists)
        {
            return new DailySudokuSubmitResultDto
            {
                Success = false,
                Message = T("Bugünün Günlük Sudoku hakkınızı zaten kullandınız.", "You already used today's Sudoku attempt.")
            };
        }

        var attempt = new DailySudokuAttempt
        {
            UserId = userId,
            PuzzleDate = today,
            Difficulty = diff,
            IsCompleted = isCompleted,
            IsFailed = isFailed,
            ElapsedSeconds = safeElapsed,
            MistakeCount = verifiedMistakes,
            Score = verifiedScore,
            PlayedAtUtc = DateTime.UtcNow
        };

        _context.DailySudokuAttempts.Add(attempt);
        try
        {
            await _context.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            return new DailySudokuSubmitResultDto
            {
                Success = false,
                Message = T("Bugünün Günlük Sudoku hakkınızı zaten kullandınız.", "You already used today's Sudoku attempt.")
            };
        }

        return new DailySudokuSubmitResultDto
        {
            Success = true,
            IsCompleted = attempt.IsCompleted,
            IsFailed = attempt.IsFailed,
            MistakeCount = wrongOrEmptyCount,
            Score = attempt.Score,
            IsSavedPermanently = true,
            Message = attempt.IsCompleted
                ? T("Tebrikler! Bugünün Günlük Sudoku bulmacası doğrulandı ve takviminize işlendi.", "Well done! Today's Sudoku is verified and added to your calendar.")
                : T($"Bugünün Günlük Sudoku deneme hakkınız tamamlandı ({wrongOrEmptyCount} hatalı/boş hücre). Yarın yeni bulmacada görüşmek üzere!", $"Today's attempt is over ({wrongOrEmptyCount} wrong or empty cells). See you at tomorrow's puzzle!")
        };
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
            var diffLabel = att.Difficulty switch { "easy" => T("Kolay", "Easy"), "hard" => T("Zor", "Hard"), _ => T("Orta", "Medium") };

            result.Add(new DailySudokuLeaderboardEntryDto
            {
                Rank = i + 1,
                UserId = att.UserId,
                PlayerName = safeName,
                AvatarIcon = avatar.Icon,
                AvatarBg = avatar.BgGradient,
                AvatarImagePath = avatar.ImagePath,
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
