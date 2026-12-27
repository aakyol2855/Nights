using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Nights.Data;
using Nights.Infrastructure.Security;
using Nights.Models.Entities;
using Nights.Services.Interfaces;

namespace Nights.Services.Implementations;

/// <summary>
/// Tıp kartı paketlerini alır, inceler ve siteye ekler.
/// Dosya küçük parçalar halinde diske eklenir; bağlantı koparsa alınan bayt sayısından devam edilir.
/// Paket: içinde paket.json ve resim/{özet}.webp dosyaları olan zip (resimsiz paket düz JSON da olabilir).
/// </summary>
public sealed partial class MedicalCardPackageService(
    ApplicationDbContext db,
    IMemoryCache cache,
    IWebHostEnvironment env,
    IAuditLogService audit,
    ILogger<MedicalCardPackageService> logger)
{
    public const int MaxChunkBytes = 256 * 1024;
    public const long MaxPackageBytes = 40L * 1024 * 1024;
    private const long MaxJsonBytes = 16L * 1024 * 1024;
    private const long MaxImageBytes = 500 * 1024;
    private const int MaxCards = 5000;
    private const int BatchSize = 100;
    private const int MaxImageSide = 1600;

    // Yazma işleri tek tek yürür: yeniden denenen bir istek öncekiyle yarışmasın
    private static readonly SemaphoreSlim Gate = new(1, 1);

    private static readonly JsonSerializerOptions JsonOut = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public sealed class PackageException(string message) : Exception(message);

    private sealed record PackageFile(
        [property: JsonPropertyName("bicim")] string? Format,
        [property: JsonPropertyName("anahtar")] string? Key,
        [property: JsonPropertyName("ad")] string? Title,
        [property: JsonPropertyName("kartlar")] List<CardRow?>? Cards);

    private sealed record CardRow(
        [property: JsonPropertyName("i")] string? Key,
        [property: JsonPropertyName("d")] string? Subject,
        [property: JsonPropertyName("o")] string? Front,
        [property: JsonPropertyName("a")] string? Answer,
        [property: JsonPropertyName("b")] string? Info,
        [property: JsonPropertyName("y")] string? Detail,
        [property: JsonPropertyName("s")] List<List<string>>? Sources,
        [property: JsonPropertyName("r")] List<string>? Image,
        [property: JsonPropertyName("t")] int AsksImage,
        [property: JsonPropertyName("k")] string? Topic = null,
        [property: JsonPropertyName("n")] List<int>? ClassYears = null);

    private sealed record Plan(string PackKey, string Title, List<MedicalCard> New, List<MedicalCard> Changed, int Same, List<string> Similar, List<string> Invalid);

    public sealed record Preview(string Title, int New, int Changed, int Same, int Similar, int Invalid, int Images,
        IReadOnlyList<string> SimilarExamples, IReadOnlyList<string> InvalidExamples, IReadOnlyList<string> Subjects);

    public sealed record ApplyResult(int Added, int Changed, int BadImages);

    private string WorkDirectory => Path.Combine(env.ContentRootPath, "Storage", "temp-kart");

    [GeneratedRegex("^[0-9]{1,9}-[0-9a-f]{8}$")]
    private static partial Regex UploadIdPattern();

    [GeneratedRegex("^[a-z0-9-]{3,60}$")]
    private static partial Regex PackKeyPattern();

    // ---------------------------------------------------------------- yükleme

    /// <summary>Alınmış bayt sayısı. Kimlik "boyut-özet" biçimindedir; aynı dosya her zaman aynı yerden sürer.</summary>
    public long GetReceived(string uploadId)
    {
        var path = UploadPath(uploadId);
        Directory.CreateDirectory(WorkDirectory);
        foreach (var old in new DirectoryInfo(WorkDirectory).EnumerateFiles())
        {
            if (old.LastWriteTimeUtc < DateTime.UtcNow.AddDays(-3)) old.Delete();
        }
        return File.Exists(path) ? new FileInfo(path).Length : 0;
    }

    /// <summary>Parçayı sona ekler ve yeni toplamı döner. Sıra tutmuyorsa hiçbir şey yazmaz, doğru toplamı döner.</summary>
    public async Task<long> AppendAsync(string uploadId, long offset, byte[] chunk, CancellationToken ct)
    {
        var path = UploadPath(uploadId);
        var size = ExpectedSize(uploadId);
        Directory.CreateDirectory(WorkDirectory);

        await Gate.WaitAsync(ct);
        try
        {
            await using var file = new FileStream(path, FileMode.OpenOrCreate, FileAccess.Write, FileShare.Read);
            if (file.Length != offset || offset + chunk.Length > size) return file.Length;
            file.Position = offset;
            await file.WriteAsync(chunk, CancellationToken.None);
            await file.FlushAsync(CancellationToken.None);
            return file.Length;
        }
        finally
        {
            Gate.Release();
        }
    }

    private static long ExpectedSize(string uploadId)
    {
        if (!UploadIdPattern().IsMatch(uploadId)) throw new PackageException("Yükleme kimliği geçersiz.");
        var size = long.Parse(uploadId.AsSpan(0, uploadId.IndexOf('-')), CultureInfo.InvariantCulture);
        return size is > 0 and <= MaxPackageBytes ? size : throw new PackageException("Paket en fazla 40 MB olabilir.");
    }

    private string UploadPath(string uploadId)
    {
        ExpectedSize(uploadId);
        return Path.Combine(WorkDirectory, uploadId + ".paket");
    }

    /// <summary>Dosyanın tamamı geldi mi ve yolda bozuldu mu (tarayıcıdaki FNV-1a özetiyle aynı).</summary>
    private async Task<string> GetCompleteFileAsync(string uploadId, CancellationToken ct)
    {
        var path = UploadPath(uploadId);
        if (!File.Exists(path) || new FileInfo(path).Length != ExpectedSize(uploadId))
            throw new PackageException("Dosyanın tamamı henüz yüklenmedi.");

        uint hash = 2166136261;
        var buffer = new byte[64 * 1024];
        await using (var file = File.OpenRead(path))
        {
            int read;
            while ((read = await file.ReadAsync(buffer, ct)) > 0)
            {
                for (var i = 0; i < read; i++) hash = unchecked((hash ^ buffer[i]) * 16777619);
            }
        }
        if (uploadId.EndsWith(hash.ToString("x8", CultureInfo.InvariantCulture), StringComparison.Ordinal)) return path;

        File.Delete(path);
        throw new PackageException("Dosya yolda bozulmuş. Yeniden yükle.");
    }

    // ---------------------------------------------------------------- inceleme

    public async Task<Preview> PreviewAsync(string uploadId, CancellationToken ct)
    {
        var path = await GetCompleteFileAsync(uploadId, ct);
        var plan = await BuildPlanAsync(path, ct);
        var cards = plan.New.Concat(plan.Changed).ToList();
        return new Preview(plan.Title, plan.New.Count, plan.Changed.Count, plan.Same, plan.Similar.Count, plan.Invalid.Count,
            cards.Where(c => c.ImageHash != null).Select(c => c.ImageHash).Distinct().Count(),
            plan.Similar.Take(20).ToList(), plan.Invalid.Take(20).ToList(),
            cards.GroupBy(c => c.Subject).OrderByDescending(g => g.Count()).Select(g => $"{g.Key} {g.Count()}").ToList());
    }

    private async Task<Plan> BuildPlanAsync(string path, CancellationToken ct)
    {
        var package = await ReadPackageAsync(path, ct);
        if (package.Format != "tipkart/1") throw new PackageException("Bu dosya bir tıp kartı paketi değil.");
        if (package.Key == null || !PackKeyPattern().IsMatch(package.Key)) throw new PackageException("Paketin anahtarı geçersiz.");
        if (string.IsNullOrWhiteSpace(package.Title) || package.Title.Length > 120) throw new PackageException("Paketin adı geçersiz.");
        if (package.Cards is not { Count: > 0 and <= MaxCards }) throw new PackageException($"Pakette 1 ile {MaxCards} arasında kart olmalı.");

        var existing = await db.MedicalCards.AsNoTracking()
            .Select(c => new { c.Key, c.ContentHash, c.Subject, c.FrontNormalized }).ToListAsync(ct);
        var hashes = existing.ToDictionary(c => c.Key, c => c.ContentHash);
        var fronts = existing.Select(c => (c.Subject, c.FrontNormalized)).ToHashSet();
        var seen = new HashSet<string>();
        var plan = new Plan(package.Key, package.Title.Trim(), [], [], 0, [], []);
        var same = 0;

        for (var i = 0; i < package.Cards.Count; i++)
        {
            var (card, problem) = ToCard(package.Cards[i]);
            if (card == null)
            {
                plan.Invalid.Add($"{i + 1}. kart ({Short(package.Cards[i]?.Front)}): {problem}");
                continue;
            }
            if (!seen.Add(card.Key))
            {
                plan.Similar.Add($"{card.Front} ({card.Subject})");
                continue;
            }
            if (hashes.TryGetValue(card.Key, out var hash))
            {
                if (hash == card.ContentHash) same++;
                else plan.Changed.Add(card);
                continue;
            }
            if (fronts.Add((card.Subject, card.FrontNormalized))) plan.New.Add(card);
            else plan.Similar.Add($"{card.Front} ({card.Subject})");
        }
        return plan with { Same = same };
    }

    private static string Short(string? text) => string.IsNullOrWhiteSpace(text) ? "adsız" : text.Length > 60 ? text[..60] : text;

    private static (MedicalCard? Card, string Problem) ToCard(CardRow? row)
    {
        static bool Fits(string? value, int max) => !string.IsNullOrWhiteSpace(value) && value.Length <= max;

        if (row == null) return (null, "boş kayıt");
        if (!MedicalCardService.IsKey(row.Key)) return (null, "kimliği geçersiz");
        if (!Fits(row.Subject, 60)) return (null, "ders adı eksik ya da uzun");
        if (!Fits(row.Front, 200) || !Fits(row.Answer, 300)) return (null, "ön ya da arka yüzü eksik ya da uzun");
        if (!Fits(row.Info, 1000) || row.Detail?.Length > 3000) return (null, "bilgi metni eksik ya da uzun");
        if (row.Topic?.Length > 80) return (null, "konu adı uzun");
        if (row.ClassYears?.Any(n => n is < 1 or > 6) == true) return (null, "sınıfı 1 ile 6 arasında değil");
        if (Normalize(row.Front!).Length == 0) return (null, "ön yüzünde harf yok");

        var sources = (row.Sources ?? []).Where(s => s is { Count: > 0 } && !string.IsNullOrWhiteSpace(s[0]))
            .Select(s => new[] { s[0], s.Count > 1 && IsWebAddress(s[1]) ? s[1] : "" }).ToList();
        var card = new MedicalCard
        {
            Key = row.Key!,
            Subject = row.Subject!.Trim(),
            Topic = row.Topic?.Trim() ?? "",
            ClassYears = string.Concat((row.ClassYears ?? []).Distinct().Order()),
            Front = row.Front!.Trim(),
            FrontNormalized = Normalize(row.Front!),
            Answer = row.Answer!.Trim(),
            Info = row.Info!.Trim(),
            Detail = row.Detail?.Trim() ?? "",
            SourcesJson = JsonSerializer.Serialize(sources, JsonOut)
        };
        if (card.SourcesJson.Length > 4000) return (null, "kaynak listesi uzun");

        if (row.Image is { Count: > 0 })
        {
            if (row.Image.Count != 4 || !MedicalCardService.IsKey(row.Image[0]) || !IsWebAddress(row.Image[3]) ||
                row.Image[1]?.Length > 300 || row.Image[2]?.Length > 100 || row.Image[3].Length > 800)
                return (null, "resim bilgisi geçersiz");
            card.ImageHash = row.Image[0];
            card.ImageAuthor = row.Image[1];
            card.ImageLicence = row.Image[2];
            card.ImagePage = row.Image[3];
            card.AsksImage = row.AsksImage == 1;
        }

        var content = string.Join('\u001f', card.Subject, card.Front, card.Answer, card.Info, card.Detail,
            card.SourcesJson, card.ImageHash, card.ImageAuthor, card.ImageLicence, card.ImagePage, card.AsksImage);
        // Konusu ve sınıfı olmayan eski paketlerin özeti aynı kalır
        if (card.Topic.Length + card.ClassYears.Length > 0) content += $"\u001f{card.Topic}\u001f{card.ClassYears}";
        card.ContentHash = ShortHash(Encoding.UTF8.GetBytes(content));
        return (card, "");
    }

    private static bool IsWebAddress(string? value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme is "https" or "http" && value!.Length <= 800;

    public static string Normalize(string text)
    {
        var result = new StringBuilder(text.Length);
        foreach (var c in text.ToLowerInvariant().Replace('ı', 'i').Normalize(NormalizationForm.FormD))
        {
            if (char.IsLetterOrDigit(c)) result.Append(c);
        }
        return result.ToString();
    }

    private static string ShortHash(ReadOnlySpan<byte> data) => Convert.ToHexStringLower(SHA256.HashData(data))[..16];

    private static async Task<PackageFile> ReadPackageAsync(string path, CancellationToken ct)
    {
        try
        {
            await using var file = File.OpenRead(path);
            var isZip = file.ReadByte() == 'P' && file.ReadByte() == 'K';
            file.Position = 0;
            byte[] json;
            if (isZip)
            {
                await using var zip = new ZipArchive(file, ZipArchiveMode.Read);
                var entry = zip.GetEntry("paket.json") ?? throw new PackageException("Pakette paket.json yok.");
                json = await ReadEntryAsync(entry, MaxJsonBytes, ct);
            }
            else
            {
                if (file.Length > MaxJsonBytes) throw new PackageException("Paket metni çok büyük.");
                json = new byte[file.Length];
                await file.ReadExactlyAsync(json, ct);
            }
            return JsonSerializer.Deserialize<PackageFile>(json) ?? throw new PackageException("Paket boş.");
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException)
        {
            throw new PackageException("Paket okunamadı, dosya bozuk ya da başka biçimde.");
        }
    }

    /// <summary>Boyut, zip başlığına güvenmeden okurken sınırlanır.</summary>
    private static async Task<byte[]> ReadEntryAsync(ZipArchiveEntry entry, long max, CancellationToken ct)
    {
        await using var source = await entry.OpenAsync(ct);
        using var target = new MemoryStream();
        var buffer = new byte[32 * 1024];
        int read;
        while ((read = await source.ReadAsync(buffer, ct)) > 0)
        {
            if (target.Length + read > max) throw new PackageException($"{entry.Name} izin verilenden büyük.");
            target.Write(buffer, 0, read);
        }
        return target.ToArray();
    }

    // ---------------------------------------------------------------- ekleme

    /// <summary>
    /// Kartları küçük gruplar halinde yazar. Yarıda kalırsa aynı dosya yeniden işlenir: yazılmış kartlar atlanır, paket tamamlanınca açılır.
    /// Yanıtı yolda kaybolan istek yinelenirse ilk sonucu alır.
    /// </summary>
    public async Task<ApplyResult> ApplyAsync(string uploadId, string performedBy)
    {
        var resultKey = $"tipkart_sonuc_{uploadId}";
        await Gate.WaitAsync();
        try
        {
            if (cache.TryGetValue(resultKey, out ApplyResult? earlier) && !File.Exists(UploadPath(uploadId))) return earlier!;

            var path = await GetCompleteFileAsync(uploadId, CancellationToken.None);
            var plan = await BuildPlanAsync(path, CancellationToken.None);
            var badImages = await SaveImagesAsync(path, plan.New.Concat(plan.Changed).ToList());

            if (plan.New.Count > 0) await AddCardsAsync(plan);
            else await CompletePackAsync(plan.PackKey);
            if (plan.Changed.Count > 0) await UpdateCardsAsync(plan.Changed);

            var result = new ApplyResult(plan.New.Count, plan.Changed.Count, badImages);
            cache.Set(resultKey, result, TimeSpan.FromHours(1));
            File.Delete(path);
            await audit.LogAsync("MedicalCardsImported",
                $"Tıp kartı paketi eklendi: {plan.Title} ({result.Added} yeni, {result.Changed} güncellenen kart).",
                "MedicalCardPack", plan.PackKey, username: performedBy, component: "MedicalCardPackageService");
            return result;
        }
        finally
        {
            Gate.Release();
        }
    }

    private async Task AddCardsAsync(Plan plan)
    {
        var pack = await db.MedicalCardPacks.FirstOrDefaultAsync(p => p.Key == plan.PackKey);
        if (pack == null)
        {
            db.MedicalCardPacks.Add(pack = new MedicalCardPack { Key = plan.PackKey, Title = plan.Title });
            await db.SaveChangesAsync();
        }
        var packId = pack.Id;
        db.ChangeTracker.Clear();

        foreach (var batch in plan.New.Chunk(BatchSize))
        {
            foreach (var card in batch) card.PackId = packId;
            db.MedicalCards.AddRange(batch);
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();
        }
        await BumpAsync([packId]);
        await CompletePackAsync(plan.PackKey);
    }

    /// <summary>Yalnızca ilk kez tamamlanan paketi açar; yöneticinin kapattığı paket kapalı kalır.</summary>
    private Task CompletePackAsync(string packKey) =>
        db.MedicalCardPacks.Where(p => p.Key == packKey && p.CompletedAtUtc == null)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.IsActive, true).SetProperty(p => p.CompletedAtUtc, DateTime.UtcNow));

    private async Task UpdateCardsAsync(List<MedicalCard> changed)
    {
        var packs = new HashSet<int>();
        foreach (var batch in changed.Chunk(BatchSize))
        {
            var keys = batch.Select(c => c.Key).ToList();
            var rows = await db.MedicalCards.Where(c => keys.Contains(c.Key)).ToDictionaryAsync(c => c.Key);
            foreach (var source in batch)
            {
                if (!rows.TryGetValue(source.Key, out var row)) continue;
                row.Subject = source.Subject;
                row.Topic = source.Topic;
                row.ClassYears = source.ClassYears;
                row.Front = source.Front;
                row.FrontNormalized = source.FrontNormalized;
                row.Answer = source.Answer;
                row.Info = source.Info;
                row.Detail = source.Detail;
                row.SourcesJson = source.SourcesJson;
                row.ImageHash = source.ImageHash;
                row.ImageAuthor = source.ImageAuthor;
                row.ImageLicence = source.ImageLicence;
                row.ImagePage = source.ImagePage;
                row.AsksImage = source.AsksImage;
                row.ContentHash = source.ContentHash;
                packs.Add(row.PackId);
            }
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();
        }
        await BumpAsync(packs);
    }

    private Task BumpAsync(IReadOnlyCollection<int> packIds) =>
        db.MedicalCardPacks.Where(p => packIds.Contains(p.Id))
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.Version, p => p.Version + 1));

    /// <summary>Kartların resimlerini diske çıkarır. Eksik ya da bozuk resmin kartı resimsiz eklenir.</summary>
    private async Task<int> SaveImagesAsync(string path, List<MedicalCard> cards)
    {
        var withImage = cards.Where(c => c.ImageHash != null).GroupBy(c => c.ImageHash!).ToList();
        if (withImage.Count == 0) return 0;

        var directory = MedicalCardService.ImageDirectory(env);
        Directory.CreateDirectory(directory);
        await using var file = File.OpenRead(path);
        ZipArchive? zip = null;
        try
        {
            zip = new ZipArchive(file, ZipArchiveMode.Read);
        }
        catch (InvalidDataException)
        {
            // Düz JSON paketi: resimler sitede zaten varsa kullanılır
        }

        var bad = 0;
        using (zip)
        {
            foreach (var group in withImage)
            {
                var target = Path.Combine(directory, group.Key + ".webp");
                if (File.Exists(target)) continue;
                try
                {
                    var entry = zip?.GetEntry($"resim/{group.Key}.webp") ?? throw new InvalidOperationException("Resim pakette yok.");
                    var data = await ReadEntryAsync(entry, MaxImageBytes, CancellationToken.None);
                    if (ShortHash(data) != group.Key) throw new InvalidOperationException("Resim özeti tutmuyor.");
                    if (data.Length < 12 || !data.AsSpan(0, 4).SequenceEqual("RIFF"u8) || !data.AsSpan(8, 4).SequenceEqual("WEBP"u8))
                        throw new InvalidOperationException("Resim WebP değil.");
                    using (var image = await SafeImage.LoadAsync(new MemoryStream(data)))
                    {
                        if (image.Width > MaxImageSide || image.Height > MaxImageSide) throw new InvalidOperationException("Resim çok büyük.");
                    }
                    await File.WriteAllBytesAsync(target + ".yeni", data);
                    File.Move(target + ".yeni", target, overwrite: true);
                }
                catch (Exception ex) when (ex is InvalidOperationException or PackageException or InvalidDataException)
                {
                    logger.LogWarning(ex, "Tıp kartı resmi alınamadı: {Hash}", group.Key);
                    bad++;
                    foreach (var card in group)
                    {
                        card.ImageHash = card.ImageAuthor = card.ImageLicence = card.ImagePage = null;
                        card.AsksImage = false;
                        // Özet boş kalır: düzgün resimli paket sonradan yüklenirse kart güncellenir
                        card.ContentHash = "";
                    }
                }
            }
        }
        return bad;
    }

    // ---------------------------------------------------------------- yönetim

    public async Task<bool> TogglePackAsync(int id, CancellationToken ct) =>
        await db.MedicalCardPacks.Where(p => p.Id == id && p.CompletedAtUtc != null)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.IsActive, p => !p.IsActive), ct) > 0;

    public async Task<bool> ToggleCardAsync(int id, CancellationToken ct)
    {
        var packId = await db.MedicalCards.Where(c => c.Id == id).Select(c => (int?)c.PackId).FirstOrDefaultAsync(ct);
        if (packId == null) return false;
        await db.MedicalCards.Where(c => c.Id == id).ExecuteUpdateAsync(s => s.SetProperty(c => c.IsHidden, c => !c.IsHidden), ct);
        await BumpAsync([packId.Value]);
        return true;
    }

    /// <summary>Paketi, kartlarını ve bildirimlerini siler. Üyelerin ilerlemesi kalır; paket geri yüklenirse kaldığı yerden sürer.</summary>
    public async Task<string?> DeletePackAsync(int id, string performedBy)
    {
        await Gate.WaitAsync();
        try
        {
            var title = await db.MedicalCardPacks.Where(p => p.Id == id).Select(p => p.Title).FirstOrDefaultAsync();
            if (title == null) return null;

            var images = await db.MedicalCards.Where(c => c.PackId == id && c.ImageHash != null).Select(c => c.ImageHash!).Distinct().ToListAsync();
            await db.MedicalCardReports.Where(r => db.MedicalCards.Any(c => c.PackId == id && c.Key == r.CardKey)).ExecuteDeleteAsync();
            await db.MedicalCardPacks.Where(p => p.Id == id).ExecuteDeleteAsync();

            var used = (await db.MedicalCards.Where(c => c.ImageHash != null).Select(c => c.ImageHash!).Distinct().ToListAsync()).ToHashSet();
            foreach (var hash in images.Where(h => !used.Contains(h)))
                File.Delete(Path.Combine(MedicalCardService.ImageDirectory(env), hash + ".webp"));

            await audit.LogAsync("MedicalCardPackDeleted", $"Tıp kartı paketi silindi: {title}.", "MedicalCardPack", id.ToString(CultureInfo.InvariantCulture),
                username: performedBy, component: "MedicalCardPackageService");
            return title;
        }
        finally
        {
            Gate.Release();
        }
    }
}
