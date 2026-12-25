using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace SIQuester.Mac.Views.Editors;

/// <summary>
/// Places content items one after another and wraps them like words of a text. Draws frames around items which are played together.
/// </summary>
/// <remarks>
/// Frames of a timeline have the same size, which depends on the free space. Rows are filled evenly:
/// six pictures take one row in a wide window and two rows by three pictures in a narrow one, but never five pictures and one more.
/// </remarks>
internal sealed class ContentPanel : Panel
{
    /// <summary>
    /// Distance between items. There must be enough place for frames.
    /// </summary>
    private const double Gap = 2 * JoinFrames.Inflation;

    /// <summary>
    /// Frames are not made smaller than this part of the maximum width.
    /// </summary>
    private const double MinFrameScale = 0.56;

    private const double MarkThickness = 3;

    private readonly List<Row> _rows = [];

    /// <summary>
    /// Width of every item and of the footer.
    /// </summary>
    private readonly List<double> _widths = [];

    private JoinFrames? _frames;
    private Border? _mark;
    private Rect _markBounds;

    private readonly record struct Row(int Start, int End, double Top, double Height);

    /// <summary>
    /// Shown items.
    /// </summary>
    public IReadOnlyList<ContentItemView> Items { get; private set; } = [];

    /// <summary>
    /// Control placed after the last item.
    /// </summary>
    public Control? Footer { get; private set; }

    /// <summary>
    /// Maximum width of a timeline frame.
    /// </summary>
    public double MaxFrameWidth { get; set; } = 200;

    /// <summary>
    /// Frames around joined items or null if there are no such items.
    /// </summary>
    public JoinFrames? Frames => _frames is { IsVisible: true } ? _frames : null;

    public ContentPanel()
    {
        // Empty places must receive pointer events: items can be dropped there
        Background = Brushes.Transparent;
    }

    /// <summary>
    /// Changes shown items. Items which have been already shown keep their state.
    /// </summary>
    public void SetItems(IReadOnlyList<ContentItemView> items, Control? footer)
    {
        Items = items;
        Footer = footer;

        var children = new List<Control>(items.Count + 3);
        var hasFrames = items.SkipLast(1).Any(item => item.IsJoined);

        if (hasFrames)
        {
            children.Add(_frames ??= new JoinFrames());
        }
        else
        {
            _frames = null;
        }

        children.AddRange(items);

        if (footer != null)
        {
            children.Add(footer);
        }

        if (_mark != null)
        {
            children.Add(_mark);
        }

        // Parent controls cut everything that is outside of their bounds
        Margin = new Thickness(hasFrames ? JoinFrames.Inflation : 0);

        EditorUi.SetChildren(this, children);
        InvalidateMeasure();
    }

    #region Layout

    protected override Size MeasureOverride(Size availableSize)
    {
        _rows.Clear();
        _widths.Clear();

        var builder = new RowBuilder(_rows, _widths, availableSize.Width);

        Footer?.Measure(Size.Infinity);
        var footerWidth = Footer == null ? 0 : Footer.DesiredSize.Width;

        for (var i = 0; i < Items.Count;)
        {
            var frameCount = Items.Skip(i).TakeWhile(item => item.IsFrame).Count();

            // The last items leave a place for the footer, otherwise it would take a separate row
            var width = i + Math.Max(1, frameCount) == Items.Count && Footer != null ? Math.Max(0, availableSize.Width - footerWidth - Gap) : availableSize.Width;

            if (frameCount > 0)
            {
                PlaceFrames(builder, i, frameCount, width);
                i += frameCount;
                continue;
            }

            var item = Items[i++];

            item.Measure(new Size(width, double.PositiveInfinity));
            builder.Add(Math.Max(item.DesiredSize.Width, Math.Min(item.PreferredWidth, width)), item.DesiredSize.Height);
        }

        if (Footer != null)
        {
            builder.Add(footerWidth, Footer.DesiredSize.Height);
        }

        builder.Finish();
        _frames?.Measure(availableSize);
        _mark?.Measure(availableSize);

        return new Size(builder.Width, _rows[^1].Top + _rows[^1].Height);
    }

    /// <summary>
    /// Places frames which follow each other.
    /// </summary>
    /// <param name="builder">Builder of rows.</param>
    /// <param name="start">Index of the first frame.</param>
    /// <param name="count">Number of frames.</param>
    /// <param name="rowWidth">Maximum width of frames in a row.</param>
    private void PlaceFrames(RowBuilder builder, int start, int count, double rowWidth)
    {
        var width = MaxFrameWidth;
        var columns = count;

        if (builder.Position + count * MaxFrameWidth + (count - 1) * Gap > rowWidth)
        {
            // Frames which do not fit the rest of the row take full rows
            builder.EndRow();
            (columns, width) = GetFrameLayout(count, rowWidth);
        }

        for (var i = 0; i < count; i++)
        {
            if (i > 0 && i % columns == 0)
            {
                builder.EndRow();
            }

            var frame = Items[start + i];
            frame.Measure(new Size(width, double.PositiveInfinity));
            builder.Add(width, frame.DesiredSize.Height);
        }
    }

    /// <summary>
    /// Selects a number of frames in a row and their width. All rows except of the last one are equal, the last one is filled as much as possible.
    /// </summary>
    /// <param name="count">Number of frames.</param>
    /// <param name="availableWidth">Width of a row.</param>
    private (int columns, double width) GetFrameLayout(int count, double availableWidth)
    {
        for (var rows = 1; ; rows++)
        {
            var columns = (count + rows - 1) / rows;
            var width = Math.Floor((availableWidth - (columns - 1) * Gap) / columns);

            if (width >= MaxFrameWidth * MinFrameScale || columns == 1)
            {
                return (columns, Math.Clamp(width, 0, MaxFrameWidth));
            }
        }
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        foreach (var row in _rows)
        {
            var x = 0.0;

            for (var i = row.Start; i < row.End; i++)
            {
                // Items of a row have the same height: a text near a picture looks like its part
                var child = i < Items.Count ? Items[i] : Footer!;
                child.Arrange(new Rect(x, row.Top, Math.Min(_widths[i], finalSize.Width), row.Height));
                x += _widths[i] + Gap;
            }
        }

        if (_frames != null)
        {
            _frames.Arrange(new Rect(finalSize));
            _frames.SetGroups(GetGroups());
        }

        _mark?.Arrange(_markBounds);
        return finalSize;
    }

    /// <summary>
    /// Gets bounds of items which are played together. The flag of the last item means nothing.
    /// </summary>
    private Rect[][] GetGroups()
    {
        var groups = new List<Rect[]>();
        var group = new List<Rect>();

        for (var i = 0; i < Items.Count; i++)
        {
            group.Add(Items[i].Bounds);

            if (!Items[i].IsJoined || i == Items.Count - 1)
            {
                if (group.Count > 1)
                {
                    groups.Add([.. group]);
                }

                group.Clear();
            }
        }

        return [.. groups];
    }

    /// <summary>
    /// Distributes items between rows.
    /// </summary>
    /// <param name="rows">Filled rows.</param>
    /// <param name="widths">Widths of placed items.</param>
    /// <param name="availableWidth">Maximum width of a row.</param>
    private sealed class RowBuilder(List<Row> rows, List<double> widths, double availableWidth)
    {
        private int _start;
        private double _top;
        private double _height;

        /// <summary>
        /// Width of the widest row.
        /// </summary>
        public double Width { get; private set; }

        /// <summary>
        /// Place for the next item in the current row.
        /// </summary>
        public double Position { get; private set; }

        public void Add(double width, double height)
        {
            if (Position > 0 && Position + width > availableWidth)
            {
                EndRow();
            }

            widths.Add(width);
            Width = Math.Max(Width, Math.Min(Position + width, availableWidth));
            Position += width + Gap;
            _height = Math.Max(_height, height);
        }

        /// <summary>
        /// Next items are placed in a new row.
        /// </summary>
        public void EndRow()
        {
            if (_start == widths.Count)
            {
                return;
            }

            rows.Add(new Row(_start, widths.Count, _top, _height));
            _top += _height + Gap;
            (_start, Position, _height) = (widths.Count, 0, 0);
        }

        /// <summary>
        /// Ends the last row. There is always at least one row.
        /// </summary>
        public void Finish()
        {
            EndRow();

            if (rows.Count == 0)
            {
                rows.Add(default);
            }
        }
    }

    #endregion

    #region Drop marks

    /// <summary>
    /// Gets a position in the list for an item dropped at the point.
    /// </summary>
    public int GetInsertIndex(Point point)
    {
        if (Items.Count == 0)
        {
            return 0;
        }

        var row = _rows.FirstOrDefault(item => point.Y < item.Top + item.Height + Gap / 2, _rows[^1]);
        var end = Math.Min(row.End, Items.Count);

        for (var i = row.Start; i < end; i++)
        {
            if (point.X < Items[i].Bounds.Center.X)
            {
                return i;
            }
        }

        return end;
    }

    /// <summary>
    /// Gets a line which shows the position between items.
    /// </summary>
    /// <param name="index">Position in the list.</param>
    /// <param name="point">Pointer position: the end of a row and the beginning of the next one are the same position in the list.</param>
    public Rect GetInsertMark(int index, Point point)
    {
        if (Items.Count == 0)
        {
            return new Rect(0, 0, MarkThickness, Math.Max(20, Bounds.Height));
        }

        var next = index < Items.Count ? Items[index].Bounds : default;
        var isRowEnd = index == Items.Count || (index > 0 && next.X == 0 && point.Y < next.Top - Gap / 2);

        if (isRowEnd)
        {
            var previous = Items[index - 1].Bounds;
            return new Rect(previous.Right + (Gap - MarkThickness) / 2, previous.Top, MarkThickness, previous.Height);
        }

        return new Rect(Math.Max(0, next.Left - (Gap + MarkThickness) / 2), next.Top, MarkThickness, next.Height);
    }

    /// <summary>
    /// Shows or hides a line at the place where files will be inserted.
    /// </summary>
    public void ShowMark(Rect? bounds)
    {
        if (bounds == null)
        {
            if (_mark != null)
            {
                Children.Remove(_mark);
                _mark = null;
            }

            return;
        }

        _markBounds = bounds.Value;

        if (_mark == null)
        {
            _mark = new Border { IsHitTestVisible = false, CornerRadius = new CornerRadius(1.5) }.WithResource(Border.BackgroundProperty, "DropIndicatorBrush");
            Children.Add(_mark);
        }

        InvalidateArrange();
    }

    #endregion
}
