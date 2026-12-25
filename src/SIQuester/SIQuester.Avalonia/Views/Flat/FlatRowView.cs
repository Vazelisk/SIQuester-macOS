using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace SIQuester.Mac.Views.Flat;

/// <summary>
/// Row of the tiles view. Keeps its identity when the package is changed, so only changed cells are created again.
/// </summary>
internal sealed class FlatRow(FlatRowData data)
{
    /// <summary>
    /// Raised when the contents of the row are changed.
    /// </summary>
    public event Action? Changed;

    public FlatRowData Data { get; private set; } = data;

    public void Update(FlatRowData data)
    {
        if (!Data.Equals(data))
        {
            Data = data;
            Changed?.Invoke();
        }
    }
}

/// <summary>
/// Shows cells of a row at the positions calculated by <see cref="FlatLayoutBuilder" />.
/// </summary>
internal sealed class FlatRowView : Panel
{
    /// <summary>
    /// Space between cells which follow each other.
    /// </summary>
    private const double CellGap = 5;

    private readonly FlatRow _row;
    private readonly FlatViewContext _context;
    private Border? _mask;
    private double _offset;

    public FlatRowView(FlatRow row, FlatViewContext context)
    {
        _row = row;
        _context = context;
        UpdateCells();
    }

    public FlatRow Row => _row;

    /// <summary>
    /// Visible cells.
    /// </summary>
    public IEnumerable<FlatCellView> Cells => Children.OfType<FlatCellView>();

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _row.Changed += UpdateCells;
        UpdateCells();
        SetOffset(_context.HorizontalOffset);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _row.Changed -= UpdateCells;
    }

    /// <summary>
    /// Creates missing cells and removes unnecessary ones. Cells of the same nodes are kept.
    /// </summary>
    private void UpdateCells()
    {
        var data = _row.Data;
        var old = Cells.ToDictionary(cell => (cell.Cell.Kind, cell.Cell.Node));
        var children = new List<Control>(data.Cells.Count);

        foreach (var cell in data.Cells)
        {
            if (old.Remove((cell.Kind, cell.Node), out var view))
            {
                view.Cell = cell;
            }
            else
            {
                view = FlatCellView.Create(cell, data.Kind);
            }

            view.Refresh(_context);
            children.Add(view);
        }

        if (!children.SequenceEqual(Cells))
        {
            Children.Clear();
            Children.AddRange(children);
            _mask = null;
            SetOffset(_offset);
        }

        InvalidateMeasure();
    }

    /// <summary>
    /// Shows actual model data in all cells.
    /// </summary>
    public void Refresh()
    {
        foreach (var cell in Cells)
        {
            cell.Refresh(_context);
        }
    }

    /// <summary>
    /// Keeps titles visible when the table is scrolled horizontally.
    /// </summary>
    public void SetOffset(double offset)
    {
        _offset = offset;
        var transform = offset > 0 ? new TranslateTransform(offset, 0) : null;
        var isTitleRow = _row.Data.Kind is FlatRowKind.Package or FlatRowKind.RoundTitle;

        foreach (var cell in Cells)
        {
            if (isTitleRow || cell.Cell.Kind == FlatCellKind.ThemeTitle)
            {
                cell.RenderTransform = transform;
                cell.ZIndex = 2;
            }
        }

        if (offset > 0 && !isTitleRow && _mask == null)
        {
            // Tiles must not be visible around the title when they move under it
            _mask = new Border { Classes = { "flatMask" }, ZIndex = 1, IsHitTestVisible = false };
            Children.Add(_mask);
        }

        if (_mask != null)
        {
            _mask.IsVisible = offset > 0;
            _mask.RenderTransform = transform;
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var data = _row.Data;
        var (height, right) = (data.Height, 0.0);

        foreach (var view in Cells)
        {
            var cell = view.Cell;
            view.Measure(new Size(double.IsNaN(cell.Width) ? GetTitleWidth(data) : cell.Width, double.PositiveInfinity));
            height = Math.Max(height, view.DesiredSize.Height);
            right = GetLeft(cell, right) + GetWidth(view);
        }

        _mask?.Measure(new Size(_context.Layout.FrozenWidth, height));
        return new Size(Math.Max(right, 0), data.Top + height + data.Bottom);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var data = _row.Data;
        var height = Math.Max(0, finalSize.Height - data.Top - data.Bottom);
        var right = 0.0;

        foreach (var view in Cells)
        {
            var left = GetLeft(view.Cell, right);
            var width = GetWidth(view);
            view.Arrange(new Rect(left, data.Top, width, height));
            right = left + width;
        }

        _mask?.Arrange(new Rect(0, 0, _context.Layout.FrozenWidth, finalSize.Height));
        return finalSize;
    }

    /// <summary>
    /// Gets the maximum width of a title. It takes only the place it needs, but the button after it must be always visible.
    /// </summary>
    private static double GetTitleWidth(FlatRowData data) =>
        Math.Max(0, data.Blocks[0].Width - data.Cells.Where(cell => !double.IsNaN(cell.Width)).Sum(cell => cell.Width + CellGap));

    private static double GetLeft(FlatCell cell, double previousRight) => double.IsNaN(cell.Left) ? previousRight + CellGap : cell.Left;

    private static double GetWidth(FlatCellView view) => double.IsNaN(view.Cell.Width) ? view.DesiredSize.Width : view.Cell.Width;
}

/// <summary>
/// Data shared by all cells of a tiles view.
/// </summary>
internal sealed class FlatViewContext
{
    /// <summary>
    /// Current layout.
    /// </summary>
    public FlatLayout Layout { get; set; } = FlatLayout.Empty;

    /// <summary>
    /// Files of the package.
    /// </summary>
    public PackageFiles Files { get; set; } = PackageFiles.Empty;

    /// <summary>
    /// Active node of the document.
    /// </summary>
    public ViewModel.IItemViewModel? ActiveNode { get; set; }

    /// <summary>
    /// Horizontal scroll position.
    /// </summary>
    public double HorizontalOffset { get; set; }
}
