using Nights.Models.Entities;

namespace Nights.Services.Interfaces;

public sealed class TabooCardDto
{
    public int Id { get; init; }
    public string Word { get; init; } = string.Empty;
    public string[] Forbidden { get; init; } = Array.Empty<string>();
    public string Category { get; init; } = string.Empty;
}

public interface ITabooService
{
    Task<List<TabooCardDto>> GetShuffledDeckAsync(int count = 60, CancellationToken ct = default);
    Task<List<TabooCard>> GetAllForAdminAsync(CancellationToken ct = default);
    Task<(bool Success, string Message)> CreateCardAsync(string word, string f1, string f2, string f3, string f4, string f5, string category, string performedBy, CancellationToken ct = default);
    Task<(bool Success, string Message)> DeleteCardAsync(int id, string performedBy, CancellationToken ct = default);
    Task<int> GetTotalCountAsync(CancellationToken ct = default);
}
