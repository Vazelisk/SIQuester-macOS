using Avalonia;
using Avalonia.Controls;

namespace SIQuester.Mac.Helpers;

/// <summary>
/// Keeps the selected text while another application or window is active, as all macOS applications do:
/// the author selects a word, copies another one in a browser, returns and pastes it over the selection.
/// </summary>
/// <remarks>
/// By default a field clears its selection when it loses the focus, and macOS takes the focus from an inactive window.
/// </remarks>
internal static class InactiveSelection
{
    /// <summary>
    /// Field which keeps its selection. The focus returns to it together with the window.
    /// </summary>
    private static readonly AttachedProperty<TextBox?> FieldProperty =
        AvaloniaProperty.RegisterAttached<Window, TextBox?>("InactiveField", typeof(InactiveSelection));

    // The window is marked as inactive before its focus is taken
    static InactiveSelection() => WindowBase.IsActiveProperty.Changed.AddClassHandler<Window>(OnActiveChanged);

    /// <summary>
    /// Starts watching windows. Repeated calls do nothing.
    /// </summary>
    public static void Enable()
    {
    }

    private static void OnActiveChanged(Window window, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.GetNewValue<bool>())
        {
            window.GetValue(FieldProperty)?.ClearValue(TextBox.ClearSelectionOnLostFocusProperty);
            window.ClearValue(FieldProperty);
        }
        else if (window.FocusManager?.GetFocusedElement() is TextBox { ClearSelectionOnLostFocus: true } field)
        {
            field.ClearSelectionOnLostFocus = false;
            window.SetValue(FieldProperty, field);
        }
    }
}
