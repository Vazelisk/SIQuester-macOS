using Avalonia.Controls;
using Avalonia.Media;

namespace SIQuester.Mac.Tests.Helpers;

/// <summary>
/// Calculates how well a text can be read (WCAG 2.1, 1.4.3 and 1.4.11).
/// </summary>
internal static class Contrast
{
    /// <summary>
    /// Minimum contrast of texts and of icons.
    /// </summary>
    public const double Text = 4.5, Icon = 3;

    /// <summary>
    /// Gets a contrast of a text and its background. The text can be translucent.
    /// </summary>
    public static double Get(Color text, Color background)
    {
        var (first, second) = (GetLuminance(Mix(text, background)), GetLuminance(background));
        return (Math.Max(first, second) + 0.05) / (Math.Min(first, second) + 0.05);
    }

    /// <inheritdoc cref="Get(Color, Color)" />
    public static double Get(IBrush? text, IBrush? background) => Get(((ISolidColorBrush)text!).Color, ((ISolidColorBrush)background!).Color);

    /// <summary>
    /// Gets a colour of a translucent layer drawn over the background.
    /// </summary>
    public static Color Mix(Color layer, Color background)
    {
        byte mix(byte x, byte y) => (byte)Math.Round((x * layer.A + y * (255 - layer.A)) / 255d);
        return Color.FromRgb(mix(layer.R, background.R), mix(layer.G, background.G), mix(layer.B, background.B));
    }

    /// <summary>
    /// Gets a colour of the current theme.
    /// </summary>
    public static Color GetThemeColor(this Control control, string key) =>
        control.TryFindResource(key, control.ActualThemeVariant, out var value) && value is ISolidColorBrush brush
            ? brush.Color
            : throw new InvalidOperationException($"There is no brush {key}");

    private static double GetLuminance(Color color)
    {
        static double convert(byte value) => value / 255d is var x && x <= 0.03928 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4);
        return 0.2126 * convert(color.R) + 0.7152 * convert(color.G) + 0.0722 * convert(color.B);
    }
}
