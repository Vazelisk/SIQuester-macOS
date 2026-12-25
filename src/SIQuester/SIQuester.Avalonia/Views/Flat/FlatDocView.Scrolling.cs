using Avalonia;
using Avalonia.Controls.Presenters;
using SIQuester.Mac.Views.Flat;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Views;

/// <content>
/// Visible cells, scrolling, names of rounds above the tiles.
/// </content>
public sealed partial class FlatDocView
{
    /// <summary>
    /// Space between the selected cell and the edge of the visible area after scrolling.
    /// </summary>
    private const double ScrollMargin = 20;

    #region Cells

    private IEnumerable<FlatRowView> GetRowViews() =>
        rowsHost.GetRealizedContainers().Select(container => (container as ContentPresenter)?.Child).OfType<FlatRowView>();

    private FlatRowView? GetRowView(int index) => (rowsHost.ContainerFromIndex(index) as ContentPresenter)?.Child as FlatRowView;

    /// <summary>
    /// Finds the visible cell of the node.
    /// </summary>
    internal FlatCellView? FindCell(IItemViewModel node) => GetRowViews().SelectMany(row => row.Cells).FirstOrDefault(cell => cell.Cell.IsNode && cell.Node == node);

    /// <summary>
    /// Finds the created cell of the node or of its closest owner which is shown at the current scale.
    /// </summary>
    private FlatCellView? FindClosestCell(IItemViewModel? node) =>
        _context.Layout.FindClosest(node) is { } place ? GetRowView(place.Row)?.Cells.FirstOrDefault(item => item.Cell == place.Cell) : null;

    /// <summary>
    /// Does the user see the node or its closest owner which is shown at the current scale.
    /// </summary>
    internal bool IsShown(IItemViewModel? node) => FindClosestCell(node) is { } cell && new Rect(tiles.Bounds.Size).Intersects(GetArea(cell));

    private bool IsSelectionVisible() => IsShown(_document?.ActiveNode);

    /// <summary>
    /// Finds the first theme or round which is completely visible.
    /// </summary>
    private IItemViewModel? GetTopNode() => GetRowViews()
        .Select(row => (row.Row.Data.Blocks[0].Owner, GetArea(row).Top))
        .Where(row => row.Top >= -1)
        .OrderBy(row => row.Top)
        .FirstOrDefault()
        .Owner;

    #endregion

    #region Scrolling

    /// <summary>
    /// Makes the node visible.
    /// </summary>
    /// <param name="node">Node to show. Does nothing for null.</param>
    /// <param name="toTop">Place the node at the top of the visible area.</param>
    internal void ScrollToNode(IItemViewModel? node, bool toTop = false)
    {
        if (_context.Layout.FindClosest(node) is not { } place)
        {
            return;
        }

        UpdateLayout();

        if (GetRowView(place.Row) == null)
        {
            rowsHost.ScrollIntoView(place.Row);
            UpdateLayout();
        }

        if (FindClosestCell(node) is not { } cell || cell.TranslatePoint(default, scroller) is not { } position)
        {
            return;
        }

        // Titles of table rows are always visible and cover tiles, so tiles must be placed to the right of them
        var isFrozen = place.Cell.Kind is not (FlatCellKind.QuestionTile or FlatCellKind.QuestionCard);
        var left = isFrozen ? 0 : _context.Layout.FrozenWidth;

        var x = isFrozen ? 0 : GetScrollShift(position.X - left, cell.Bounds.Width, scroller.Viewport.Width - left, 8);
        var y = toTop ? position.Y - 4 : GetScrollShift(position.Y, cell.Bounds.Height, scroller.Viewport.Height, ScrollMargin);

        if (ScrollBy(new Vector(x, y)))
        {
            UpdateLayout();
        }
    }

    /// <summary>
    /// Calculates how much the area must be scrolled to show the cell completely.
    /// </summary>
    private static double GetScrollShift(double start, double size, double viewport, double margin)
    {
        margin = Math.Max(0, Math.Min(margin, (viewport - size) / 2));

        if (start < margin || size > viewport)
        {
            return start - margin;
        }

        return Math.Max(0, start + size + margin - viewport);
    }

    /// <summary>
    /// Scrolls the tiles inside their bounds.
    /// </summary>
    /// <returns>Has the position been changed.</returns>
    private bool ScrollBy(Vector shift)
    {
        var maximum = scroller.Extent - scroller.Viewport;

        var offset = new Vector(
            Math.Clamp(scroller.Offset.X + shift.X, 0, Math.Max(0, maximum.Width)),
            Math.Clamp(scroller.Offset.Y + shift.Y, 0, Math.Max(0, maximum.Height)));

        if (offset == scroller.Offset)
        {
            return false;
        }

        scroller.Offset = offset;
        return true;
    }

    private void OnScrolled()
    {
        if (_context.HorizontalOffset != scroller.Offset.X)
        {
            _context.HorizontalOffset = scroller.Offset.X;

            foreach (var row in GetRowViews())
            {
                row.SetOffset(scroller.Offset.X);
            }
        }

        UpdateRoundStrip();
        PlaceOverlays();
    }

    #endregion

    #region Rounds

    private void UpdateRoundStrip()
    {
        if (_document == null)
        {
            return;
        }

        // The height of the strip itself is not taken into account, otherwise it could appear and disappear endlessly
        var height = tilesArea.Bounds.Height + (roundStrip.IsVisible ? roundStrip.Bounds.Height : 0);
        roundStrip.IsVisible = _document.Package.Rounds.Count > 1 && scroller.Extent.Height > height + 1;

        if (roundStrip.IsVisible)
        {
            roundStrip.Update(_document.Package.Rounds);
            roundStrip.SetCurrent(GetTopRound());
        }
    }

    /// <summary>
    /// Finds the round shown at the top of the visible area.
    /// </summary>
    private RoundViewModel? GetTopRound()
    {
        const double titleHeight = 40;

        var owner = GetRowViews()
            .Select(row => (row.Row.Data.Blocks[0].Owner, GetArea(row).Top))
            .Where(row => row.Owner is not PackageViewModel && row.Top < titleHeight)
            .OrderByDescending(row => row.Top)
            .FirstOrDefault()
            .Owner;

        return owner as RoundViewModel ?? (owner as ThemeViewModel)?.OwnerRound ?? _document?.Package.Rounds.FirstOrDefault();
    }

    /// <summary>
    /// Scrolls to the round.
    /// </summary>
    private void ShowRound(RoundViewModel round, bool select)
    {
        if (select)
        {
            FocusTiles();
            Select(round);
        }

        ScrollToNode(round, true);
        roundStrip.SetCurrent(round);
    }

    #endregion
}
