using SIPackages;
using SIPackages.Models;
using SkiaSharp;

namespace SIQuester.Mac.Tools.Frames;

/// <summary>
/// Format of pictures which are added to the package.
/// </summary>
/// <param name="MaxSize">Maximum width and height.</param>
/// <param name="Quality">JPEG quality.</param>
internal sealed record FrameFormat(int MaxSize, int Quality);

/// <summary>
/// Picture ready to be added to a package.
/// </summary>
/// <param name="Data">JPEG file.</param>
/// <param name="Width">Width in pixels.</param>
/// <param name="Height">Height in pixels.</param>
/// <param name="Look">Reduced copy which is used to compare pictures.</param>
internal sealed record EncodedFrame(byte[] Data, int Width, int Height, FrameLook Look);

/// <summary>
/// Converts frames of a video to JPEG files.
/// </summary>
internal static class FrameEncoder
{
    private const int MinQuality = 40;
    private const int QualityStep = 8;

    /// <summary>
    /// Bigger pictures are not recommended by the game and forbidden by the quality control.
    /// </summary>
    private static readonly long MaxLength = Quality.FileSizeMb[CollectionNames.ImagesStorageName] * 1024L * 1024;

    /// <summary>
    /// Decodes a picture received from a video.
    /// </summary>
    /// <exception cref="InvalidDataException">It is not a picture.</exception>
    public static SKBitmap Decode(byte[] data)
    {
        using var stream = new MemoryStream(data, false);
        using var codec = SKCodec.Create(stream);
        return (codec == null ? null : SKBitmap.Decode(codec)) ?? throw new InvalidDataException("The frame cannot be decoded");
    }

    /// <summary>
    /// Creates a file: cuts black bars, reduces the picture and compresses it.
    /// </summary>
    /// <param name="picture">Frame of the video.</param>
    /// <param name="area">Area without black bars as parts of the width and the height.</param>
    /// <param name="format">Required format.</param>
    public static EncodedFrame Encode(SKBitmap picture, SKRect? area, FrameFormat format)
    {
        using var part = new SKBitmap();
        var source = area is { } rectangle && picture.ExtractSubset(part, BlackBars.GetArea(rectangle, picture.Width, picture.Height)) ? part : picture;

        var scale = Math.Min(1, (double)format.MaxSize / Math.Max(source.Width, source.Height));

        if (scale == 1)
        {
            return Compress(source, format.Quality);
        }

        var size = new SKImageInfo(
            Math.Max(1, (int)Math.Round(source.Width * scale)),
            Math.Max(1, (int)Math.Round(source.Height * scale)),
            source.ColorType,
            source.AlphaType);

        using var reduced = source.Resize(size, new SKSamplingOptions(SKCubicResampler.Mitchell)) ?? throw new InvalidDataException("The frame cannot be reduced");
        return Compress(reduced, format.Quality);
    }

    private static EncodedFrame Compress(SKBitmap picture, int quality)
    {
        using var image = SKImage.FromBitmap(picture);

        while (true)
        {
            using var data = image.Encode(SKEncodedImageFormat.Jpeg, quality);

            if (data.Size <= MaxLength || quality <= MinQuality)
            {
                return new EncodedFrame(data.ToArray(), picture.Width, picture.Height, FrameLook.Create(picture));
            }

            quality = Math.Max(MinQuality, quality - QualityStep);
        }
    }
}
