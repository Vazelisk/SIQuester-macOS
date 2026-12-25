using SIQuester.ViewModel;

namespace SIQuester.Mac.Views.Flat;

/// <summary>
/// Defines what a cell of the tiles view shows.
/// </summary>
internal enum FlatCellKind
{
    PackageTitle,
    RoundTitle,
    ThemeTitle,

    /// <summary>
    /// Theme name in a round card (the smallest scale).
    /// </summary>
    ThemeTile,

    /// <summary>
    /// Question price.
    /// </summary>
    QuestionTile,

    /// <summary>
    /// Question price with the content (the largest scale).
    /// </summary>
    QuestionCard,

    /// <summary>
    /// Button which adds a child to the node: a round, a theme or a question.
    /// </summary>
    Add,

    /// <summary>
    /// Background of a round card. The card consists of several rows, every row draws its own part.
    /// </summary>
    RoundPanel,
}

/// <summary>
/// Defines a kind of a row. Rows of the same kind have the same metrics.
/// </summary>
internal enum FlatRowKind
{
    Package,
    RoundTitle,
    RoundPanelTitle,
    RoundPanelThemes,
    ThemeRow,
    ThemeTitles,
    ThemeTiles,
    CardRow,
    CardTitles,
    Cards,
}

/// <summary>
/// Vertical part of a round card which is drawn by a row.
/// </summary>
[Flags]
internal enum FlatPanelPart
{
    Middle = 0,
    Top = 1,
    Bottom = 2,
}

/// <summary>
/// Area of a theme or a round inside a group of rows. Themes of the list layout are placed side by side, so a row can cross several blocks.
/// </summary>
/// <param name="Owner">Theme or round (package for its title).</param>
/// <param name="Left">Left edge of the visible part.</param>
/// <param name="Width">Width of the visible part.</param>
/// <param name="Start">Start of the zone which belongs to the block. Neighbour zones have no gaps between them.</param>
/// <param name="End">End of the zone which belongs to the block.</param>
internal sealed record FlatBlock(IItemViewModel Owner, double Left, double Width, double Start, double End)
{
    /// <summary>
    /// Creates a block that occupies the whole row.
    /// </summary>
    public static FlatBlock Whole(IItemViewModel owner, double left, double width) =>
        new(owner, left, width, double.NegativeInfinity, double.PositiveInfinity);
}

/// <summary>
/// Describes a cell.
/// </summary>
/// <param name="Kind">Cell kind.</param>
/// <param name="Node">Node shown by the cell (the node which gets a child for <see cref="FlatCellKind.Add" />).</param>
/// <param name="Left">Left edge or NaN when the cell follows the previous one.</param>
/// <param name="Width">Width or NaN when it depends on the content.</param>
/// <param name="Block">Block which contains the cell.</param>
/// <param name="Part">Part of the round card.</param>
internal sealed record FlatCell(FlatCellKind Kind, IItemViewModel Node, double Left, double Width, FlatBlock Block, FlatPanelPart Part = FlatPanelPart.Middle)
{
    /// <summary>
    /// Can the cell be selected.
    /// </summary>
    public bool IsNode => Kind is not (FlatCellKind.Add or FlatCellKind.RoundPanel);

    /// <summary>
    /// Horizontal center. Cells with automatic width are single titles, their left edge is used.
    /// </summary>
    public double Center => double.IsNaN(Width) ? Left : Left + Width / 2;
}

/// <summary>
/// Describes a row of cells.
/// </summary>
/// <param name="Kind">Row kind.</param>
/// <param name="Line">Row number inside a group of rows which show the same blocks.</param>
/// <param name="Blocks">Themes or rounds crossed by the row, from left to right.</param>
/// <param name="Cells">Cells from left to right.</param>
/// <param name="Top">Space above the row.</param>
/// <param name="Bottom">Space below the row.</param>
/// <param name="Height">Minimum height of cells.</param>
internal sealed record FlatRowData(
    FlatRowKind Kind,
    int Line,
    IReadOnlyList<FlatBlock> Blocks,
    IReadOnlyList<FlatCell> Cells,
    double Top,
    double Bottom,
    double Height)
{
    /// <summary>
    /// Identifies the row after the package has been changed.
    /// </summary>
    public (FlatRowKind Kind, IItemViewModel Owner, int Line) Key => (Kind, Blocks[0].Owner, Line);

    /// <summary>
    /// Finds the block at the horizontal position.
    /// </summary>
    public FlatBlock GetBlock(double x) => Blocks.FirstOrDefault(block => x >= block.Start && x < block.End) ?? Blocks[^1];

    public bool Equals(FlatRowData? other) =>
        other != null
        && Kind == other.Kind
        && Line == other.Line
        && Top == other.Top
        && Bottom == other.Bottom
        && Height == other.Height
        && Blocks.SequenceEqual(other.Blocks)
        && Cells.SequenceEqual(other.Cells);

    public override int GetHashCode() => HashCode.Combine(Kind, Line, Blocks.Count, Cells.Count);
}

/// <summary>
/// Describes the whole tiles view: rows from top to bottom.
/// </summary>
/// <param name="rows">Rows.</param>
/// <param name="width">Content width. It can exceed the available one only in the table layout.</param>
/// <param name="frozenWidth">Width of the first column which stays visible during horizontal scrolling. Zero when there is no such column.</param>
internal sealed class FlatLayout(IReadOnlyList<FlatRowData> rows, double width, double frozenWidth)
{
    public static FlatLayout Empty { get; } = new([], 0, 0);

    private readonly Dictionary<IItemViewModel, (int Row, FlatCell Cell)> _nodes = GetNodes(rows);

    public IReadOnlyList<FlatRowData> Rows { get; } = rows;

    public double Width { get; } = width;

    public double FrozenWidth { get; } = frozenWidth;

    private static Dictionary<IItemViewModel, (int, FlatCell)> GetNodes(IReadOnlyList<FlatRowData> rows)
    {
        var nodes = new Dictionary<IItemViewModel, (int, FlatCell)>(ReferenceEqualityComparer.Instance);

        for (var i = 0; i < rows.Count; i++)
        {
            foreach (var cell in rows[i].Cells)
            {
                if (cell.IsNode)
                {
                    nodes[cell.Node] = (i, cell);
                }
            }
        }

        return nodes;
    }

    /// <summary>
    /// Finds the cell of the node or of its closest owner which is shown at the current scale.
    /// </summary>
    /// <returns>Row number and the cell, or null when the node is not a part of the package.</returns>
    public (int Row, FlatCell Cell)? FindClosest(IItemViewModel? node)
    {
        for (; node != null; node = node.Owner)
        {
            if (_nodes.TryGetValue(node, out var place))
            {
                return place;
            }
        }

        return null;
    }
}
