using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace SIQuester.Mac.Views.Editors;

/// <summary>
/// Draws frames around content items which are played together, so every group is visible at a glance.
/// </summary>
/// <remarks>
/// A frame follows the outline of its items even when they take several rows.
/// </remarks>
internal sealed class JoinFrames : Control
{
    private const double CornerRadius = 6;

    /// <summary>
    /// Distance between an item and the frame. Also closes gaps between neighbours, so a group becomes a single shape.
    /// </summary>
    public const double Inflation = 4;

    public static readonly StyledProperty<IBrush?> StrokeProperty = AvaloniaProperty.Register<JoinFrames, IBrush?>(nameof(Stroke));

    private Rect[][] _groups = [];

    static JoinFrames() => AffectsRender<JoinFrames>(StrokeProperty);

    /// <summary>
    /// Frame colour.
    /// </summary>
    public IBrush? Stroke
    {
        get => GetValue(StrokeProperty);
        set => SetValue(StrokeProperty, value);
    }

    /// <summary>
    /// Bounds of items for every group.
    /// </summary>
    public IReadOnlyList<Rect[]> Groups => _groups;

    public JoinFrames()
    {
        IsHitTestVisible = false;
        this.WithResource(StrokeProperty, "AccentBrush");
    }

    public void SetGroups(Rect[][] groups)
    {
        if (groups.Length != _groups.Length || groups.Where((group, index) => !group.SequenceEqual(_groups[index])).Any())
        {
            _groups = groups;
            InvalidateVisual();
        }
    }

    public override void Render(DrawingContext context)
    {
        if (Stroke is not { } stroke)
        {
            return;
        }

        var pen = new Pen(stroke, 1.5, new DashStyle([4 / 1.5, 2 / 1.5], 0));

        foreach (var group in _groups)
        {
            var outline = CreateOutline(group);

            using (context.PushOpacity(0.08))
            {
                context.DrawGeometry(stroke, null, outline);
            }

            context.DrawGeometry(null, pen, outline);
        }
    }

    private static Geometry CreateOutline(Rect[] group)
    {
        Geometry? outline = null;

        foreach (var bounds in group)
        {
            var piece = new RectangleGeometry(bounds.Inflate(Inflation), CornerRadius, CornerRadius);
            outline = outline == null ? piece : new CombinedGeometry(GeometryCombineMode.Union, outline, piece);
        }

        return outline!;
    }
}
