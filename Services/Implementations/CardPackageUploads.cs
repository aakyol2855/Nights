using System.IO.Compression;
using System.Text.Json;

namespace Nights.Services.Implementations;

public sealed class CardPackageException(string message) : Exception(message);

/// <summary>Kart paketlerini (tıp ve dil) alır ve içini okur.</summary>
public sealed class CardPackageUploads(IWebHostEnvironment env)
    : ChunkedUploads(Path.Combine(env.ContentRootPath, "Storage", "temp-kart"), 40L * 1024 * 1024, Gate)
{
    private const long MaxJsonBytes = 16L * 1024 * 1024;

    /// <summary>Yazma işleri tek tek yürür: yeniden denenen bir istek öncekiyle yarışmasın.</summary>
    public static readonly SemaphoreSlim Gate = new(1, 1);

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
