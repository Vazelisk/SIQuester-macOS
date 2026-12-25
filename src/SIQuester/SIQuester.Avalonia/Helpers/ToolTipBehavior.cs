using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace SIQuester.Mac.Helpers;

/// <summary>
/// Makes tooltips not disturb the user. Clicks go through them to the controls below, as in the original.
/// They are hidden when the user scrolls a page or works with the keyboard while the pointer rests.
/// </summary>
/// <remarks>
/// By default a click on a tooltip only closes it. The card of a question covers dozens of tiles, and near the bottom of the screen
/// it is opened right under the pointer, so even its own tile could not be selected with the first click.
/// </remarks>
internal static class ToolTipBehavior
{
    /// <summary>
    /// Tooltip which is shown now.
    /// </summary>
    private static Popup? _current;

    static ToolTipBehavior()
    {
        Popup.ChildProperty.Changed.AddClassHandler<Popup>((popup, e) =>
        {
            if (e.NewValue is ToolTip)
            {
                popup.IsHitTestVisible = false; // On macOS its window ignores the mouse
                popup.Opened += (_, _) => _current = popup;
                popup.Closed += (_, _) => _current = _current == popup ? null : _current;
            }
        });

        // Two fingers move the page and not the pointer. Otherwise, every tile going under the pointer would show its card with pictures
        InputElement.PointerWheelChangedEvent.AddClassHandler<TopLevel>(OnScrolling, RoutingStrategies.Tunnel);
        InputElement.PointerMovedEvent.AddClassHandler<TopLevel>((window, _) => ToolTip.SetServiceEnabled(window, !ItemDrag.IsActive), RoutingStrategies.Tunnel);

        // The card would hide tiles which are being selected with arrows
        InputElement.KeyDownEvent.AddClassHandler<TopLevel>((_, _) => _current?.Close(), RoutingStrategies.Tunnel);
    }

    private static void OnScrolling(TopLevel window, PointerWheelEventArgs e)
    {
        ToolTip.SetServiceEnabled(window, false);
        _current?.Close();
    }

    /// <summary>
    /// Starts processing of tooltips. Repeated calls do nothing.
    /// </summary>
    public static void Enable()
    {
    }
}
