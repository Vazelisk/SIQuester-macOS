using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;

namespace SIQuester.Mac.Views.Tree;

/// <summary>
/// Shows only those rows of the tree which are inside the viewport.
/// </summary>
/// <remarks>
/// <para>Rows have very different heights (from a line of text to a dozen of pictures), and the height is known only after the row has been shown.
/// So the scroll position is stored as a position of an anchor row: when heights of other rows become known or change, the visible content does not jump.</para>
/// <para>A row with the keyboard focus is kept alive outside of the viewport: the text being typed there is not lost.</para>
/// </remarks>
internal sealed partial class TreeRowsPanel : Panel
{
    /// <summary>
    /// Size of the area above and below the viewport where rows are prepared in advance. Keyboard navigation needs at least one row there.
    /// </summary>
    private const double Overscan = 160;

    /// <summary>
    /// Free space left between the row and the edge of the viewport after scrolling.
    /// </summary>
    private const double ScrollMargin = 4;

    private readonly Dictionary<TreeRow, TreeRowView> _views = [];
    private readonly List<TreeRowView> _recycled = [];
    private readonly TreeRowHeights _heights = new();

    private TreeRowList? _rows;
    private Size _viewport;
    private TreeRow? _anchor;
    private double _anchorTop;
    private bool _isAnchorFixed;
    private int _first;
    private double _firstTop;

    /// <summary>
    /// Creates a control for a row.
    /// </summary>
    public required Func<TreeRow, TreeRowView> ViewFactory { get; init; }

    /// <summary>
    /// Raised when a control starts to show another row.
    /// </summary>
    public event Action<TreeRowView>? ViewShown;

    /// <summary>
    /// Rows to show.
    /// </summary>
    public TreeRowList? Rows
    {
        get => _rows;
        set
        {
            if (_rows == value)
            {
                return;
            }

            if (_rows != null)
            {
                _rows.Changed -= Rows_Changed;
            }

            _rows = value;

            if (_rows != null)
            {
                _rows.Changed += Rows_Changed;
            }

            Reset();
        }
    }

    /// <summary>
    /// Controls created for visible rows.
    /// </summary>
    public IEnumerable<TreeRowView> RealizedViews => _views.Values;

    /// <summary>
    /// Gets the control of the row if it exists at the moment.
    /// </summary>
    public TreeRowView? GetView(TreeRow? row) => row == null ? null : _views.GetValueOrDefault(row);

    #region Positions

    private double GetTop(TreeRow row) => _heights.GetTop(_rows!, row);

    /// <summary>
    /// Gets the row at the vertical position inside the panel. Null when it is below the last row.
    /// </summary>
    public TreeRow? GetRowAtPoint(double y) =>
        _views.Values.FirstOrDefault(view => y >= view.Bounds.Top && y < view.Bounds.Bottom)?.Row;

    /// <summary>
    /// Gets the area of the row in the panel coordinates.
    /// </summary>
    public Rect GetBounds(TreeRow row) => new(0, GetTop(row) - _offset, Bounds.Width, _heights.Get(row));

    /// <summary>
    /// Gets the area of the row and all its visible descendants in the panel coordinates. It can be partially outside of the viewport.
    /// </summary>
    public Rect GetSubtreeBounds(TreeRow row)
    {
        var bounds = GetBounds(row);
        var end = _rows!.GetEnd(row);

        for (var i = row.Index + 1; i < end; i++)
        {
            bounds = bounds.WithHeight(bounds.Height + _heights.Get(_rows[i]));
        }

        return bounds;
    }

    #endregion

    #region Rows

    private void Reset()
    {
        foreach (var view in _views.Values.ToArray())
        {
            Recycle(view);
        }

        _views.Clear();
        _anchor = null;
        _anchorTop = 0;
        _isAnchorFixed = true;
        _scrollRequest = null;
        _first = 0;
        _firstTop = 0;
        InvalidateMeasure();
    }

    private void Rows_Changed(TreeRowsChange change)
    {
        FixAnchor();

        if (_anchor is { Index: < 0 } && _rows is { Count: > 0 } rows)
        {
            // The anchor has been hidden or removed. Rows above it stay in their places
            foreach (var row in change.Removed.TakeWhile(row => row != _anchor))
            {
                _anchorTop -= _heights.Get(row);
            }

            _anchor = rows[Math.Clamp(change.Index - 1, 0, rows.Count - 1)];
            _anchorTop -= _heights.Get(_anchor);
        }

        foreach (var row in change.Removed)
        {
            if (_scrollRequest?.Row == row)
            {
                _scrollRequest = null;
            }

            if (_views.Remove(row, out var view))
            {
                Recycle(view);
            }
        }

        InvalidateMeasure();
    }

    /// <summary>
    /// Creates a control for the row or takes a free one.
    /// </summary>
    private TreeRowView Realize(TreeRow row)
    {
        if (_views.TryGetValue(row, out var view))
        {
            return view;
        }

        var index = _recycled.FindIndex(item => item.CanShow(row.Node));

        if (index > -1)
        {
            view = _recycled[index];
            _recycled.RemoveAt(index);
            view.Row = row;
            view.IsVisible = true;
        }
        else
        {
            view = ViewFactory(row);
            view.Row = row;
            Children.Add(view);
        }

        _views[row] = view;
        ViewShown?.Invoke(view);
        return view;
    }

    /// <summary>
    /// Hides the control. It stays among children: attaching controls to the tree again is slow.
    /// </summary>
    private void Recycle(TreeRowView view)
    {
        view.IsVisible = false;
        view.Row = null;
        _recycled.Add(view);
    }

    #endregion

    #region Layout

    protected override Size MeasureOverride(Size availableSize)
    {
        // The size is limited by the scroll viewer
        var viewport = new Size(
            double.IsInfinity(availableSize.Width) ? 800 : availableSize.Width,
            double.IsInfinity(availableSize.Height) ? 600 : availableSize.Height);

        if (_rows is not { Count: > 0 } rows || viewport.Width <= 0 || viewport.Height <= 0)
        {
            UpdateScrollInfo(viewport, 0, 0);
            return default;
        }

        var visible = new HashSet<TreeRowView>();
        var anchor = GetLayoutAnchor(rows, viewport, visible);
        ReleaseFarRows(anchor, viewport.Height, visible);

        var first = anchor.Index;
        var last = first - 1;
        var top = _anchorTop;
        var bottom = top;

        while (true)
        {
            while (last < rows.Count - 1 && bottom < viewport.Height + Overscan)
            {
                bottom += MeasureRow(rows[++last], viewport.Width, visible);
            }

            if (last == rows.Count - 1 && bottom < viewport.Height)
            {
                // There must be no empty space at the bottom while there is something to show above
                top += viewport.Height - bottom;
                bottom = viewport.Height;
            }

            while (first > 0 && top > -Overscan)
            {
                top -= MeasureRow(rows[--first], viewport.Width, visible);
            }

            if (first > 0 || top <= 0)
            {
                break;
            }

            bottom -= top;
            top = 0;

            if (last == rows.Count - 1 || bottom >= viewport.Height + Overscan)
            {
                break;
            }
        }

        ReleaseRows(visible, viewport.Width);
        ArrangeChildren();

        _first = first;
        _firstTop = top;
        UpdateAnchor(rows, last, viewport.Height);

        UpdateScrollInfo(viewport, _heights.GetTotal(rows), Math.Max(0, GetTop(rows[first]) - top));
        return viewport;
    }

    /// <summary>
    /// Selects the row that must not move during the next layout: the user looks at the focused row or, when the tree is not focused, at the active one.
    /// </summary>
    private void FixAnchor()
    {
        if (_isAnchorFixed)
        {
            return;
        }

        _isAnchorFixed = true;

        var view = _views.Values.FirstOrDefault(view => view.IsKeyboardFocusWithin && IsInViewport(view))
            ?? _views.Values.FirstOrDefault(view => view.IsActive && IsInViewport(view));

        if (view != null)
        {
            _anchor = view.Row;
            _anchorTop = view.Bounds.Top;
        }
    }

    /// <summary>
    /// Is any part of the row visible to the user.
    /// </summary>
    public bool IsInViewport(TreeRowView view) => view.Bounds.Bottom > 0 && view.Bounds.Top < _viewport.Height;

    /// <summary>
    /// The row must not move during the next change of the list: it is under the pointer.
    /// </summary>
    public void KeepInPlace(TreeRow row)
    {
        if (GetView(row) is { } view)
        {
            _anchor = row;
            _anchorTop = view.Bounds.Top;
            _isAnchorFixed = true;
        }
    }

    /// <summary>
    /// Finds the row which defines the scroll position, fulfilling a request to show a row.
    /// </summary>
    private TreeRow GetLayoutAnchor(TreeRowList rows, Size viewport, HashSet<TreeRowView> visible)
    {
        FixAnchor();

        if (_anchor is not { Index: >= 0 })
        {
            _anchor = rows[0];
            _anchorTop = 0;
        }

        if (_scrollRequest is not { Row: { Index: >= 0 } row, Placement: var placement })
        {
            _scrollRequest = null;
            return _anchor;
        }

        _scrollRequest = null;

        var height = MeasureRow(row, viewport.Width, visible);
        var top = GetTop(row) - GetTop(_anchor) + _anchorTop;
        var isAbove = top < 0;

        if (!isAbove && top + height <= viewport.Height)
        {
            return _anchor; // The row is completely visible
        }

        _anchor = row;

        _anchorTop = height + 2 * ScrollMargin > viewport.Height
            ? ScrollMargin
            : placement == RowPlacement.WithContext
                ? Math.Clamp(viewport.Height / 4, ScrollMargin, viewport.Height - height - ScrollMargin)
                : isAbove ? ScrollMargin : viewport.Height - height - ScrollMargin;

        return row;
    }

    private double MeasureRow(TreeRow row, double width, HashSet<TreeRowView> visible)
    {
        var view = Realize(row);
        visible.Add(view);
        view.Measure(new Size(width, double.PositiveInfinity));
        _heights.Set(row, view.DesiredSize.Height);
        return row.Height;
    }

    /// <summary>
    /// Releases controls of the rows that are certainly outside of the viewport after a long jump, so they can be used for new rows at once.
    /// </summary>
    private void ReleaseFarRows(TreeRow anchor, double viewportHeight, HashSet<TreeRowView> visible)
    {
        var shift = _anchorTop - GetTop(anchor);

        foreach (var view in _views.Values.ToArray())
        {
            var top = GetTop(view.Row!) + shift;

            if ((top > viewportHeight + Overscan || top + _heights.Get(view.Row!) < -Overscan) && !visible.Contains(view) && !view.IsKeyboardFocusWithin)
            {
                _views.Remove(view.Row!);
                Recycle(view);
            }
        }
    }

    /// <summary>
    /// Releases controls of the rows that have left the viewport.
    /// </summary>
    private void ReleaseRows(HashSet<TreeRowView> visible, double width)
    {
        foreach (var view in _views.Values.ToArray())
        {
            if (visible.Contains(view))
            {
                continue;
            }

            if (view.IsKeyboardFocusWithin)
            {
                MeasureRow(view.Row!, width, visible);
                continue;
            }

            _views.Remove(view.Row!);
            Recycle(view);
        }
    }

    /// <summary>
    /// Puts controls in the order of rows: the Tab key follows the order of children.
    /// </summary>
    private void ArrangeChildren()
    {
        var position = 0;

        foreach (var view in _views.Values.OrderBy(view => view.Row!.Index))
        {
            var index = Children.IndexOf(view);

            if (index != position)
            {
                Children.Move(index, position);
            }

            position++;
        }
    }

    /// <summary>
    /// By default the first completely visible row keeps its place.
    /// </summary>
    private void UpdateAnchor(TreeRowList rows, int last, double viewportHeight)
    {
        _anchor = rows[_first];
        _anchorTop = _firstTop;

        for (var i = _first; i < last && _anchorTop < 0 && _anchorTop + rows[i].Height < viewportHeight; i++)
        {
            _anchorTop += rows[i].Height;
            _anchor = rows[i + 1];
        }
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        _isAnchorFixed = false;

        if (_rows == null)
        {
            return finalSize;
        }

        var firstPosition = _first < _rows.Count ? GetTop(_rows[_first]) : 0;

        foreach (var view in _views.Values)
        {
            if (view.Row is { Index: >= 0 } row)
            {
                view.Arrange(new Rect(0, _firstTop + GetTop(row) - firstPosition, finalSize.Width, view.DesiredSize.Height));
            }
        }

        return finalSize;
    }

    #endregion
}
