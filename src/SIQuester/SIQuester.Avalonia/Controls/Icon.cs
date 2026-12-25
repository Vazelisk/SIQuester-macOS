using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;

namespace SIQuester.Mac.Controls;

/// <summary>
/// Draws a single-color vector icon. The geometry is scaled uniformly to <see cref="IconSize" />.
/// </summary>
public sealed class Icon : Control
{
    public static readonly StyledProperty<Geometry?> DataProperty = AvaloniaProperty.Register<Icon, Geometry?>(nameof(Data));

    public static readonly StyledProperty<double> IconSizeProperty = AvaloniaProperty.Register<Icon, double>(nameof(IconSize), 18);

    public static readonly StyledProperty<double> StrokeThicknessProperty = AvaloniaProperty.Register<Icon, double>(nameof(StrokeThickness));

    /// <summary>
    /// Icon color. Inherited from the text color of the parent control.
    /// </summary>
    public static readonly StyledProperty<IBrush?> ForegroundProperty = TextElement.ForegroundProperty.AddOwner<Icon>();

    static Icon() => AffectsRender<Icon>(DataProperty, IconSizeProperty, StrokeThicknessProperty, ForegroundProperty);

    public Geometry? Data
    {
        get => GetValue(DataProperty);
        set => SetValue(DataProperty, value);
    }

    public double IconSize
    {
        get => GetValue(IconSizeProperty);
        set => SetValue(IconSizeProperty, value);
    }

    /// <summary>
    /// Thickness of the outline in the icon coordinates scaled to the screen. Zero for filled icons.
    /// </summary>
    public double StrokeThickness
    {
        get => GetValue(StrokeThicknessProperty);
        set => SetValue(StrokeThicknessProperty, value);
    }

    public IBrush? Foreground
    {
        get => GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize) => new(IconSize, IconSize);

    public override void Render(DrawingContext context)
    {
        var data = Data;

        if (data == null || data.Bounds is not { Width: > 0, Height: > 0 } bounds)
        {
            return;
        }

        var size = Math.Max(1, IconSize - StrokeThickness);
        var scale = Math.Min(size / bounds.Width, size / bounds.Height);
        var offsetX = (Bounds.Width - bounds.Width * scale) / 2 - bounds.X * scale;
        var offsetY = (Bounds.Height - bounds.Height * scale) / 2 - bounds.Y * scale;

        using (context.PushTransform(new Matrix(scale, 0, 0, scale, offsetX, offsetY)))
        {
            if (StrokeThickness > 0)
            {
                context.DrawGeometry(null, new Pen(Foreground, StrokeThickness / scale, lineCap: PenLineCap.Round), data);
            }
            else
            {
                context.DrawGeometry(Foreground, null, data);
            }
        }

    }
}
