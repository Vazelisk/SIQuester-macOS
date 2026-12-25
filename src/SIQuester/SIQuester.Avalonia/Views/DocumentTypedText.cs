using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Views;

/// <summary>
/// Watches the text which has been typed by the user but has not been written to the package yet.
/// </summary>
/// <remarks>
/// Fields write their text when they lose the focus. Until then the history knows nothing about it, but the text can be already undone.
/// </remarks>
internal sealed class DocumentTypedText
{
    private readonly Action<bool> _changed;
    private QDocument? _document;
    private TextBox? _editor;
    private string? _writtenText;

    /// <param name="area">Area which contains editors.</param>
    /// <param name="changed">Called with a flag: the user has typed something.</param>
    public DocumentTypedText(Control area, Action<bool> changed)
    {
        _changed = changed;
        area.AddHandler(InputElement.GotFocusEvent, OnEditorFocused, RoutingStrategies.Bubble, true);
        area.AddHandler(TextBox.TextChangedEvent, OnTextChanged, RoutingStrategies.Bubble, true);
    }

    public void SetDocument(QDocument? document)
    {
        _document?.OperationsManager.Changed -= OnHistoryChanged;
        _document = document;
        _document?.OperationsManager.Changed += OnHistoryChanged;
    }

    private void OnEditorFocused(object? sender, FocusChangedEventArgs e)
    {
        _editor = e.Source is TextBox { DataContext: not WorkspaceViewModel } editor ? editor : null; // Filters are not a part of the package
        RememberText();
    }

    private void OnTextChanged(object? sender, TextChangedEventArgs e)
    {
        if (e.Source == _editor && _editor is { IsFocused: true })
        {
            _changed(_editor.Text != _writtenText);
        }
    }

    private void OnHistoryChanged() => Dispatcher.UIThread.Post(RememberText);

    private void RememberText()
    {
        _writtenText = _editor?.Text;
        _changed(false);
    }
}
