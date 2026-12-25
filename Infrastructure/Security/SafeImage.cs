using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats;
using SixLabors.ImageSharp.Formats.Gif;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.Formats.Webp;

namespace Nights.Infrastructure.Security;

/// <summary>
/// Ziyaretçiden gelen görselleri açmanın tek yolu.
/// Yalnızca kabul edilen biçimlerin çözücüleri yüklüdür (kütüphanenin TIFF gibi diğer çözücüleri
/// hiç çalışmaz) ve piksel boyutu, görsel belleğe açılmadan önce denetlenir.
/// </summary>
public static class SafeImage
{
    private const long MaxPixels = 40_000_000;
    private const int MaxSide = 12_000;

    private static readonly DecoderOptions Options = new()
    {
        Configuration = new Configuration(
            new JpegConfigurationModule(),
            new PngConfigurationModule(),
            new WebpConfigurationModule(),
            new GifConfigurationModule()),
        MaxFrames = 1
    };

    public static async Task<Image> LoadAsync(Stream stream, CancellationToken ct = default)
    {
        try
        {
            stream.Position = 0;
            var info = await Image.IdentifyAsync(Options, stream, ct);
            if (info.Width > MaxSide || info.Height > MaxSide || (long)info.Width * info.Height > MaxPixels)
                throw new InvalidOperationException("Görselin piksel boyutu çok büyük (en fazla 40 megapiksel).");

            stream.Position = 0;
            return await Image.LoadAsync(Options, stream, ct);
        }
        catch (ImageFormatException)
        {
            throw new InvalidOperationException("Dosya geçerli bir görsel olarak okunamadı.");
        }
    }
}
