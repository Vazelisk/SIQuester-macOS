using SkiaSharp;

namespace SIQuester.Mac.Tools.Frames;

/// <summary>
/// Brightness of a small copy of a picture. Helps to find frames without any content and frames which look the same.
/// </summary>
internal sealed class FrameLook
{
    private const int Width = 32;
    private const int Height = 18;

    /// <summary>
    /// Pictures with a smaller deviation of brightness contain nothing but a background.
    /// </summary>
    private const double MinContrast = 6;

    /// <summary>
    /// If almost all points are darker, nothing can be recognized in the picture.
    /// </summary>
    private const double MinBrightness = 26;

    /// <summary>
    /// Part of the points which are compared with <see cref="MinBrightness" />.
    /// </summary>
    private const double DarkPart = 0.96;

    /// <summary>
    /// Average difference of points of two moments of the same static scene.
    /// </summary>
    private const double SimilarDifference = 3;

    private readonly byte[] _points;

    /// <summary>
    /// Standard deviation of brightness.
    /// </summary>
    public double Contrast { get; }

    /// <summary>
    /// Brightness of the lightest places. Single light points are not taken into account.
    /// </summary>
    public double LightLevel { get; }

    /// <summary>
    /// The picture is almost black, white or has a single colour.
    /// </summary>
    public bool IsBlank => Contrast < MinContrast || LightLevel < MinBrightness;

    private FrameLook(byte[] points)
    {
        _points = points;

        var average = points.Average(point => (double)point);
        Contrast = Math.Sqrt(points.Average(point => (point - average) * (point - average)));
        LightLevel = points.Order().ElementAt((int)(points.Length * DarkPart));
    }

    /// <summary>
    /// Examines the picture.
    /// </summary>
    public static FrameLook Create(SKBitmap bitmap)
    {
        // A small copy is calculated from all points of the picture, not from a few of them
        using var copy = bitmap.Resize(
            new SKImageInfo(Width, Height, SKColorType.Bgra8888, SKAlphaType.Opaque),
            new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear))
            ?? throw new InvalidDataException("The picture cannot be reduced");

        return new FrameLook([.. copy.Pixels.Select(GetBrightness)]);
    }

    /// <summary>
    /// Gets brightness of a colour from 0 to 255.
    /// </summary>
    public static byte GetBrightness(SKColor color) => (byte)((color.Red * 54 + color.Green * 183 + color.Blue * 19) >> 8);

    /// <summary>
    /// Is it almost the same picture.
    /// </summary>
    public bool IsSimilar(FrameLook other) =>
        _points.Zip(other._points, (first, second) => Math.Abs(first - second)).Average() < SimilarDifference;
}
