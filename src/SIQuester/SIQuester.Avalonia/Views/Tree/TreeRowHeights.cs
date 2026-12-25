namespace SIQuester.Mac.Views.Tree;

/// <summary>
/// Calculates positions of rows. The height of a row becomes known when the row is shown, until then it is estimated by similar rows.
/// </summary>
internal sealed class TreeRowHeights
{
    /// <summary>
    /// Height of rows when there is nothing to compare with.
    /// </summary>
    private const double DefaultHeight = 34;

    /// <summary>
    /// Sums of known heights for every kind of rows.
    /// </summary>
    private readonly Dictionary<(Type NodeType, bool HasEditors), (double Sum, int Count)> _known = [];

    /// <summary>
    /// An expanded question is many times higher than a collapsed one, so they are different kinds of rows.
    /// </summary>
    private static (Type, bool) GetKind(TreeRow row) => (row.Node.GetType(), row.Children == null && row.Node.IsExpanded);

    /// <summary>
    /// Gets the known height of the row, or the average height of similar rows.
    /// </summary>
    public double Get(TreeRow row) => row.Height > 0
        ? row.Height
        : _known.TryGetValue(GetKind(row), out var known) ? known.Sum / known.Count : DefaultHeight;

    /// <summary>
    /// Stores the measured height.
    /// </summary>
    public void Set(TreeRow row, double height)
    {
        if (height == row.Height)
        {
            return;
        }

        var (sum, count) = _known.GetValueOrDefault(GetKind(row));
        _known[GetKind(row)] = (sum - row.Height + height, row.Height > 0 ? count : count + 1);
        row.Height = height;
    }

    /// <summary>
    /// Gets the height of all rows.
    /// </summary>
    public double GetTotal(TreeRowList rows) => rows.Items.Sum(Get);

    /// <summary>
    /// Gets the distance from the beginning of the list to the row.
    /// </summary>
    public double GetTop(TreeRowList rows, TreeRow row)
    {
        var top = 0d;

        for (var i = 0; i < row.Index; i++)
        {
            top += Get(rows[i]);
        }

        return top;
    }

    /// <summary>
    /// Gets the row at the distance from the beginning of the list.
    /// </summary>
    public TreeRow GetRowAt(TreeRowList rows, double position)
    {
        var top = 0d;

        foreach (var row in rows.Items)
        {
            top += Get(row);

            if (position < top)
            {
                return row;
            }
        }

        return rows[^1];
    }
}
