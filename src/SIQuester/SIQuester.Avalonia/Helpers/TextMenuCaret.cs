using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace SIQuester.Mac.Helpers;

/// <summary>
/// Moves the caret by the right click, as all macOS applications do: a text is pasted from the menu to the place under the pointer.
/// </summary>
internal static class TextMenuCaret
{
    static TextMenuCaret() => InputElement.PointerPressedEvent.AddClassHandler<TextBox>(OnPressed, RoutingStrategies.Bubble, true);

    /// <summary>
    /// Starts processing of clicks. Repeated calls do nothing.
    /// </summary>
    public static void Enable()
    {
    }

    private static void OnPressed(TextBox box, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(box).Properties.IsRightButtonPressed || box.FindDescendant<TextPresenter>() is not { } presenter)
        {
            return;
        }

        box.Focus(NavigationMethod.Pointer);
        var position = presenter.TextLayout.HitTestPoint(e.GetPosition(presenter)).TextPosition;

        // The selected text under the pointer is going to be copied or replaced
        if (position < Math.Min(box.SelectionStart, box.SelectionEnd) || position > Math.Max(box.SelectionStart, box.SelectionEnd))
        {
            box.CaretIndex = position;
        }
    }
}
