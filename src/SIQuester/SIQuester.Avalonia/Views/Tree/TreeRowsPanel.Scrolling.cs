using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using SIQuester.Mac.Helpers;

namespace SIQuester.Mac.Views.Tree;

/// <summary>
/// Defines how a row is scrolled into view.
/// </summary>
internal enum RowPlacement
{
    /// <summary>
    /// Scroll as little as possible.
    /// </summary>
    Nearest,

    /// <summary>
    /// When the row is not visible, show it together with a part of the previous rows.
    /// </summary>
    WithContext
}

/// <summary>
/// Scrolling: the panel informs the scroll viewer about its size and position itself.
/// </summary>
internal sealed partial class TreeRowsPanel : ILogicalScrollable
{
    /// <summary>
    /// Pixels per wheel step. The same value is used by standard scrolling, so touchpad movements are followed exactly.
    /// </summary>
    private const double WheelStep = 50;

    private Size _extent;
    private double _offset;
    private (TreeRow Row, RowPlacement Placement)? _scrollRequest;
    private bool _isNotifying;

    public event EventHandler? ScrollInvalidated;

    bool ILogicalScrollable.CanHorizontallyScroll { get; set; }

    bool ILogicalScrollable.CanVerticallyScroll { get; set; } = true;

    bool IScrollable.CanHorizontallyScroll => false;

    bool IScrollable.CanVerticallyScroll => true;

    bool ILogicalScrollable.IsLogicalScrollEnabled => true;

    Size ILogicalScrollable.ScrollSize => new(WheelStep, WheelStep);

    Size ILogicalScrollable.PageScrollSize => new(0, PageSize);

    /// <summary>
    /// A part of the previous page stays visible.
    /// </summary>
    private double PageSize => Math.Max(WheelStep, _viewport.Height - WheelStep);

    public Size Extent => _extent;

    public Size Viewport => _viewport;

    public Vector Offset
    {
        get => new(0, _offset);
        set
        {
            var offset = Math.Clamp(value.Y, 0, Math.Max(0, _extent.Height - _viewport.Height));

            if (_isNotifying || _rows is not { Count: > 0 } rows || Math.Abs(offset - _offset) < 0.01)
            {
                return;
            }

            // The user scrolls: the row at the new position becomes the anchor
            _scrollRequest = null;
            _offset = offset;
            _anchor = _heights.GetRowAt(rows, offset);
            _anchorTop = GetTop(_anchor) - offset;
            _isAnchorFixed = true;
            InvalidateMeasure();
            NotifyScrollViewer();
        }
    }

    public void RaiseScrollInvalidated(EventArgs e) => ScrollInvalidated?.Invoke(this, e);

    public Control? GetControlInDirection(NavigationDirection direction, Control? from) => null;

    /// <summary>
    /// Shows a part of a row: called when an editor gets the focus or its caret moves.
    /// </summary>
    public bool BringIntoView(Control target, Rect targetRect)
    {
        if (target.FindAncestor<TreeRowView>() is not { Row: { } row } view || GetView(row) != view || target.TransformToVisual(this) is not { } transform)
        {
            return false;
        }

        var rect = targetRect.TransformToAABB(transform);
        var shift = 0d;

        if (rect.Top < ScrollMargin || rect.Height > _viewport.Height)
        {
            shift = rect.Top - ScrollMargin;
        }
        else if (rect.Bottom > _viewport.Height - ScrollMargin)
        {
            shift = rect.Bottom - _viewport.Height + ScrollMargin;
        }

        if (Math.Abs(shift) < 0.5)
        {
            return false;
        }

        var offset = _offset;
        Offset = new Vector(0, _offset + shift);
        return _offset != offset;
    }

    /// <summary>
    /// Scrolls to the row. Works before the first layout too.
    /// </summary>
    public void ScrollIntoView(TreeRow row, RowPlacement placement = RowPlacement.Nearest)
    {
        _scrollRequest = (row, placement);
        InvalidateMeasure();
    }

    /// <summary>
    /// Gets the row which is a page below or above the given one.
    /// </summary>
    public TreeRow GetRowOnNextPage(TreeRow row, bool isDown)
    {
        var direction = isDown ? 1 : -1;
        var target = _heights.GetRowAt(_rows!, GetTop(row) + direction * PageSize);
        return target != row ? target : _rows![Math.Clamp(row.Index + direction, 0, _rows.Count - 1)];
    }

    /// <summary>
    /// Passes the scroll position to the scroll viewer.
    /// </summary>
    private void NotifyScrollViewer()
    {
        // The viewer gets the new size first and corrects its old position, which must not be taken for scrolling by the user
        _isNotifying = true;

        try
        {
            RaiseScrollInvalidated(EventArgs.Empty);
        }
        finally
        {
            _isNotifying = false;
        }
    }

    private void UpdateScrollInfo(Size viewport, double height, double offset)
    {
        var extent = new Size(viewport.Width, height);

        if (_viewport == viewport && _extent == extent && Math.Abs(_offset - offset) < 0.01)
        {
            return;
        }

        _viewport = viewport;
        _extent = extent;
        _offset = offset;
        NotifyScrollViewer();
    }
}
