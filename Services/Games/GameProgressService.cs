using Microsoft.EntityFrameworkCore;
using Nights.Data;
using Nights.Models.Entities;

namespace Nights.Services.Games;

/// <summary>Üyelerin oyun ilerlemesini hesaplarında saklar.</summary>
public sealed class GameProgressService(ApplicationDbContext context)
{
    public const int MaxLength = 128 * 1024;

    public Task<GameProgress?> GetAsync(string userId, string gameSlug, CancellationToken ct = default) =>
        context.GameProgresses.AsNoTracking().FirstOrDefaultAsync(p => p.UserId == userId && p.GameSlug == gameSlug, ct);

    /// <summary>
    /// Yalnızca <paramref name="revision"/> hâlâ güncelse yazar. null: arada başka bir cihaz yazmış,
    /// oyun yeni kopyayı okuyup birleştirmeli.
    /// </summary>
    public async Task<int?> SaveAsync(string userId, string gameSlug, int revision, string data, CancellationToken ct = default)
    {
        var row = await context.GameProgresses.FirstOrDefaultAsync(p => p.UserId == userId && p.GameSlug == gameSlug, ct);
        if ((row?.Revision ?? 0) != revision) return null;
        if (row == null)
        {
            row = new GameProgress { UserId = userId, GameSlug = gameSlug };
            context.GameProgresses.Add(row);
        }

        row.Data = data;
        row.Revision = revision + 1;
        row.UpdatedAtUtc = DateTime.UtcNow;
        try
        {
            await context.SaveChangesAsync(ct);
            return row.Revision;
        }
        catch (DbUpdateException)
        {
            // Aynı anda iki yazma: ya satırın sürümü değişti ya da ilk satırı diğeri ekledi
            context.ChangeTracker.Clear();
            var current = await GetAsync(userId, gameSlug, ct);
            if (current != null && current.Revision != revision) return null;
            throw;
        }
    }
}
