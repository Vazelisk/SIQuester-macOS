using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;

namespace SIQuester.Mac.Views.Tree;

/// <summary>
/// Places form fields in two columns, or in one column when there is not enough space.
/// </summary>
public sealed class FieldsPanel : Panel
{
    public static readonly StyledProperty<double> MinColumnWidthProperty = AvaloniaProperty.Register<FieldsPanel, double>(nameof(MinColumnWidth), 320);

    public static readonly StyledProperty<double> MaxColumnWidthProperty = AvaloniaProperty.Register<FieldsPanel, double>(nameof(MaxColumnWidth), 480);

    public static readonly StyledProperty<double> SpacingProperty = StackPanel.SpacingProperty.AddOwner<FieldsPanel>();

    /// <summary>
    /// Font size for which the widths of columns are set.
    /// </summary>
    private const double BaseFontSize = 15;

    static FieldsPanel() => AffectsMeasure<FieldsPanel>(MinColumnWidthProperty, MaxColumnWidthProperty, SpacingProperty, TextElement.FontSizeProperty);

    /// <summary>
    /// Minimum width of a column.
    /// </summary>
    public double MinColumnWidth
    {
        get => GetValue(MinColumnWidthProperty);
        set => SetValue(MinColumnWidthProperty, value);
    }

    /// <summary>
    /// Maximum width of a column: fields must stay close to their captions in a wide window.
    /// </summary>
    public double MaxColumnWidth
    {
        get => GetValue(MaxColumnWidthProperty);
        set => SetValue(MaxColumnWidthProperty, value);
    }

    /// <summary>
    /// Distance between columns.
    /// </summary>
    public double Spacing
    {
        get => GetValue(SpacingProperty);
        set => SetValue(SpacingProperty, value);
    }

    private (int Columns, double Width) GetColumns(double width)
    {
        // Large texts need wider columns, otherwise dates and words are broken in the middle
        var scale = Math.Max(1, TextElement.GetFontSize(this) / BaseFontSize);
        var columns = width >= 2 * MinColumnWidth * scale + Spacing ? 2 : 1;
        return (columns, Math.Min(MaxColumnWidth * scale, (width - (columns - 1) * Spacing) / columns));
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var (columns, columnWidth) = GetColumns(availableSize.Width);

        foreach (var child in Children)
        {
            child.Measure(new Size(columnWidth, double.PositiveInfinity));
        }

        return new Size(columns * columnWidth + (columns - 1) * Spacing, Children.Chunk(columns).Sum(line => line.Max(child => child.DesiredSize.Height)));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var (columns, columnWidth) = GetColumns(finalSize.Width);
        var top = 0d;

        foreach (var line in Children.Chunk(columns))
        {
            var height = line.Max(child => child.DesiredSize.Height);

            for (var i = 0; i < line.Length; i++)
            {
                line[i].Arrange(new Rect(i * (columnWidth + Spacing), top, columnWidth, height));
            }

            top += height;
        }

        return finalSize;
    }
}
