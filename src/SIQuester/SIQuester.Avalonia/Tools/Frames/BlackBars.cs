using SkiaSharp;

namespace SIQuester.Mac.Tools.Frames;

/// <summary>
/// Finds black bars around the picture: wide films are often stored with them.
/// </summary>
internal static class BlackBars
{
    /// <summary>
    /// Points of bars can be not completely black because of compression.
    /// </summary>
    private const byte MaxBrightness = 30;

    /// <summary>
    /// Part of lighter points allowed in a bar.
    /// </summary>
    private const double AllowedNoise = 0.004;

    /// <summary>
    /// Narrower bars are not noticeable.
    /// </summary>
    private const double MinBarPart = 0.01;

    /// <summary>
    /// If less than this part of a side is left, it is a dark scene but not bars.
    /// </summary>
    private const double MinContentPart = 0.5;

    /// <summary>
    /// Points on the border of the picture are blurred, so they are cut too.
    /// </summary>
    private const int BorderBlur = 2;

    /// <summary>
    /// Finds the area without bars which is common for several frames of a film. A single dark frame cannot spoil the result.
    /// </summary>
    /// <remarks>
    /// Bars are always symmetrical, unlike shadows in a scene.
    /// </remarks>
    /// <param name="frames">Frames of the same size.</param>
    /// <returns>Area as parts of the width and the height, or null if there are no bars.</returns>
    public static SKRect? Find(IEnumerable<SKBitmap> frames)
    {
        var bars = frames.Select(FindBars).OfType<SKSize>().ToArray();

        if (bars.Length == 0)
        {
            return null;
        }

        var (width, height) = (bars.Min(bar => bar.Width), bars.Min(bar => bar.Height));

        // A narrow bar is not worth cutting
        (width, height) = (width < MinBarPart ? 0 : width, height < MinBarPart ? 0 : height);

        return width + height > 0 && 1 - 2 * width >= MinContentPart && 1 - 2 * height >= MinContentPart
            ? new SKRect(width, height, 1 - width, 1 - height)
            : null;
    }

    /// <summary>
    /// Gets the size of a vertical and of a horizontal bar as parts of the picture. Returns null for a completely black frame.
    /// </summary>
    private static SKSize? FindBars(SKBitmap frame)
    {
        var (width, height) = (frame.Width, frame.Height);
        var brightness = Array.ConvertAll(frame.Pixels, FrameLook.GetBrightness);

        bool isDarkRow(int y) => IsDark(Enumerable.Range(0, width).Select(x => brightness[y * width + x]), width);
        bool isDarkColumn(int x) => IsDark(Enumerable.Range(0, height).Select(y => brightness[y * width + x]), height);

        var rows = Enumerable.Range(0, height / 2).TakeWhile(y => isDarkRow(y) && isDarkRow(height - 1 - y)).Count();
        var columns = Enumerable.Range(0, width / 2).TakeWhile(x => isDarkColumn(x) && isDarkColumn(width - 1 - x)).Count();

        return rows == height / 2 ? null : new SKSize((float)columns / width, (float)rows / height);
    }

    private static bool IsDark(IEnumerable<byte> points, int count) => points.Count(point => point > MaxBrightness) <= count * AllowedNoise;

    /// <summary>
    /// Converts the area to points of a picture.
    /// </summary>
    public static SKRectI GetArea(SKRect area, int width, int height)
    {
        var (left, top) = (GetBorder(area.Left, width), GetBorder(area.Top, height));
        return new SKRectI(left, top, width - GetBorder(1 - area.Right, width), height - GetBorder(1 - area.Bottom, height));
    }

    private static int GetBorder(float bar, int size) => bar > 0 ? (int)Math.Round(bar * size) + BorderBlur : 0;
}
