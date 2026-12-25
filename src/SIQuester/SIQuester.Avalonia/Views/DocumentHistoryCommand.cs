using Avalonia.Controls;
using SIQuester.ViewModel;
using System.Windows.Input;

namespace SIQuester.Mac.Views;

/// <summary>
/// Undo or redo for the toolbar. It is executed by the main window which writes the text being typed first.
/// </summary>
internal sealed class DocumentHistoryCommand(bool isRedo) : ICommand
{
    private ICommand? _command;
    private bool _hasTypedText;

    public event EventHandler? CanExecuteChanged;

    /// <summary>
    /// The user has typed something that has not been written to the package yet, so there is something to undo even if the history is empty.
    /// </summary>
    public bool HasTypedText
    {
        get => _hasTypedText;
        set
        {
            if (_hasTypedText != value)
            {
                _hasTypedText = value;
                CanExecuteChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    public void SetDocument(QDocument? document)
    {
        if (_command != null)
        {
            _command.CanExecuteChanged -= OnCanExecuteChanged;
        }

        _command = isRedo ? document?.OperationsManager.Redo : document?.OperationsManager.Undo;

        if (_command != null)
        {
            _command.CanExecuteChanged += OnCanExecuteChanged;
        }

        CanExecuteChanged?.Invoke(this, EventArgs.Empty);
    }

    private void OnCanExecuteChanged(object? sender, EventArgs e) => CanExecuteChanged?.Invoke(this, e);

    public bool CanExecute(object? parameter) => _command?.CanExecute(null) == true || _command != null && !isRedo && HasTypedText;

    public void Execute(object? parameter)
    {
        if (App.Current?.MainWindow is not { } window)
        {
            return;
        }

        // Search and filter fields have their own history, but the button always belongs to the document
        if (window.FocusManager is { } focusManager && focusManager.GetFocusedElement() is TextBox { DataContext: WorkspaceViewModel })
        {
            focusManager.Focus(null);
        }

        if (isRedo)
        {
            window.Redo();
        }
        else
        {
            window.Undo();
        }
    }
}
