using Microsoft.EntityFrameworkCore;
using Nights.Data;
using Nights.Models.Entities;
using Nights.Services.Interfaces;

namespace Nights.Services.Implementations;

public sealed class TabooService : ITabooService
{
    private readonly ApplicationDbContext _context;
    private readonly IAuditLogService _auditLogService;

    public TabooService(ApplicationDbContext context, IAuditLogService auditLogService)
    {
        _context = context;
        _auditLogService = auditLogService;
    }

    public async Task<List<TabooCardDto>> GetShuffledDeckAsync(int count = 60, CancellationToken ct = default)
    {
        var all = await _context.TabooCards
            .AsNoTracking()
            .Where(c => c.IsActive)
            .ToListAsync(ct);

        var rng = Random.Shared;
        return all
            .OrderBy(_ => rng.Next())
            .Take(Math.Clamp(count, 10, 200))
            .Select(c => new TabooCardDto
            {
                Id = c.Id,
                Word = c.Word,
                Forbidden = [c.Forbidden1, c.Forbidden2, c.Forbidden3, c.Forbidden4, c.Forbidden5],
                Category = c.Category
            })
            .ToList();
    }

    public Task<List<TabooCard>> GetAllForAdminAsync(CancellationToken ct = default)
        => _context.TabooCards.AsNoTracking().OrderByDescending(c => c.CreatedAtUtc).ThenBy(c => c.Word).ToListAsync(ct);

    public async Task<(bool Success, string Message)> CreateCardAsync(
        string word, string f1, string f2, string f3, string f4, string f5, string category, string performedBy, CancellationToken ct = default)
    {
        var cleanWord = (word ?? string.Empty).Trim().ToUpperInvariant();
        if (cleanWord.Length < 2 || string.IsNullOrWhiteSpace(f1) || string.IsNullOrWhiteSpace(f2) ||
            string.IsNullOrWhiteSpace(f3) || string.IsNullOrWhiteSpace(f4) || string.IsNullOrWhiteSpace(f5))
        {
            return (false, "Ana kelime ve 5 yasaklı kelimenin tamamı zorunludur.");
        }

        if (await _context.TabooCards.AnyAsync(c => c.Word == cleanWord, ct))
            return (false, $"'{cleanWord}' kelimesi zaten havuzda mevcut.");

        var card = new TabooCard
        {
            Word = cleanWord[..Math.Min(cleanWord.Length, 80)],
            Forbidden1 = f1.Trim()[..Math.Min(f1.Trim().Length, 60)],
            Forbidden2 = f2.Trim()[..Math.Min(f2.Trim().Length, 60)],
            Forbidden3 = f3.Trim()[..Math.Min(f3.Trim().Length, 60)],
            Forbidden4 = f4.Trim()[..Math.Min(f4.Trim().Length, 60)],
            Forbidden5 = f5.Trim()[..Math.Min(f5.Trim().Length, 60)],
            Category = string.IsNullOrWhiteSpace(category) ? "Genel" : category.Trim()[..Math.Min(category.Trim().Length, 50)],
            IsActive = true,
            CreatedAtUtc = DateTime.UtcNow
        };

        _context.TabooCards.Add(card);
        await _context.SaveChangesAsync(ct);

        await _auditLogService.LogAsync("TabooCardCreated", $"Yeni Tabu kartı eklendi: {card.Word}.", "TabooCard", card.Id.ToString(), "Information", performedBy, component: "TabooService", ct: ct);
        return (true, $"'{card.Word}' Tabu kartı eklendi.");
    }

    public async Task<(bool Success, string Message)> DeleteCardAsync(int id, string performedBy, CancellationToken ct = default)
    {
        var card = await _context.TabooCards.FindAsync([id], ct);
        if (card == null) return (false, "Kart bulunamadı.");

        _context.TabooCards.Remove(card);
        await _context.SaveChangesAsync(ct);
        return (true, $"'{card.Word}' kartı silindi.");
    }

    public Task<int> GetTotalCountAsync(CancellationToken ct = default)
        => _context.TabooCards.AsNoTracking().CountAsync(ct);
}
