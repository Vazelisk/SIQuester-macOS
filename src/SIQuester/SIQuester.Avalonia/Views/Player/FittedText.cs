using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;

namespace SIQuester.Mac.Views.Player;

/// <summary>
/// Shows a text with the largest font which fits the control. The text is wrapped and centered.
/// </summary>
internal sealed class FittedText : Control
{
    private const double MinimumFontSize = 8;

    public static readonly StyledProperty<string?> TextProperty = TextBlock.TextProperty.AddOwner<FittedText>();

    public static readonly StyledProperty<double> MaxFontSizeProperty = AvaloniaProperty.Register<FittedText, double>(nameof(MaxFontSize), 72);

    public static readonly StyledProperty<IBrush?> ForegroundProperty = TextElement.ForegroundProperty.AddOwner<FittedText>();

    public static readonly StyledProperty<FontFamily> FontFamilyProperty = TextElement.FontFamilyProperty.AddOwner<FittedText>();

    public static readonly StyledProperty<FontWeight> FontWeightProperty = TextElement.FontWeightProperty.AddOwner<FittedText>();

    static FittedText() => AffectsRender<FittedText>(TextProperty, MaxFontSizeProperty, ForegroundProperty, FontFamilyProperty, FontWeightProperty);

    public string? Text
    {
        get => GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public double MaxFontSize
    {
        get => GetValue(MaxFontSizeProperty);
        set => SetValue(MaxFontSizeProperty, value);
    }

    public IBrush? Foreground
    {
        get => GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    public FontFamily FontFamily
    {
        get => GetValue(FontFamilyProperty);
        set => SetValue(FontFamilyProperty, value);
    }

    public FontWeight FontWeight
    {
        get => GetValue(FontWeightProperty);
        set => SetValue(FontWeightProperty, value);
    }

    /// <summary>
    /// Finds the largest font size with which the text fits the area.
    /// </summary>
    internal double GetFontSize(Size area)
    {
        var (low, high) = (MinimumFontSize, Math.Max(MinimumFontSize, MaxFontSize));

        if (Fits(high, area))
        {
            return high;
        }

        while (high - low > 0.5)
        {
            var middle = (low + high) / 2;
            (low, high) = Fits(middle, area) ? (middle, high) : (low, middle);
        }

        return low;
    }

    private bool Fits(double fontSize, Size area)
    {
        // Words must not be broken when it is possible to use a smaller font
        using var layout = CreateLayout(fontSize, area.Width, TextWrapping.WrapWithOverflow);
        return layout.Height <= area.Height && layout.Width <= area.Width;
    }

    private TextLayout CreateLayout(double fontSize, double width, TextWrapping wrapping) =>
        new(Text, new Typeface(FontFamily, FontStyle.Normal, FontWeight), fontSize, Foreground, TextAlignment.Center, wrapping, maxWidth: width);

    public override void Render(DrawingContext context)
    {
        var area = Bounds.Size;

        if (string.IsNullOrWhiteSpace(Text) || area.Width < 1 || area.Height < 1)
        {
            return;
        }

        using var layout = CreateLayout(GetFontSize(area), area.Width, TextWrapping.Wrap);

        using (context.PushClip(new Rect(area)))
        {
            layout.Draw(context, new Point(0, Math.Max(0, (area.Height - layout.Height) / 2)));
        }
    }
}
