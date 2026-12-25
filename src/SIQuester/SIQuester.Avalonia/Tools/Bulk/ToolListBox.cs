using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

namespace SIQuester.Mac.Tools.Bulk;

/// <summary>
/// Row of a list which is created again after every change of the package.
/// </summary>
internal interface IToolRow
{
    /// <summary>
    /// Identifies the same row in the old and in the new list. Null means a title which cannot be selected.
    /// </summary>
    object? Key { get; }
}

/// <summary>
/// List which keeps the selected row, the focus and the scroll position when all its rows are created again.
/// </summary>
/// <remarks>
/// If the selected row has disappeared (for example, a problem has been corrected), the next one is selected, so the user can go on with the keyboard.
/// </remarks>
public sealed class ToolListBox : ListBox
{
    public ToolListBox() => AutoScrollToSelectedItem = false; // The user could scroll the list after the selection

    protected override Type StyleKeyOverride => typeof(ListBox);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        if (change.Property != ItemsSourceProperty || SelectedItem is not IToolRow selected)
        {
            base.OnPropertyChanged(change);
            return;
        }

        var index = SelectedIndex;
        var isFocusRequired = IsKeyboardFocusWithin && IsInViewport(ContainerFromIndex(index));
        base.OnPropertyChanged(change);
        var row = FindRow(selected.Key, index);

        if (isFocusRequired)
        {
            FocusRow(row);
        }
        else
        {
            SelectedItem = row;
        }
    }

    /// <summary>
    /// Selects the row, makes it visible and moves the focus to it. The list itself cannot have the focus.
    /// </summary>
    internal void FocusRow(object? row)
    {
        if (row == null)
        {
            return;
        }

        SelectedItem = row;
        ScrollIntoView(row);

        // The control of the row is created by the layout pass
        Dispatcher.UIThread.Post(() => ContainerFromItem(row)?.Focus(), DispatcherPriority.Loaded);
    }

    private bool IsInViewport(Control? container) =>
        container?.TranslatePoint(default, this) is { } point && point.Y + container.Bounds.Height > 0 && point.Y < Bounds.Height;

    private IToolRow? FindRow(object? key, int index)
    {
        var rows = Items.OfType<IToolRow>().ToArray();

        return rows.FirstOrDefault(row => row.Key != null && row.Key.Equals(key))
            ?? rows.Skip(index).FirstOrDefault(row => row.Key != null)
            ?? rows.LastOrDefault(row => row.Key != null);
    }
}
