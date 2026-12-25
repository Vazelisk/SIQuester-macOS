namespace SIQuester.Mac.Tools.Bulk;

/// <summary>
/// Row of the change list.
/// </summary>
public abstract class PreviewRow
{
    /// <summary>
    /// Creates rows with titles of themes.
    /// </summary>
    internal static IReadOnlyList<PreviewRow> Create(IReadOnlyList<BulkChange> changes)
    {
        var rows = new List<PreviewRow>();
        BulkChange? previous = null;

        foreach (var change in changes)
        {
            if (previous == null || (previous.Path with { Question = -1 }) != (change.Path with { Question = -1 }))
            {
                rows.Add(new PreviewGroupRow(change.Round, change.Theme));
            }

            rows.Add(new PreviewItem(change, previous?.Path != change.Path));
            previous = change;
        }

        return rows;
    }
}

/// <summary>
/// Title of a theme or a round.
/// </summary>
public sealed class PreviewGroupRow(string round, string theme) : PreviewRow
{
    public string Round { get; } = round;

    public string Theme { get; } = theme;

    public override string ToString() => RowText.Join(Round, Theme);
}

/// <summary>
/// Changed property of a package item.
/// </summary>
public sealed class PreviewItem : PreviewRow
{
    /// <summary>
    /// Number of equal characters which are left before the difference.
    /// </summary>
    private const int ContextLength = 12;

    /// <summary>
    /// Changed item: a question price, a theme or a round.
    /// </summary>
    public string Element { get; }

    /// <summary>
    /// Is it the first change of the package item. The title is dimmed for other changes.
    /// </summary>
    public bool IsFirst { get; }

    public string Property { get; }

    public string OldValue { get; }

    public string NewValue { get; }

    internal PreviewItem(BulkChange change, bool isFirst)
    {
        Element = change.Element;
        IsFirst = isFirst;
        Property = change.Property;
        (OldValue, NewValue) = Shorten(change.OldValue, change.NewValue);
    }

    /// <summary>
    /// Removes the equal beginning of long texts: columns are narrow, but the difference must be visible.
    /// </summary>
    internal static (string OldValue, string NewValue) Shorten(string oldValue, string newValue)
    {
        (oldValue, newValue) = (GetText(oldValue), GetText(newValue));
        var start = oldValue.AsSpan().CommonPrefixLength(newValue) - ContextLength;

        if (start < ContextLength)
        {
            return (oldValue, newValue);
        }

        if (char.IsLowSurrogate(oldValue[start]))
        {
            start--;
        }

        return ($"…{oldValue[start..]}", $"…{newValue[start..]}");
    }

    /// <summary>
    /// Makes line breaks and spaces around the text visible: the change can consist only of them.
    /// </summary>
    private static string GetText(string value)
    {
        if (value.Length == 0)
        {
            return "—";
        }

        var text = value.Trim(' ');
        var start = value.IndexOf(text, StringComparison.Ordinal);
        var end = value.Length - start - text.Length;

        return $"{new string('·', start)}{text}{new string('·', end)}".ReplaceLineEndings("¶ ");
    }

    public override string ToString() => RowText.Join(Element, Property, $"{OldValue} → {NewValue}");
}
