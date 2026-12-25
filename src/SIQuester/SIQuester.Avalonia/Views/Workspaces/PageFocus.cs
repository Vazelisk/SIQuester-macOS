using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace SIQuester.Mac.Views.Workspaces;

/// <summary>
/// Makes a page ready for the keyboard: the main field gets the focus when the page is opened,
/// the last used control gets it when the user returns to the tab.
/// </summary>
internal sealed class PageFocus
{
    private readonly Control _page;
    private readonly Func<Control?> _initialControl;
    private Control? _lastFocused;
    private Visual? _host;

    private PageFocus(Control page, Func<Control?> initialControl)
    {
        _page = page;
        _initialControl = initialControl;

        page.AddHandler(InputElement.GotFocusEvent, (_, e) => _lastFocused = e.Source as Control, RoutingStrategies.Bubble, true);
        page.AttachedToVisualTree += (_, _) => Attach();
        page.DetachedFromVisualTree += (_, _) => Detach();
    }

    /// <summary>
    /// Starts tracking of the page focus.
    /// </summary>
    /// <param name="page">Page.</param>
    /// <param name="initialControl">Gets the control that should be focused first.</param>
    public static PageFocus Track(Control page, Func<Control?> initialControl) => new(page, initialControl);

    private void Attach()
    {
        // The main window keeps pages of all tabs and switches visibility of their containers
        _host = _page.GetVisualAncestors().OfType<ContentControl>().FirstOrDefault(control => control is not Window);

        if (_host != null)
        {
            _host.PropertyChanged += Host_PropertyChanged;
        }

        Restore();
    }

    private void Detach()
    {
        if (_host != null)
        {
            _host.PropertyChanged -= Host_PropertyChanged;
            _host = null;
        }
    }

    private void Host_PropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == Visual.IsVisibleProperty && e.GetNewValue<bool>())
        {
            Restore();
        }
    }

    /// <summary>
    /// Focuses the last used control. When it is not available any more, focuses the initial one.
    /// </summary>
    /// <remarks>
    /// The action is posted: controls cannot be focused before the layout is ready.
    /// </remarks>
    public void Restore() => Dispatcher.UIThread.Post(() =>
    {
        if (!_page.IsEffectivelyVisible || IsFocusInside())
        {
            return;
        }

        var target = _lastFocused is { IsEffectivelyVisible: true, IsEffectivelyEnabled: true } ? _lastFocused : _initialControl();
        target?.Focus();
    }, DispatcherPriority.Input);

    private bool IsFocusInside() =>
        TopLevel.GetTopLevel(_page)?.FocusManager?.GetFocusedElement() is Visual { IsEffectivelyVisible: true } focused
        && (focused == _page || _page.IsVisualAncestorOf(focused));
}
