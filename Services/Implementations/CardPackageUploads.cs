using System.Globalization;
using System.IO.Compression;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Nights.Services.Implementations;

public sealed class CardPackageException(string message) : Exception(message);

/// <summary>
/// Kart paketlerini (tıp ve dil) alır. Dosya küçük parçalar halinde diske eklenir;
/// bağlantı koparsa alınan bayt sayısından devam edilir.
/// </summary>
public sealed partial class CardPackageUploads(IWebHostEnvironment env)
{
    public const int MaxChunkBytes = 256 * 1024;
    private const long MaxPackageBytes = 40L * 1024 * 1024;
    private const long MaxJsonBytes = 16L * 1024 * 1024;

    /// <summary>Yazma işleri tek tek yürür: yeniden denenen bir istek öncekiyle yarışmasın.</summary>
    public static readonly SemaphoreSlim Gate = new(1, 1);

    private string WorkDirectory => Path.Combine(env.ContentRootPath, "Storage", "temp-kart");

    [GeneratedRegex("^[0-9]{1,9}-[0-9a-f]{8}$")]
    private static partial Regex UploadIdPattern();

    public bool Exists(string uploadId) => File.Exists(UploadPath(uploadId));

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
        if (!UploadIdPattern().IsMatch(uploadId)) throw new CardPackageException("Yükleme kimliği geçersiz.");
        var size = long.Parse(uploadId.AsSpan(0, uploadId.IndexOf('-')), CultureInfo.InvariantCulture);
        return size is > 0 and <= MaxPackageBytes ? size : throw new CardPackageException("Paket en fazla 40 MB olabilir.");
    }

    private string UploadPath(string uploadId)
    {
        ExpectedSize(uploadId);
        return Path.Combine(WorkDirectory, uploadId + ".paket");
    }

    /// <summary>Dosyanın tamamı geldi mi ve yolda bozuldu mu (tarayıcıdaki FNV-1a özetiyle aynı).</summary>
    public async Task<string> GetCompleteFileAsync(string uploadId, CancellationToken ct)
    {
        var path = UploadPath(uploadId);
        if (!File.Exists(path) || new FileInfo(path).Length != ExpectedSize(uploadId))
            throw new CardPackageException("Dosyanın tamamı henüz yüklenmedi.");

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
        throw new CardPackageException("Dosya yolda bozulmuş. Yeniden yükle.");
    }

    /// <summary>Zip içindeki paket.json'u ya da düz JSON dosyasını okur.</summary>
    public static async Task<T> ReadJsonAsync<T>(string path, CancellationToken ct)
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
                var entry = zip.GetEntry("paket.json") ?? throw new CardPackageException("Pakette paket.json yok.");
                json = await ReadEntryAsync(entry, MaxJsonBytes, ct);
            }
            else
            {
                if (file.Length > MaxJsonBytes) throw new CardPackageException("Paket metni çok büyük.");
                json = new byte[file.Length];
                await file.ReadExactlyAsync(json, ct);
            }
            return JsonSerializer.Deserialize<T>(json) ?? throw new CardPackageException("Paket boş.");
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException)
        {
            throw new CardPackageException("Paket okunamadı, dosya bozuk ya da başka biçimde.");
        }
    }

    /// <summary>Boyut, zip başlığına güvenmeden okurken sınırlanır.</summary>
    public static async Task<byte[]> ReadEntryAsync(ZipArchiveEntry entry, long max, CancellationToken ct)
    {
        await using var source = await entry.OpenAsync(ct);
        using var target = new MemoryStream();
        var buffer = new byte[32 * 1024];
        int read;
        while ((read = await source.ReadAsync(buffer, ct)) > 0)
        {
            if (target.Length + read > max) throw new CardPackageException($"{entry.Name} izin verilenden büyük.");
            target.Write(buffer, 0, read);
        }
        return target.ToArray();
    }
}
