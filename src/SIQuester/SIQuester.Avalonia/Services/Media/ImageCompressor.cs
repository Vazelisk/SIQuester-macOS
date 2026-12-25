using SIQuester.Model;
using SkiaSharp;

namespace SIQuester.Mac.Services.Media;

/// <summary>
/// Reduces images the same way as the original editor does: the larger side is limited, JPEG quality is 90.
/// </summary>
internal static class ImageCompressor
{
    public const int DefaultMaxSize = 800;
    public const int DefaultQuality = 90;

    /// <summary>
    /// Compresses the image and returns a path to the new file, or the original path when nothing has to be done.
    /// </summary>
    public static string Compress(string path, int maxSize = DefaultMaxSize, int quality = DefaultQuality)
    {
        var extension = Path.GetExtension(path).ToLowerInvariant();

        if (extension is not (".jpg" or ".jpeg" or ".jpe" or ".png"))
        {
            return path;
        }

        using var codec = SKCodec.Create(path);

        if (codec == null)
        {
            return path;
        }

        using var source = Decode(codec);

        if (source == null || (source.Width <= maxSize && source.Height <= maxSize))
        {
            return path;
        }

        var scale = Math.Min((double)maxSize / source.Width, (double)maxSize / source.Height);
        var size = new SKSizeI(Math.Max(1, (int)Math.Round(source.Width * scale)), Math.Max(1, (int)Math.Round(source.Height * scale)));

        using var resized = source.Resize(new SKImageInfo(size.Width, size.Height, source.ColorType, source.AlphaType), new SKSamplingOptions(SKCubicResampler.Mitchell));

        if (resized == null)
        {
            return path;
        }

        using var image = SKImage.FromBitmap(resized);
        using var data = image.Encode(extension == ".png" ? SKEncodedImageFormat.Png : SKEncodedImageFormat.Jpeg, quality);

        var folder = Path.Combine(Path.GetTempPath(), AppSettings.ProductName, AppSettings.MediaFolderName, Guid.NewGuid().ToString());
        Directory.CreateDirectory(folder);

        var result = Path.Combine(folder, Path.GetFileName(path));

        using (var stream = File.Create(result))
        {
            data.SaveTo(stream);
        }

        return result;
    }

    /// <summary>
    /// Decodes the image and applies its EXIF orientation: the orientation tag is lost after encoding.
    /// </summary>
    private static SKBitmap? Decode(SKCodec codec)
    {
        var bitmap = SKBitmap.Decode(codec);
        return bitmap == null ? null : ImageOrientation.Apply(bitmap, codec.EncodedOrigin);
    }
}
