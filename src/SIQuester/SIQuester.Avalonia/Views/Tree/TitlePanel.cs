using Avalonia;
using Avalonia.Controls;

namespace SIQuester.Mac.Views.Tree;

/// <summary>
/// Places controls in a line. The first one takes the space it needs and is wrapped when there is not enough of it: it never pushes the others out.
/// </summary>
/// <remarks>
/// A usual horizontal panel either gives infinite width to a text (it is cut off instead of wrapping) or stretches it to the whole line.
/// </remarks>
public sealed class TitlePanel : Panel
{
    public static readonly StyledProperty<double> SpacingProperty = StackPanel.SpacingProperty.AddOwner<TitlePanel>();

    public static readonly StyledProperty<double> LineSpacingProperty = WrapPanel.LineSpacingProperty.AddOwner<TitlePanel>();

    public static readonly StyledProperty<bool> IsStretchedProperty = AvaloniaProperty.Register<TitlePanel, bool>(nameof(IsStretched));

    public static readonly StyledProperty<double> MinLineWidthProperty = AvaloniaProperty.Register<TitlePanel, double>(nameof(MinLineWidth));

    public static readonly StyledProperty<double> OthersShareProperty = AvaloniaProperty.Register<TitlePanel, double>(nameof(OthersShare), 1);

    public static readonly StyledProperty<double> OthersMinWidthProperty = AvaloniaProperty.Register<TitlePanel, double>(nameof(OthersMinWidth));

    static TitlePanel() =>
        AffectsMeasure<TitlePanel>(SpacingProperty, LineSpacingProperty, IsStretchedProperty, MinLineWidthProperty, OthersShareProperty, OthersMinWidthProperty);

    /// <summary>
    /// Distance between controls in a line.
    /// </summary>
    public double Spacing
    {
        get => GetValue(SpacingProperty);
        set => SetValue(SpacingProperty, value);
    }

    /// <summary>
    /// Distance between controls which are placed one under another.
    /// </summary>
    public double LineSpacing
    {
        get => GetValue(LineSpacingProperty);
        set => SetValue(LineSpacingProperty, value);
    }

    /// <summary>
    /// The first control takes all free space, so the others are placed at the right edge.
    /// </summary>
    public bool IsStretched
    {
        get => GetValue(IsStretchedProperty);
        set => SetValue(IsStretchedProperty, value);
    }

    /// <summary>
    /// When the panel is narrower, controls are placed one under another.
    /// </summary>
    public double MinLineWidth
    {
        get => GetValue(MinLineWidthProperty);
        set => SetValue(MinLineWidthProperty, value);
    }

    /// <summary>
    /// Part of the line (from 0 to 1) which can be occupied by every control except the first one.
    /// </summary>
    public double OthersShare
    {
        get => GetValue(OthersShareProperty);
        set => SetValue(OthersShareProperty, value);
    }

    /// <summary>
    /// Minimum width of every control except the first one. Ignored when there is not enough space.
    /// </summary>
    public double OthersMinWidth
    {
        get => GetValue(OthersMinWidthProperty);
        set => SetValue(OthersMinWidthProperty, value);
    }

    private IEnumerable<Control> VisibleChildren => Children.Where(child => child.IsVisible);

    private bool IsColumn(double width) => width < MinLineWidth;

    private double GetWidth(Control child, double lineWidth) => Math.Max(child.DesiredSize.Width, Math.Min(OthersMinWidth, lineWidth * OthersShare));

    protected override Size MeasureOverride(Size availableSize)
    {
        var size = default(Size);

        if (IsColumn(availableSize.Width))
        {
            foreach (var child in VisibleChildren)
            {
                child.Measure(availableSize.WithHeight(double.PositiveInfinity));
                size = new Size(Math.Max(size.Width, child.DesiredSize.Width), size.Height + (size.Height > 0 ? LineSpacing : 0) + child.DesiredSize.Height);
            }

            return size;
        }

        var first = VisibleChildren.FirstOrDefault();

        foreach (var child in VisibleChildren.Skip(1))
        {
            child.Measure(new Size(availableSize.Width * OthersShare, double.PositiveInfinity));
            size = new Size(size.Width + GetWidth(child, availableSize.Width) + Spacing, Math.Max(size.Height, child.DesiredSize.Height));
        }

        if (first == null)
        {
            return size;
        }

        first.Measure(new Size(Math.Max(0, availableSize.Width - size.Width), double.PositiveInfinity));
        return new Size(size.Width + first.DesiredSize.Width, Math.Max(size.Height, first.DesiredSize.Height));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (IsColumn(finalSize.Width))
        {
            var top = 0d;

            foreach (var child in VisibleChildren)
            {
                var width = top > 0 ? Math.Max(child.DesiredSize.Width, Math.Min(OthersMinWidth, finalSize.Width)) : finalSize.Width;
                child.Arrange(new Rect(0, top, width, child.DesiredSize.Height));
                top += child.DesiredSize.Height + LineSpacing;
            }

            return finalSize;
        }

        var first = VisibleChildren.FirstOrDefault();

        if (first == null)
        {
            return finalSize;
        }

        var othersWidth = VisibleChildren.Skip(1).Sum(child => GetWidth(child, finalSize.Width) + Spacing);
        var left = Math.Max(0, IsStretched ? finalSize.Width - othersWidth : Math.Min(first.DesiredSize.Width, finalSize.Width - othersWidth));
        first.Arrange(new Rect(0, 0, left, finalSize.Height));

        foreach (var child in VisibleChildren.Skip(1))
        {
            var width = GetWidth(child, finalSize.Width);
            child.Arrange(new Rect(left + Spacing, 0, width, finalSize.Height));
            left += width + Spacing;
        }

        return finalSize;
    }
}
