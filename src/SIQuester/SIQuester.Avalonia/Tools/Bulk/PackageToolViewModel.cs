using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tools.Validation;
using SIQuester.ViewModel;
using System.ComponentModel;
using Utils.Commands;

namespace SIQuester.Mac.Tools.Bulk;

/// <summary>
/// Base class for view models of tools which change the package. Tells what has been done and allows to revert it.
/// </summary>
public abstract class PackageToolViewModel : ToolViewModel
{
    /// <summary>
    /// Number of the last operations of the document which have been made by this tool.
    /// </summary>
    private int _appliedCount;

    /// <summary>
    /// Number of operations which have been reverted by this tool and can be repeated.
    /// </summary>
    private int _revertedCount;

    private bool _isOwnChange;
    private bool _isChanged;

    protected PackageToolViewModel(QDocument document)
    {
        Document = document;
        Attach();
    }

    /// <summary>
    /// Processed document.
    /// </summary>
    internal QDocument Document { get; private set; }

    /// <summary>
    /// Tells what has been done.
    /// </summary>
    public string ResultText { get; private set => Set(ref field, value); } = "";

    /// <summary>
    /// Is the last operation of the document made by this tool, so it can be reverted.
    /// </summary>
    public bool CanUndo { get; private set => Set(ref field, value); }

    #region Document

    /// <summary>
    /// Switches the tool to another document.
    /// </summary>
    protected void SetDocument(QDocument document)
    {
        Detach();
        Document = document;
        Attach();
        ForgetOperations();
    }

    private void Attach()
    {
        Document.OperationsManager.Changed += OnHistoryChanged;
        Document.PropertyChanged += OnDocumentPropertyChanged;
    }

    private void Detach()
    {
        Document.OperationsManager.Changed -= OnHistoryChanged;
        Document.PropertyChanged -= OnDocumentPropertyChanged;
    }

    /// <summary>
    /// Called after every change of the package, including changes made in the main window.
    /// </summary>
    protected abstract void OnPackageChanged();

    /// <summary>
    /// Called when a property of the document has been changed.
    /// </summary>
    protected virtual void OnDocumentPropertyChanged(object? sender, PropertyChangedEventArgs e) { }

    private void OnHistoryChanged()
    {
        _isChanged = true;

        if (!_isOwnChange)
        {
            ForgetOperations(); // Otherwise "Undo" of this tool would revert a change made in the main window
        }

        OnPackageChanged();
    }

    /// <summary>
    /// Shows the document in the main window and then executes the navigation.
    /// </summary>
    internal Action<QDocument, Action> ShowInMainWindow { get; set; } = (_, navigate) => navigate();

    /// <summary>
    /// Shows the element in the document: a package item, a content item or a media file.
    /// </summary>
    protected void NavigateTo(object? element)
    {
        if (DocumentNavigator.GetNavigation(Document, element, true) is { } navigate)
        {
            ShowInMainWindow(Document, navigate);
        }
    }

    #endregion

    #region Operations

    private void ForgetOperations()
    {
        (_appliedCount, _revertedCount) = (0, 0);
        CanUndo = false;
        ResultText = "";
    }

    /// <summary>
    /// Changes the package.
    /// </summary>
    /// <param name="operation">Operation which is a single undo step. Returns a text for the user.</param>
    protected void Change(Func<string> operation)
    {
        var text = "";
        ExecuteOwn(() => text = operation());

        if (_isChanged)
        {
            _appliedCount++;
            _revertedCount = 0;
            CanUndo = true;
        }

        ResultText = text;
    }

    /// <summary>
    /// Reverts the last operation of this tool.
    /// </summary>
    public void Undo()
    {
        if (ExecuteHistory(Document.OperationsManager.Undo, () => _appliedCount > 0))
        {
            _appliedCount--;
            _revertedCount++;
            CanUndo = _appliedCount > 0;
            ResultText = Loc.T("Изменения отменены", "Changes have been reverted");
        }
    }

    /// <summary>
    /// Repeats the last reverted operation of this tool.
    /// </summary>
    public void Redo()
    {
        if (ExecuteHistory(Document.OperationsManager.Redo, () => _revertedCount > 0))
        {
            _appliedCount++;
            _revertedCount--;
            CanUndo = true;
            ResultText = Loc.T("Изменения возвращены", "Changes have been repeated");
        }
    }

    private bool ExecuteHistory(SimpleCommand command, Func<bool> isAllowed)
    {
        ExecuteOwn(() =>
        {
            if (isAllowed() && command.CanExecute(null))
            {
                command.Execute(null);
            }
        });

        return _isChanged;
    }

    private void ExecuteOwn(Action action)
    {
        // The text being typed in the main window is written first: it is a separate undo step
        EditCommands.Flush();
        (_isOwnChange, _isChanged) = (true, false);

        try
        {
            action();
        }
        finally
        {
            _isOwnChange = false;
        }
    }

    #endregion

    protected override void Dispose(bool disposing)
    {
        Detach();
        base.Dispose(disposing);
    }
}
