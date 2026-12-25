using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Views.Tree;
using SIQuester.ViewModel;
using System.Windows.Input;

namespace SIQuester.Mac.Views;

/// <summary>
/// Provides commands which affect the active document view.
/// </summary>
internal static class DocumentCommands
{
    /// <summary>
    /// Moves the focus to the search field of the visible document or of its dialog.
    /// </summary>
    public static void FocusSearch(MainWindow window)
    {
        // The page of the document is disabled while a dialog covers it
        var box = window.FindDescendant<TextBox>(item => item is { Name: "searchBox", IsEffectivelyVisible: true, IsEffectivelyEnabled: true });
        box?.Focus();
        box?.SelectAll();
    }

    /// <summary>
    /// Executes a command which edits the document. Everything that the command changes becomes a single undo step.
    /// </summary>
    /// <remarks>
    /// Must not be used for commands which show dialogs: the group of changes cannot be kept open while the user is thinking.
    /// </remarks>
    public static void Edit(QDocument document, ICommand? command, object? parameter = null) =>
        Edit(document, () =>
        {
            if (command?.CanExecute(parameter) == true)
            {
                command.Execute(parameter);
            }
        });

    /// <summary>
    /// Writes the text being typed and makes several changes as a single undo step. An error reverts all of them.
    /// </summary>
    public static void Edit(QDocument document, Action action)
    {
        EditCommands.Flush();

        KeepFocus(() =>
        {
            try
            {
                using var change = document.OperationsManager.BeginComplexChange();
                action();
                change.Commit();
            }
            catch (Exception exc)
            {
                MainViewModel.ShowError(exc);
            }
        });
    }

    /// <summary>
    /// Executes a command which can remove the field being edited. Then the keyboard goes on working with the active node.
    /// </summary>
    /// <remarks>
    /// Lists of the side panel return the focus themselves. If the question got it instead of them, the next press of Delete would remove the question.
    /// </remarks>
    public static void KeepFocus(Action command)
    {
        var view = GetShownView();
        var hadFocus = view?.IsContentFocused == true;
        command();

        if (hadFocus)
        {
            Dispatcher.UIThread.Post(view!.RestoreFocus, DispatcherPriority.Background); // Fields are removed after the command
        }
    }

    /// <summary>
    /// Gets the page of the active document.
    /// </summary>
    public static DocumentView? GetShownView() => EditCommands.MainWindow?.FindDescendant<DocumentView>(view => view.IsEffectivelyVisible);

    /// <summary>
    /// Can the active node be cut: everything except the package.
    /// </summary>
    public static bool CanCutNode(QDocument document) => document.ActiveNode?.Remove != null;

    /// <summary>
    /// Copies the active node to the clipboard and removes it from the document.
    /// </summary>
    public static void CutNode(QDocument document)
    {
        if (!CanCutNode(document))
        {
            return;
        }

        EditCommands.Flush();
        NodeCommands.Cut(document);
    }
}

/// <summary>
/// Markup extension which creates a tooltip with a keyboard shortcut: "Сохранить (⌘S)".
/// </summary>
/// <remarks>
/// Tooltips of the original editor mention Windows keys, so shortcuts are added to texts without them.
/// Shortcuts themselves are defined by <see cref="MainMenu" />.
/// </remarks>
public sealed class DocumentHintExtension : MarkupExtension
{
    public string Text { get; set; } = "";

    /// <summary>
    /// Shortcut in the macOS notation.
    /// </summary>
    public string Keys { get; set; } = "";

    public override object ProvideValue(IServiceProvider serviceProvider) => $"{Text} ({Keys})";
}
