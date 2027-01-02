using System.Globalization;
using System.Text.RegularExpressions;

namespace Nights.Services.Implementations;

/// <summary>
/// Büyük dosyaları küçük parçalar halinde diske alır; bağlantı koparsa alınan bayt sayısından devam edilir.
/// Dosya adı hiç kullanılmaz, diskteki ad boyut ve özetten üretilir.
/// </summary>
public abstract partial class ChunkedUploads(string directory, long maxBytes, SemaphoreSlim gate)
{
    public const int MaxChunkBytes = 256 * 1024;

    [GeneratedRegex("^[0-9]{1,9}-[0-9a-f]{8}$")]
    private static partial Regex UploadIdPattern();

    public bool Exists(string uploadId) => File.Exists(UploadPath(uploadId));

    /// <summary>Alınmış bayt sayısı. Kimlik "boyut-özet" biçimindedir; aynı dosya her zaman aynı yerden sürer.</summary>
    public long GetReceived(string uploadId)
    {
        var path = UploadPath(uploadId);
        Directory.CreateDirectory(directory);
        foreach (var old in new DirectoryInfo(directory).EnumerateFiles())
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
        Directory.CreateDirectory(directory);
        if (offset == 0) EnsureSpace(size);

        await gate.WaitAsync(ct);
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
            gate.Release();
        }
    }

    private long ExpectedSize(string uploadId)
    {
        if (!UploadIdPattern().IsMatch(uploadId ?? string.Empty)) throw new CardPackageException("Yükleme kimliği geçersiz.");
        var size = long.Parse(uploadId.AsSpan(0, uploadId.IndexOf('-')), CultureInfo.InvariantCulture);
        return size > 0 && size <= maxBytes ? size : throw new CardPackageException($"Dosya en fazla {maxBytes / 1024 / 1024} MB olabilir.");
    }

    private string UploadPath(string uploadId)
    {
        ExpectedSize(uploadId);
        return Path.Combine(directory, uploadId + ".paket");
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

    /// <summary>Yükleme diski doldurup siteyi durdurmasın.</summary>
    protected virtual void EnsureSpace(long size) { }

    public void Delete(string uploadId) => File.Delete(UploadPath(uploadId));
}

/// <summary>Demo imaj arşivleri (.tar).</summary>
public sealed class DemoImageUploads(IWebHostEnvironment env)
    : ChunkedUploads(Path.Combine(env.ContentRootPath, "Storage", "temp-images"), MaxBytes, new SemaphoreSlim(1, 1))
{
    public const long MaxBytes = 500L * 1024 * 1024;

    private readonly string _root = env.ContentRootPath;

    // Arşiv açılınca kendisinden büyük yer tutar
    protected override void EnsureSpace(long size)
    {
        if (new DriveInfo(_root).AvailableFreeSpace < size * 3 + MaxBytes)
            throw new CardPackageException("Sunucuda bu dosya için yeterli boş yer yok.");
    }
}
