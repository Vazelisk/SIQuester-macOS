using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using SIQuester.Mac.Services.Spelling;

namespace SIQuester.Mac.Views.Spelling;

/// <summary>
/// Checks spelling in text fields: unknown words of the focused field are underlined, corrections are in its context menu.
/// </summary>
/// <remarks>
/// Only fields with texts in a natural language are checked, so every such field or its container has the <see cref="KindProperty" />.
/// A page contains hundreds of fields. The property is only a mark: everything else is created when the field gets the focus and released when it loses it.
/// </remarks>
/// <example>
/// <code>&lt;TextBox Text="{Binding Model.Name}" sp:SpellCheck.Kind="Title" /&gt;</code>
/// </example>
public static class SpellCheck
{
    /// <summary>
    /// Kind of the text. Containers pass it to their fields.
    /// </summary>
    public static readonly AttachedProperty<SpellingKind> KindProperty =
        AvaloniaProperty.RegisterAttached<Control, SpellingKind>("Kind", typeof(SpellCheck), SpellingKind.None, inherits: true);

    /// <summary>
    /// Field which is being edited. Only one field has the focus.
    /// </summary>
    private static FieldSpelling? _current;

    static SpellCheck()
    {
        InputElement.GotFocusEvent.AddClassHandler<TextBox>(OnGotFocus);
        InputElement.LostFocusEvent.AddClassHandler<TextBox>(OnLostFocus);
        InputElement.ContextRequestedEvent.AddClassHandler<TextBox>(OnContextRequested);
    }

    public static SpellingKind GetKind(Control control) => control.GetValue(KindProperty);

    public static void SetKind(Control control, SpellingKind value) => control.SetValue(KindProperty, value);

    /// <summary>
    /// Field which is being checked now.
    /// </summary>
    internal static FieldSpelling? Current => _current;

    private static void OnGotFocus(TextBox box, FocusChangedEventArgs e)
    {
        if (e.Source != box || _current?.Box == box)
        {
            return; // The focus has returned from the menu of the field
        }

        Release();

        if (GetKind(box) is var kind and not SpellingKind.None && !box.IsReadOnly && App.Current?.Spelling is { IsAvailable: true } service)
        {
            _current = new FieldSpelling(box, kind, service);
            box.DetachedFromVisualTree += OnDetached;
        }
    }

    private static void OnLostFocus(TextBox box, FocusChangedEventArgs e)
    {
        // The word stays underlined while the user is selecting its correction
        if (_current?.Box == box && box.ContextFlyout is not FieldMenu { IsOpen: true })
        {
            Release();
        }
    }

    private static void OnMenuClosed(object? sender, EventArgs e) => Dispatcher.UIThread.Post(() =>
    {
        // Usually the focus returns to the field
        if (_current is { Box.IsFocused: false } && _current.Box.ContextFlyout?.IsOpen != true)
        {
            Release();
        }
    });

    private static void OnDetached(object? sender, VisualTreeAttachmentEventArgs e) => Release();

    private static void Release()
    {
        if (_current != null)
        {
            _current.Box.DetachedFromVisualTree -= OnDetached;
            _current.Dispose();
            _current = null;
        }
    }

    private static void OnContextRequested(TextBox box, ContextRequestedEventArgs e)
    {
        if (box.ContextFlyout is null or { IsOpen: true })
        {
            return;
        }

        var service = App.Current?.Spelling;
        var mistake = _current?.Box == box && service?.IsEnabled == true ? _current.FindMistake(e) : null;
        var menu = new FieldMenu(box, mistake, service);
        menu.Closed += OnMenuClosed;

        // The field opens the menu right after this handler
        box.ContextFlyout = menu;
    }
}
