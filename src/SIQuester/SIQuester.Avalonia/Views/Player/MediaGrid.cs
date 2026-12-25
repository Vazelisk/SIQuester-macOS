using Avalonia;
using Avalonia.Controls;

namespace SIQuester.Mac.Views.Player;

/// <summary>
/// Places pictures of one question part in rows of equal cells.
/// </summary>
internal sealed class MediaGrid : Panel
{
    private const double Gap = 7;

    protected override Size MeasureOverride(Size availableSize)
    {
        var cell = GetCell(availableSize);

        foreach (var child in Children)
        {
            child.Measure(cell);
        }

        return new Size(
            double.IsFinite(availableSize.Width) ? availableSize.Width : Children.Sum(child => child.DesiredSize.Width),
            double.IsFinite(availableSize.Height) ? availableSize.Height : Children.Select(child => child.DesiredSize.Height).DefaultIfEmpty().Max());
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var cell = GetCell(finalSize);
        var columns = GetColumnCount();

        for (var i = 0; i < Children.Count; i++)
        {
            Children[i].Arrange(new Rect(new Point(i % columns * (cell.Width + Gap), i / columns * (cell.Height + Gap)), cell));
        }

        return finalSize;
    }

    private int GetColumnCount()
    {
        var count = Math.Max(1, Children.Count);
        var rows = QuestionTableState.GetRowCount(count);
        return (count + rows - 1) / rows;
    }

    private Size GetCell(Size size)
    {
        var columns = GetColumnCount();
        var rows = Math.Max(1, (Children.Count + columns - 1) / columns);
        return new Size(Math.Max(0, (size.Width - Gap * (columns - 1)) / columns), Math.Max(0, (size.Height - Gap * (rows - 1)) / rows));
    }
}
