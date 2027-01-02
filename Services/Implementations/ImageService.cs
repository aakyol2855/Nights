using Nights.Infrastructure.Security;
using Nights.Services.Interfaces;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Webp;
using SixLabors.ImageSharp.Processing;

namespace Nights.Services.Implementations;

public class ImageService : IImageService
{
    private sealed class DecodeSlot : IDisposable
    {
        private static readonly SemaphoreSlim Slots = new(2, 2);

        public static async Task<DecodeSlot> EnterAsync()
        {
            if (!await Slots.WaitAsync(TimeSpan.FromSeconds(20)))
                throw new InvalidOperationException("Sunucu şu an başka görselleri işliyor, lütfen biraz sonra tekrar deneyin.");
            return new DecodeSlot();
        }

        public void Dispose() => Slots.Release();
    }

    private readonly string _pendingPath;
    private readonly string _approvedPath;
    private readonly string _trashPath;
    private static readonly string[] AllowedExtensions = [".jpg", ".jpeg", ".png", ".webp"];
    private static readonly string[] AllowedContentTypes = ["image/jpeg", "image/jpg", "image/png", "image/webp"];

    public ImageService(IWebHostEnvironment env)
    {
        var baseStorage = Path.GetFullPath(Path.Combine(env.ContentRootPath, "Storage", "uploads"));
        _pendingPath = Path.GetFullPath(Path.Combine(baseStorage, "pending"));
        _approvedPath = Path.GetFullPath(Path.Combine(baseStorage, "approved"));
        _trashPath = Path.GetFullPath(Path.Combine(baseStorage, "trash"));

        Directory.CreateDirectory(_pendingPath);
        Directory.CreateDirectory(_approvedPath);
        Directory.CreateDirectory(_trashPath);
    }

    private static string? ResolveSafePath(string rootDir, string fileName)
    {
        var safeName = Path.GetFileName(fileName);
        if (string.IsNullOrWhiteSpace(safeName) || safeName is "." or "..") return null;

        var fullRoot = rootDir.EndsWith(Path.DirectorySeparatorChar)
            ? rootDir
            : rootDir + Path.DirectorySeparatorChar;
        var fullPath = Path.GetFullPath(Path.Combine(rootDir, safeName));

        return fullPath.StartsWith(fullRoot, StringComparison.Ordinal) ? fullPath : null;
    }

    public Task<string> ProcessAndSavePendingAsync(IFormFile file)
        => ProcessAndSaveAsync(file, saveToApproved: false);

    public async Task<string> ProcessAndSaveAsync(IFormFile file, bool saveToApproved)
    {
        if (file == null || file.Length == 0 || file.Length > 5 * 1024 * 1024)
            throw new InvalidOperationException("Geçersiz dosya boyutu (Maksimum 5MB).");

        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (!AllowedExtensions.Contains(extension))
            throw new InvalidOperationException("Yalnızca JPG, PNG ve WebP formatları desteklenmektedir.");

        var rawContentType = (file.ContentType ?? string.Empty).Split(';', 2)[0].Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(rawContentType) || !AllowedContentTypes.Contains(rawContentType))
            throw new InvalidOperationException("Geçersiz görsel MIME türü. Yalnızca image/jpeg, image/png ve image/webp kabul edilmektedir.");

        using var stream = file.OpenReadStream();
        if (!IsValidImageHeader(stream, extension))
            throw new InvalidOperationException("Dosya başlığı (Magic Bytes) geçersiz veya manipüle edilmiş.");

        stream.Position = 0;

        var safeFileName = $"{Guid.NewGuid():N}.webp";
        var targetDir = saveToApproved ? _approvedPath : _pendingPath;
        var targetFilePath = ResolveSafePath(targetDir, safeFileName)
            ?? throw new InvalidOperationException("Güvenli dosya yolu oluşturulamadı.");

        // 40 megapiksellik tek görsel açılırken ~160 MB ister; aynı anda en çok iki görsel işlenir
        using var slot = await DecodeSlot.EnterAsync();
        using (var image = await SafeImage.LoadAsync(stream))
        {
            // 1. ÖNCE mobil cihaz EXIF Orientation etiketine göre fiziksel pikselleri doğru açıya döndür
            image.Mutate(x => x.AutoOrient());

            // 2. SONRA EXIF, IPTC, XMP ve GPS gibi zararlı/gereksiz metadata verilerini tamamen temizle
            image.Metadata.ExifProfile = null;
            image.Metadata.IptcProfile = null;
            image.Metadata.XmpProfile = null;

            // 3. Maksimum 1600x1200 sınırlandırması (Düşük sunucu belleği koruması)
            if (image.Width > 1600 || image.Height > 1200)
            {
                image.Mutate(x => x.Resize(new ResizeOptions
                {
                    Mode = ResizeMode.Max,
                    Size = new Size(1600, 1200)
                }));
            }

            var encoder = new WebpEncoder { Quality = 75 };
            await image.SaveAsWebpAsync(targetFilePath, encoder);
        }

        return safeFileName;
    }

    public Task<bool> ApproveImageAsync(string fileName)
    {
        var sourcePath = ResolveSafePath(_pendingPath, fileName);
        var destPath = ResolveSafePath(_approvedPath, fileName);

        if (sourcePath == null || destPath == null || !File.Exists(sourcePath)) return Task.FromResult(false);

        File.Move(sourcePath, destPath, overwrite: true);
        return Task.FromResult(true);
    }

    public Task<bool> MoveApprovedToPendingAsync(string fileName)
    {
        var sourcePath = ResolveSafePath(_approvedPath, fileName);
        var destPath = ResolveSafePath(_pendingPath, fileName);

        if (sourcePath == null || destPath == null || !File.Exists(sourcePath)) return Task.FromResult(false);

        File.Move(sourcePath, destPath, overwrite: true);
        return Task.FromResult(true);
    }

    public void DeleteImage(string fileName, bool isPending)
    {
        var path = ResolveSafePath(isPending ? _pendingPath : _approvedPath, fileName);
        if (path != null && File.Exists(path))
        {
            File.Delete(path);
        }
    }

    public (string fullPath, string contentType)? GetImageFile(string fileName, bool isPending)
    {
        var path = ResolveSafePath(isPending ? _pendingPath : _approvedPath, fileName);
        if (path == null || !File.Exists(path)) return null;

        return (path, "image/webp");
    }

    public bool MoveToTrash(string fileName, bool isPending)
    {
        var primarySource = ResolveSafePath(isPending ? _pendingPath : _approvedPath, fileName);
        var fallbackSource = ResolveSafePath(isPending ? _approvedPath : _pendingPath, fileName);
        var sourcePath = (primarySource != null && File.Exists(primarySource))
            ? primarySource
            : (fallbackSource != null && File.Exists(fallbackSource) ? fallbackSource : null);

        var destPath = ResolveSafePath(_trashPath, fileName);
        if (sourcePath == null || destPath == null) return false;

        File.Move(sourcePath, destPath, overwrite: true);
        return true;
    }

    public bool RestoreFromTrash(string fileName, bool restoreToApproved)
    {
        var sourcePath = ResolveSafePath(_trashPath, fileName);
        var destPath = ResolveSafePath(restoreToApproved ? _approvedPath : _pendingPath, fileName);
        if (sourcePath == null || destPath == null || !File.Exists(sourcePath)) return false;

        File.Move(sourcePath, destPath, overwrite: true);
        return true;
    }

    public void DeleteFromTrash(string fileName)
    {
        foreach (var dir in new[] { _trashPath, _pendingPath, _approvedPath })
        {
            var path = ResolveSafePath(dir, fileName);
            if (path != null && File.Exists(path))
            {
                File.Delete(path);
            }
        }
    }

    public (string fullPath, string contentType)? GetTrashImageFile(string fileName)
    {
        var path = ResolveSafePath(_trashPath, fileName);
        if (path == null || !File.Exists(path)) return null;

        return (path, "image/webp");
    }

    private static bool IsValidImageHeader(Stream stream, string extension)
    {
        var header = new byte[12];
        var bytesRead = stream.Read(header, 0, header.Length);
        if (bytesRead < 4) return false;

        // JPEG: FF D8 FF
        if (extension is ".jpg" or ".jpeg")
        {
            return header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF;
        }

        // PNG: 89 50 4E 47 0D 0A 1A 0A
        if (extension is ".png")
        {
            return bytesRead >= 8 &&
                   header[0] == 0x89 && header[1] == 0x50 && header[2] == 0x4E && header[3] == 0x47 &&
                   header[4] == 0x0D && header[5] == 0x0A && header[6] == 0x1A && header[7] == 0x0A;
        }

        // WEBP: RIFF....WEBP (52 49 46 46 .... 57 45 42 50)
        if (extension is ".webp")
        {
            return bytesRead >= 12 &&
                   header[0] == 0x52 && header[1] == 0x49 && header[2] == 0x46 && header[3] == 0x46 &&
                   header[8] == 0x57 && header[9] == 0x45 && header[10] == 0x42 && header[11] == 0x50;
        }

        return false;
    }
}
