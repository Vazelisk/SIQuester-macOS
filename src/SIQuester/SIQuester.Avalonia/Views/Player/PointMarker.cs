using SIQuester.Mac.Services;
using SIQuester.Model;
using SkiaSharp;
using System.Globalization;

namespace SIQuester.Mac.Views.Player;

/// <summary>
/// Shows the right answer of a "select a point" question: neither the original page nor the engine can do it.
/// </summary>
internal static class PointMarker
{
    /// <summary>
    /// The mark is drawn for an image of this size and scaled for others.
    /// </summary>
    private const float BaseSize = 800;

    /// <summary>
    /// The game does not use smaller deviations.
    /// </summary>
    private const double MinimumDeviation = 0.02;

    /// <summary>
    /// Background of the board. Visible through transparent images.
    /// </summary>
    private static readonly SKColor BoardColor = new(0x0A, 0x0E, 0x30);

    /// <summary>
    /// Parses "x,y,ratio". Coordinates are parts of the image size.
    /// </summary>
    public static bool TryParse(string? value, out double x, out double y)
    {
        var parts = (value ?? "").Split(',');
        (x, y) = (0, 0);

        return parts.Length >= 2
            && double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out x)
            && double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out y)
            && x is >= 0 and <= 1
            && y is >= 0 and <= 1;
    }

    /// <summary>
    /// Creates a copy of the image with the marked point and the allowed deviation.
    /// </summary>
    /// <returns>Path to the temporary file or null if the image cannot be decoded.</returns>
    public static string? TryCreate(string imagePath, string point, double deviation)
    {
        if (!TryParse(point, out var x, out var y))
        {
            return null;
        }

        try
        {
            using var bitmap = SKBitmap.Decode(imagePath);

            if (bitmap == null)
            {
                return null;
            }

            using var surface = SKSurface.Create(new SKImageInfo(bitmap.Width, bitmap.Height));
            surface.Canvas.Clear(BoardColor);
            surface.Canvas.DrawBitmap(bitmap, 0, 0);
            Draw(surface.Canvas, bitmap.Width, bitmap.Height, (float)x, (float)y, (float)Math.Max(deviation, MinimumDeviation));

            var folder = Path.Combine(Path.GetTempPath(), AppSettings.ProductName, AppSettings.MediaFolderName);
            Directory.CreateDirectory(folder);
            var fileName = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".jpg");

            using var image = surface.Snapshot();
            using var data = image.Encode(SKEncodedImageFormat.Jpeg, 90);
            using var file = File.Create(fileName);
            data.SaveTo(file);
            return fileName;
        }
        catch (Exception exc) when (exc is IOException or UnauthorizedAccessException or ArgumentException)
        {
            FileLog.Write("Warning", nameof(PointMarker), exc.Message);
            return null;
        }
    }

    private static void Draw(SKCanvas canvas, int width, int height, float x, float y, float deviation)
    {
        var scale = Math.Max(width, height) / BaseSize;
        var center = new SKPoint(x * width, y * height);

        using var paint = new SKPaint { IsAntialias = true, Color = new SKColor(0xFF, 0xA5, 0x00, 0x40) };
        canvas.DrawCircle(center, deviation * Math.Min(width, height), paint);

        paint.IsStroke = true;
        paint.StrokeWidth = 2 * scale;
        paint.Color = new SKColor(0xFF, 0xA5, 0x00);
        canvas.DrawCircle(center, deviation * Math.Min(width, height), paint);

        paint.StrokeWidth = 5 * scale;
        paint.Color = SKColors.White;
        canvas.DrawCircle(center, 8 * scale, paint);

        paint.StrokeWidth = 2 * scale;
        paint.Color = SKColors.Black;
        canvas.DrawCircle(center, 8 * scale, paint);

        paint.IsStroke = false;
        paint.Color = new SKColor(0x28, 0xC8, 0x40);
        canvas.DrawCircle(center, 4 * scale, paint);
    }
}
