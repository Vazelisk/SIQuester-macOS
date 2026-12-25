using Avalonia;
using Avalonia.Controls;

namespace SIQuester.Mac.Tools.Frames.Views;

/// <summary>
/// Places pictures of the same size in rows. The size is selected so that rows take the whole width.
/// </summary>
internal sealed class TilePanel : Panel
{
    private const double Gap = 6;

    /// <summary>
    /// Proportions of a picture: films of all formats look well in it.
    /// </summary>
    private const double Proportions = 16.0 / 9;

    public static readonly StyledProperty<double> MinTileWidthProperty = AvaloniaProperty.Register<TilePanel, double>(nameof(MinTileWidth), 120);

    public static readonly StyledProperty<double> MaxTileWidthProperty = AvaloniaProperty.Register<TilePanel, double>(nameof(MaxTileWidth), double.PositiveInfinity);

    public static readonly StyledProperty<bool> IsSingleRowProperty = AvaloniaProperty.Register<TilePanel, bool>(nameof(IsSingleRow));

    static TilePanel() => AffectsMeasure<TilePanel>(MinTileWidthProperty, MaxTileWidthProperty, IsSingleRowProperty);

    /// <summary>
    /// Pictures are not narrower.
    /// </summary>
    public double MinTileWidth
    {
        get => GetValue(MinTileWidthProperty);
        set => SetValue(MinTileWidthProperty, value);
    }

    /// <summary>
    /// Pictures are not wider even if there is an empty place.
    /// </summary>
    public double MaxTileWidth
    {
        get => GetValue(MaxTileWidthProperty);
        set => SetValue(MaxTileWidthProperty, value);
    }

    /// <summary>
    /// Pictures are placed in one row while they are not too narrow for it. Otherwise, there are as many columns as possible.
    /// </summary>
    public bool IsSingleRow
    {
        get => GetValue(IsSingleRowProperty);
        set => SetValue(IsSingleRowProperty, value);
    }

    private (int Columns, Size Tile) GetLayout(double width)
    {
        if (double.IsInfinity(width))
        {
            width = Children.Count * (MinTileWidth + Gap) - Gap;
        }

        var columns = Math.Max(1, (int)((width + Gap) / (MinTileWidth + Gap)));

        if (IsSingleRow)
        {
            columns = Math.Clamp(Children.Count, 1, columns);
        }

        var tileWidth = Math.Min(MaxTileWidth, Math.Floor((width + Gap) / columns - Gap));
        return (columns, new Size(tileWidth, Math.Round(tileWidth / Proportions)));
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var (columns, tile) = GetLayout(availableSize.Width);

        foreach (var child in Children)
        {
            child.Measure(tile);
        }

        var rows = (Children.Count + columns - 1) / columns;
        return new Size(columns * (tile.Width + Gap) - Gap, Math.Max(0, rows * (tile.Height + Gap) - Gap));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var (columns, tile) = GetLayout(finalSize.Width);

        foreach (var (index, child) in Children.Index())
        {
            child.Arrange(new Rect(new Point(index % columns * (tile.Width + Gap), index / columns * (tile.Height + Gap)), tile));
        }

        return finalSize;
    }
}
