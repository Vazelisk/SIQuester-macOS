using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace SIQuester.Mac.Helpers;

/// <summary>
/// Opens tooltips in modal windows if the framework has not done it.
/// </summary>
/// <remarks>
/// On macOS tooltips never open by themselves in modal windows: https://github.com/AvaloniaUI/Avalonia/issues/21671.
/// Controls get all mouse events there, and a tooltip opened by code works. Where the framework works, it is always the first.
/// </remarks>
internal static class ModalToolTips
{
    private static readonly TimeSpan Delay = TimeSpan.FromMilliseconds(600); // The framework needs 400

    private static IDisposable? _timer;

    /// <summary>
    /// Control under the pointer which has a tooltip.
    /// </summary>
    private static Control? _target;

    /// <summary>
    /// The tooltip has been opened here, so it must be closed here too.
    /// </summary>
    private static bool _isOpened;

    static ModalToolTips()
    {
        InputElement.PointerMovedEvent.AddClassHandler<Window>(OnMoved, RoutingStrategies.Tunnel, true);
        InputElement.PointerExitedEvent.AddClassHandler<Window>((window, _) => Forget(window), RoutingStrategies.Direct, true);
        Window.WindowClosedEvent.AddClassHandler<Window>((window, _) => Forget(window));

        // The tooltip is not opened again until the pointer goes to another control
        InputElement.PointerPressedEvent.AddClassHandler<Window>((_, _) => Close(), RoutingStrategies.Tunnel, true);
        InputElement.KeyDownEvent.AddClassHandler<Window>((_, _) => Close(), RoutingStrategies.Tunnel, true);
    }

    private static void OnMoved(Window window, PointerEventArgs e)
    {
        var target = window.IsDialog
            ? (window.InputHitTest(e.GetPosition(window), false) as Visual).FindAncestor<Control>(
                control => ToolTip.GetTip(control) != null && (control.IsEffectivelyEnabled || ToolTip.GetShowOnDisabled(control)))
            : null;

        if (target == _target)
        {
            return;
        }

        Close();
        _target = target;

        if (target != null)
        {
            _timer = DispatcherTimer.RunOnce(Open, Delay);
        }
    }

    private static void Forget(Window window)
    {
        if (_target != null && TopLevel.GetTopLevel(_target) is var owner && (owner == null || owner == window))
        {
            Close();
            _target = null;
        }
    }

    private static void Open()
    {
        if (_target is { } target && !ToolTip.GetIsOpen(target) && ToolTip.GetServiceEnabled(target) && TopLevel.GetTopLevel(target) is Window { IsActive: true })
        {
            ToolTip.SetIsOpen(target, true);
            _isOpened = true;
        }
    }

    private static void Close()
    {
        _timer?.Dispose();

        if (_isOpened)
        {
            _isOpened = false;
            ToolTip.SetIsOpen(_target!, false);
        }
    }

    /// <summary>
    /// Starts processing of the pointer. Repeated calls do nothing.
    /// </summary>
    public static void Enable()
    {
    }
}
