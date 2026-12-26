using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Platform;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Views;

namespace SIQuester.Mac.Services;

/// <summary>
/// Adds input which works in all Mac applications but is not supported by Avalonia:
/// Control+click, characters from the system panel with emoji, movement to the edges of a text, shortcuts of the menu inside of web pages.
/// </summary>
internal static class MacInput
{
    /// <summary>
    /// Text field which had the focus last. It must not keep a closed package in memory.
    /// </summary>
    private static readonly WeakReference<TextBox?> LastField = new(null);

    /// <summary>
    /// The left button has been pressed together with Control.
    /// </summary>
    private static bool _isControlClick;

    /// <summary>
    /// Adds handlers for all windows of the application.
    /// </summary>
    /// <param name="keys">Shortcuts of text fields.</param>
    /// <returns>Object which removes the handlers. The application needs them all the time, but tests of other functions do not expect them.</returns>
    public static IDisposable Register(PlatformHotkeyConfiguration? keys)
    {
        IDisposable[] handlers =
        [
            InputElement.PointerPressedEvent.AddClassHandler<Window>(OnPressed, RoutingStrategies.Tunnel),
            InputElement.PointerReleasedEvent.AddClassHandler<Window>(OnReleased, RoutingStrategies.Tunnel),
            InputElement.GotFocusEvent.AddClassHandler<TextBox>((field, _) => LastField.SetTarget(field)),
            InputElement.TextInputEvent.AddClassHandler<Window>(OnTextInput),
            InputElement.KeyDownEvent.AddClassHandler<NativeWebView>(OnPageKeyDown)
        ];

        // Cmd+arrows: Avalonia knows only Cmd+Home and Cmd+End, but there are no such keys on MacBooks
        (List<KeyGesture> Gestures, KeyGesture Gesture)[] shortcuts = keys == null ? [] :
        [
            (keys.MoveCursorToTheStartOfDocument, new KeyGesture(Key.Up, keys.CommandModifiers)),
            (keys.MoveCursorToTheEndOfDocument, new KeyGesture(Key.Down, keys.CommandModifiers)),
            (keys.MoveCursorToTheStartOfDocumentWithSelection, new KeyGesture(Key.Up, keys.CommandModifiers | keys.SelectionModifiers)),
            (keys.MoveCursorToTheEndOfDocumentWithSelection, new KeyGesture(Key.Down, keys.CommandModifiers | keys.SelectionModifiers))
        ];

        Array.ForEach(shortcuts, shortcut => shortcut.Gestures.Add(shortcut.Gesture));

        return new Registration(() =>
        {
            Array.ForEach(handlers, handler => handler.Dispose());
            Array.ForEach(shortcuts, shortcut => shortcut.Gestures.Remove(shortcut.Gesture));
        });
    }

    private sealed class Registration(Action remove) : IDisposable
    {
        public void Dispose() => remove();
    }

    /// <summary>
    /// Replaces Control+click with a click of the right button. A Magic Mouse has no right button until it is turned on in the system settings.
    /// </summary>
    /// <remarks>https://github.com/AvaloniaUI/Avalonia/issues/5575</remarks>
    private static void OnPressed(Window window, PointerPressedEventArgs e)
    {
        var isControlClick = e.KeyModifiers == KeyModifiers.Control
            && e.Properties.PointerUpdateKind == PointerUpdateKind.LeftButtonPressed
            && TopLevel.GetTopLevel(e.Source as Visual) == window; // Items of opened menus are selected as usual

        if (isControlClick)
        {
            var properties = new PointerPointProperties(RawInputModifiers.RightMouseButton, PointerUpdateKind.RightButtonPressed);
            e.Handled = true;
            ((Interactive)e.Source!).RaiseEvent(new PointerPressedEventArgs(e.Source, e.Pointer, window, e.GetPosition(null), e.Timestamp, properties, KeyModifiers.None));
        }

        _isControlClick = isControlClick; // The replacing event has been processed here too
    }

    private static void OnReleased(Window window, PointerReleasedEventArgs e)
    {
        if (_isControlClick && e.InitialPressMouseButton == MouseButton.Left)
        {
            var properties = new PointerPointProperties(RawInputModifiers.None, PointerUpdateKind.RightButtonReleased);
            _isControlClick = false;
            e.Handled = true;
            (e.Source as Interactive)?.RaiseEvent(new PointerReleasedEventArgs(e.Source, e.Pointer, window, e.GetPosition(null), e.Timestamp, properties, KeyModifiers.None, MouseButton.Right));
        }
    }

    /// <summary>
    /// Executes the command of the menu. When a web page has the focus, it takes all shortcuts and the system does not offer them to the menu any more.
    /// </summary>
    private static void OnPageKeyDown(NativeWebView page, KeyEventArgs e)
    {
        if (!e.Handled && e.KeyModifiers.IsCommand() && MainMenu.Find(TopLevel.GetTopLevel(page), e) is { } item)
        {
            e.Handled = true;
            ((INativeMenuItemExporterEventsImplBridge)item).RaiseClicked();
        }
    }

    /// <summary>
    /// Returns the character to the text field. When the panel with emoji is opened, the window becomes inactive and the field loses the focus.
    /// </summary>
    /// <remarks>https://github.com/AvaloniaUI/Avalonia/issues/20616</remarks>
    private static void OnTextInput(Window window, TextInputEventArgs e)
    {
        if (e.Source == window
            && !window.IsActive
            && LastField.TryGetTarget(out var field)
            && field is { IsReadOnly: false }
            && TopLevel.GetTopLevel(field) == window
            && field.Focus())
        {
            e.Handled = true;
            field.RaiseEvent(new TextInputEventArgs { RoutedEvent = InputElement.TextInputEvent, Source = field, Text = e.Text });
        }
    }
}
