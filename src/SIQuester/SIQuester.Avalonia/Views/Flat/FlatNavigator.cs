using Avalonia.Input;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Views.Flat;

/// <summary>
/// Finds the next node for keyboard navigation in the tiles view.
/// </summary>
internal sealed class FlatNavigator
{
    /// <summary>
    /// Horizontal position which is kept while moving up and down, so passing a short row does not change the column.
    /// </summary>
    private double? _column;

    /// <summary>
    /// Forgets the column. Must be called when the selection is changed not from the keyboard.
    /// </summary>
    public void Reset() => _column = null;

    /// <summary>
    /// Finds the next node in the given direction.
    /// </summary>
    /// <returns>Node or null when there is nothing in this direction.</returns>
    public IItemViewModel? GetNext(FlatLayout layout, IItemViewModel? current, NavigationDirection direction)
    {
        if (layout.FindClosest(current) is not { } place)
        {
            return GetEdge(layout, false);
        }

        switch (direction)
        {
            case NavigationDirection.Left:
            case NavigationDirection.Right:
                Reset();
                return GetHorizontal(layout, place.Row, place.Cell, direction == NavigationDirection.Right ? 1 : -1);

            case NavigationDirection.Up:
            case NavigationDirection.Down:
                _column ??= place.Cell.Center;
                return GetVertical(layout, place.Row, direction == NavigationDirection.Down ? 1 : -1, _column.Value);

            default:
                return null;
        }
    }

    /// <summary>
    /// Finds the node which is the given number of rows away.
    /// </summary>
    public IItemViewModel? GetPage(FlatLayout layout, IItemViewModel? current, NavigationDirection direction, int rowCount)
    {
        var result = current;

        for (var i = 0; i < rowCount && GetNext(layout, result, direction) is { } next; i++)
        {
            result = next;
        }

        return result == current ? null : result;
    }

    /// <summary>
    /// Finds the first or the last node of the current row.
    /// </summary>
    public IItemViewModel? GetRowEdge(FlatLayout layout, IItemViewModel? current, bool toEnd)
    {
        Reset();

        if (layout.FindClosest(current) is not { } place)
        {
            return GetEdge(layout, toEnd);
        }

        var nodes = layout.Rows[place.Row].Cells.Where(cell => cell.IsNode && cell.Block == place.Cell.Block);
        return (toEnd ? nodes.LastOrDefault() : nodes.FirstOrDefault())?.Node;
    }

    /// <summary>
    /// Finds the first or the last node of the package.
    /// </summary>
    public IItemViewModel? GetEdge(FlatLayout layout, bool toEnd)
    {
        Reset();
        var nodes = layout.Rows.SelectMany(row => row.Cells).Where(cell => cell.IsNode);
        return (toEnd ? nodes.LastOrDefault() : nodes.FirstOrDefault())?.Node;
    }

    /// <summary>
    /// Finds the question which follows the node or precedes it in the package. Titles and empty themes are skipped.
    /// </summary>
    public QuestionViewModel? GetQuestion(QDocument document, IItemViewModel? current, bool isNext)
    {
        Reset();
        var nodes = DocumentNodes.GetAll(document).ToList();
        var index = current == null ? 0 : nodes.IndexOf(current);
        var candidates = isNext ? nodes.Skip(index + 1) : nodes.Take(index).Reverse();
        return candidates.OfType<QuestionViewModel>().FirstOrDefault();
    }

    private static IItemViewModel? GetHorizontal(FlatLayout layout, int rowIndex, FlatCell current, int step)
    {
        var cells = layout.Rows[rowIndex].Cells.Where(cell => cell.IsNode).ToArray();
        var index = Array.IndexOf(cells, current) + step;

        if (index >= 0 && index < cells.Length)
        {
            return cells[index].Node;
        }

        for (var i = rowIndex + step; i >= 0 && i < layout.Rows.Count; i += step)
        {
            var nodes = layout.Rows[i].Cells.Where(cell => cell.IsNode);

            if ((step > 0 ? nodes.FirstOrDefault() : nodes.LastOrDefault()) is { } cell)
            {
                return cell.Node;
            }
        }

        return null;
    }

    private static IItemViewModel? GetVertical(FlatLayout layout, int rowIndex, int step, double column)
    {
        for (var i = rowIndex + step; i >= 0 && i < layout.Rows.Count; i += step)
        {
            var row = layout.Rows[i];
            var block = row.GetBlock(column);

            // A neighbour theme can have more tiles, but the selection must not jump to it
            if (row.Cells.Where(cell => cell.IsNode && cell.Block == block).MinBy(cell => Math.Abs(cell.Center - column)) is { } cell)
            {
                return cell.Node;
            }
        }

        return null;
    }
}
