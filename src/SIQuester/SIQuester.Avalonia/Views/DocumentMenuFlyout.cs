using Avalonia.Controls;
using System.ComponentModel;

namespace SIQuester.Mac.Views;

/// <summary>
/// Menu which is filled every time when it is opened: handle <see cref="Avalonia.Controls.Primitives.PopupFlyoutBase.Opening" /> and add items.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>A usual menu which is empty before the first opening stays empty even if items are added while it is being opened.</item>
/// <item>Menu items take the focus, and a text field without the focus loses its selection. The selection is kept: some commands process it.</item>
/// </list>
/// </remarks>
public sealed class DocumentMenuFlyout : MenuFlyout
{
    private TextBox? _editor;

    public DocumentMenuFlyout()
    {
        Placement = PlacementMode.BottomEdgeAlignedLeft;
        Items.Add(new MenuItem()); // Makes the menu not empty before the first opening
    }

    protected override void OnOpening(CancelEventArgs args)
    {
        if (Target is { } target && TopLevel.GetTopLevel(target)?.FocusManager?.GetFocusedElement() is TextBox { ClearSelectionOnLostFocus: true } editor)
        {
            _editor = editor;
            _editor.ClearSelectionOnLostFocus = false;
        }

        Items.Clear();
        base.OnOpening(args);
    }

    protected override void OnClosed()
    {
        base.OnClosed();

        // The focus has already returned to the editor here
        _editor?.ClearValue(TextBox.ClearSelectionOnLostFocusProperty);
        _editor = null;
    }

    /// <summary>
    /// Adds menu items.
    /// </summary>
    public void Add(IEnumerable<Control> items)
    {
        foreach (var item in items)
        {
            Items.Add(item);
        }
    }
}
