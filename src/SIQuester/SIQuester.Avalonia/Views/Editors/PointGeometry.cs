using Avalonia;
using SIQuester.Mac.Helpers;
using System.Globalization;

namespace SIQuester.Mac.Views.Editors;

/// <summary>
/// Calculations for an answer which is a point on a picture.
/// </summary>
/// <remarks>
/// The answer is stored as "x,y,aspect": coordinates are parts of the picture size, aspect is its width divided by height.
/// All numbers are rounded to two digits as in the original editor.
/// </remarks>
internal static class PointGeometry
{
    /// <summary>
    /// Maximum deviation: a half of the smaller side of the picture.
    /// </summary>
    public const double MaxDeviation = 0.5;

    private const int Digits = 2;

    /// <summary>
    /// Reads a stored answer.
    /// </summary>
    /// <param name="answer">Text of the answer.</param>
    /// <param name="point">Relative position.</param>
    /// <param name="aspect">Aspect ratio of the picture or null if it is not stored.</param>
    public static bool TryParse(string? answer, out Point point, out double? aspect)
    {
        (point, aspect) = (default, null);

        var parts = (answer ?? "").Split(',');

        if (parts.Length < 2 || !TryParse(parts[0], out var x) || !TryParse(parts[1], out var y))
        {
            return false;
        }

        point = Limit(new Point(x, y));

        if (parts.Length > 2 && TryParse(parts[2], out var ratio) && ratio > 0)
        {
            aspect = ratio;
        }

        return true;
    }

    private static bool TryParse(string text, out double value) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && double.IsFinite(value);

    /// <summary>
    /// Creates a text of the answer.
    /// </summary>
    public static string Format(Point point, double aspect)
    {
        var limited = Limit(point);
        return string.Create(CultureInfo.InvariantCulture, $"{limited.X},{limited.Y},{Math.Round(aspect, Digits)}");
    }

    /// <summary>
    /// Formats a number for the user.
    /// </summary>
    public static string FormatNumber(double value) => value.ToString("0.##", CultureInfo.InvariantCulture).Replace(".", Loc.IsRussian ? "," : ".");

    /// <summary>
    /// Leaves the point inside the picture and rounds its coordinates.
    /// </summary>
    public static Point Limit(Point point) => new(Math.Round(Math.Clamp(point.X, 0, 1), Digits), Math.Round(Math.Clamp(point.Y, 0, 1), Digits));

    /// <summary>
    /// Limits and rounds a deviation.
    /// </summary>
    public static double LimitDeviation(double deviation) => Math.Round(Math.Clamp(deviation, 0, MaxDeviation), Digits);

    /// <summary>
    /// Gets a place of the picture inside the area. The picture keeps its proportions.
    /// </summary>
    /// <param name="area">Size of the area.</param>
    /// <param name="picture">Size of the picture.</param>
    /// <param name="zoom">Scale: 1 means that the whole picture is visible.</param>
    /// <param name="offset">Shift of the picture.</param>
    public static Rect GetPictureBounds(Size area, Size picture, double zoom = 1, Vector offset = default)
    {
        if (area.Width <= 0 || area.Height <= 0 || picture.Width <= 0 || picture.Height <= 0)
        {
            return default;
        }

        var scale = Math.Min(area.Width / picture.Width, area.Height / picture.Height) * zoom;
        var size = picture * scale;

        return new Rect(new Point((area.Width - size.Width) / 2, (area.Height - size.Height) / 2) + offset, size);
    }

    /// <summary>
    /// Limits the shift: the picture must not leave the area, and there must be no empty places while it is bigger than the area.
    /// </summary>
    public static Vector LimitOffset(Size area, Size picture, double zoom, Vector offset)
    {
        var bounds = GetPictureBounds(area, picture, zoom);

        var maxX = Math.Max(0, (bounds.Width - area.Width) / 2);
        var maxY = Math.Max(0, (bounds.Height - area.Height) / 2);

        return new Vector(Math.Clamp(offset.X, -maxX, maxX), Math.Clamp(offset.Y, -maxY, maxY));
    }

    /// <summary>
    /// Converts a position in the area to a relative position in the picture.
    /// </summary>
    public static Point ToRelative(Point position, Rect bounds) => bounds.Width <= 0 || bounds.Height <= 0
        ? default
        : Limit(new Point((position.X - bounds.X) / bounds.Width, (position.Y - bounds.Y) / bounds.Height));

    /// <summary>
    /// Converts a relative position in the picture to a position in the area.
    /// </summary>
    public static Point ToAbsolute(Point point, Rect bounds) => new(bounds.X + point.X * bounds.Width, bounds.Y + point.Y * bounds.Height);

    /// <summary>
    /// Gets a radius of the circle with accepted answers.
    /// </summary>
    public static double GetRadius(double deviation, Rect bounds) => deviation * Math.Min(bounds.Width, bounds.Height);
}
