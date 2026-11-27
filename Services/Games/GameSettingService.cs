using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Nights.Data;
using Nights.Models.Entities;
using Nights.Services.Interfaces;

namespace Nights.Services.Games;

public sealed class EffectiveGameSettingDto
{
    public string GameSlug { get; init; } = string.Empty;
    public bool IsEnabled { get; init; } = true;
    public int BaseTop1Points { get; init; } = 100;
    public Dictionary<string, double> DifficultyMultipliers { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public DateTime UpdatedAtUtc { get; init; }

    public double GetMultiplier(GameDifficultyOption diff)
    {
        if (DifficultyMultipliers.TryGetValue(diff.Key, out var byKey) && byKey > 0)
            return byKey;

        if (DifficultyMultipliers.TryGetValue(diff.Label, out var byLabel) && byLabel > 0)
            return byLabel;

        return diff.Multiplier;
    }
}

public interface IGameSettingService
{
    Task<IReadOnlyDictionary<string, EffectiveGameSettingDto>> GetAllEffectiveSettingsAsync(CancellationToken ct = default);
    Task<EffectiveGameSettingDto?> GetEffectiveSettingAsync(string gameSlug, CancellationToken ct = default);
    Task<(bool Success, string Message)> UpdateGameSettingAsync(
        string gameSlug,
        bool isEnabled,
        int baseTop1Points,
        Dictionary<string, double> difficultyMultipliers,
        string? adminUserName,
        string? ipAddress,
        CancellationToken ct = default);
}

public sealed class GameSettingService : IGameSettingService
{
    private const string SettingsCacheKey = "Divan.Oyunhane.EffectiveGameSettings.v1";
    private const string ScoreCacheVersionKey = "Divan.Oyunhane.CacheVersion";

    private readonly ApplicationDbContext _context;
    private readonly IGameRegistryService _registry;
    private readonly IMemoryCache _cache;
    private readonly IAuditLogService _auditLogService;
    private readonly ILogger<GameSettingService> _logger;

    public GameSettingService(
        ApplicationDbContext context,
        IGameRegistryService registry,
        IMemoryCache cache,
        IAuditLogService auditLogService,
        ILogger<GameSettingService> logger)
    {
        _context = context;
        _registry = registry;
        _cache = cache;
        _auditLogService = auditLogService;
        _logger = logger;
    }

    public async Task<IReadOnlyDictionary<string, EffectiveGameSettingDto>> GetAllEffectiveSettingsAsync(CancellationToken ct = default)
    {
        var cached = await _cache.GetOrCreateAsync(SettingsCacheKey, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(30);

            var modules = _registry.GetAllGames();
            var dbSettings = await _context.GameSettings
                .AsNoTracking()
                .ToListAsync(ct);

            var dbBySlug = dbSettings.ToDictionary(s => s.GameSlug, StringComparer.OrdinalIgnoreCase);
            var missingToSeed = new List<GameSetting>();
            var map = new Dictionary<string, EffectiveGameSettingDto>(StringComparer.OrdinalIgnoreCase);

            foreach (var module in modules)
            {
                if (dbBySlug.TryGetValue(module.Slug, out var existing))
                {
                    map[module.Slug] = ToEffectiveDto(existing, module);
                }
                else
                {
                    var defaultDict = module.Difficulties.ToDictionary(
                        d => d.Key,
                        d => d.Multiplier,
                        StringComparer.OrdinalIgnoreCase);

                    var seeded = new GameSetting
                    {
                        GameSlug = module.Slug,
                        IsEnabled = module.IsActive,
                        BaseTop1Points = Math.Clamp(module.DefaultTop1Points, 5, 500),
                        DifficultyMultipliersJson = JsonSerializer.Serialize(defaultDict),
                        UpdatedAtUtc = DateTime.UtcNow
                    };
                    missingToSeed.Add(seeded);
                    map[module.Slug] = ToEffectiveDto(seeded, module);
                }
            }

            if (missingToSeed.Count > 0)
            {
                try
                {
                    _context.GameSettings.AddRange(missingToSeed);
                    await _context.SaveChangesAsync(ct);
                    _logger.LogInformation("[GameSettingService] {Count} oyun için varsayılan puan ayarları veritabanına eklendi.", missingToSeed.Count);
                }
                catch (Exception ex)
                {
                    // Eşzamanlı ilk isteklerde unique index çakışmasını sessizce tolere et
                    _logger.LogWarning(ex, "[GameSettingService] Varsayılan oyun ayarları seed edilirken eşzamanlılık uyarısı.");
                }
            }

            return map;
        });

        return cached ?? new Dictionary<string, EffectiveGameSettingDto>(StringComparer.OrdinalIgnoreCase);
    }

    public async Task<EffectiveGameSettingDto?> GetEffectiveSettingAsync(string gameSlug, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(gameSlug))
            return null;

        var all = await GetAllEffectiveSettingsAsync(ct);
        return all.GetValueOrDefault(gameSlug.Trim());
    }

    public async Task<(bool Success, string Message)> UpdateGameSettingAsync(
        string gameSlug,
        bool isEnabled,
        int baseTop1Points,
        Dictionary<string, double> difficultyMultipliers,
        string? adminUserName,
        string? ipAddress,
        CancellationToken ct = default)
    {
        var module = _registry.GetAllGames().FirstOrDefault(m =>
            string.Equals(m.Slug, gameSlug, StringComparison.OrdinalIgnoreCase));

        if (module == null)
        {
            return (false, "Geçersiz oyun modülü.");
        }

        var clampedBasePoints = Math.Clamp(baseTop1Points, 5, 500);
        var sanitizedMultipliers = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);

        foreach (var diff in module.Difficulties)
        {
            double val = diff.Multiplier;
            if (difficultyMultipliers.TryGetValue(diff.Key, out var byKey) && !double.IsNaN(byKey) && !double.IsInfinity(byKey))
            {
                val = byKey;
            }
            else if (difficultyMultipliers.TryGetValue(diff.Label, out var byLabel) && !double.IsNaN(byLabel) && !double.IsInfinity(byLabel))
            {
                val = byLabel;
            }

            sanitizedMultipliers[diff.Key] = Math.Round(Math.Clamp(val, 0.1, 5.0), 2);
        }

        var json = JsonSerializer.Serialize(sanitizedMultipliers);
        var now = DateTime.UtcNow;

        var entity = await _context.GameSettings
            .FirstOrDefaultAsync(g => g.GameSlug == module.Slug, ct);

        if (entity == null)
        {
            entity = new GameSetting
            {
                GameSlug = module.Slug,
                IsEnabled = isEnabled,
                BaseTop1Points = clampedBasePoints,
                DifficultyMultipliersJson = json,
                UpdatedAtUtc = now
            };
            _context.GameSettings.Add(entity);
        }
        else
        {
            entity.IsEnabled = isEnabled;
            entity.BaseTop1Points = clampedBasePoints;
            entity.DifficultyMultipliersJson = json;
            entity.UpdatedAtUtc = now;
        }

        await _context.SaveChangesAsync(ct);

        // Hem oyun ayarları önbelleğini hem de Genel Top-Tier List önbelleğini anında geçersiz kıl
        _cache.Remove(SettingsCacheKey);
        var currentScoreVer = _cache.TryGetValue(ScoreCacheVersionKey, out int ver) ? ver : 1;
        _cache.Set(ScoreCacheVersionKey, currentScoreVer + 1, new MemoryCacheEntryOptions
        {
            Priority = CacheItemPriority.NeverRemove
        });

        await _auditLogService.LogAsync(
            category: "GameSettingUpdated",
            summary: $"'{module.Title}' oyun ayarları güncellendi: Aktif={isEnabled}, 1. Sıra Baz Puanı={clampedBasePoints}, Çarpanlar={json}",
            targetEntityType: nameof(GameSetting),
            targetEntityId: module.Slug,
            logLevel: "Information",
            username: adminUserName ?? "Admin",
            ipAddress: ipAddress,
            component: "AdminGamesController",
            ct: ct);

        _logger.LogInformation("[GameSettingService] Oyun ayarı güncellendi. Slug={Slug}, Enabled={Enabled}, BasePts={Pts}",
            module.Slug, isEnabled, clampedBasePoints);

        return (true, $"'{module.Title}' puanlama ve zorluk katsayıları güncellendi; Genel Top-Tier List yenilendi.");
    }

    private static EffectiveGameSettingDto ToEffectiveDto(GameSetting setting, IGameModule module)
    {
        var parsed = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);

        if (!string.IsNullOrWhiteSpace(setting.DifficultyMultipliersJson))
        {
            try
            {
                var raw = JsonSerializer.Deserialize<Dictionary<string, double>>(setting.DifficultyMultipliersJson);
                if (raw != null)
                {
                    foreach (var kv in raw)
                    {
                        if (!string.IsNullOrWhiteSpace(kv.Key) && kv.Value > 0)
                        {
                            parsed[kv.Key.Trim()] = kv.Value;
                        }
                    }
                }
            }
            catch
            {
                // Bozuk JSON durumunda modül varsayılanlarına düş
            }
        }

        foreach (var diff in module.Difficulties)
        {
            if (!parsed.ContainsKey(diff.Key) && !parsed.ContainsKey(diff.Label))
            {
                parsed[diff.Key] = diff.Multiplier;
            }
        }

        return new EffectiveGameSettingDto
        {
            GameSlug = module.Slug,
            IsEnabled = setting.IsEnabled,
            BaseTop1Points = Math.Clamp(setting.BaseTop1Points, 5, 500),
            DifficultyMultipliers = parsed,
            UpdatedAtUtc = setting.UpdatedAtUtc
        };
    }
}
