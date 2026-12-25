using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using SIPackages;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tools.Bulk;
using SIQuester.Mac.Tools.Films;
using SIQuester.Mac.Tools.MediaOptimizer;
using SIQuester.Mac.Tools.Replace;
using SIQuester.Mac.Tools.Validation;
using SIQuester.Mac.Views;
using SIQuester.ViewModel;
using System.Collections.Specialized;

namespace SIQuester.Mac.Tools;

/// <summary>
/// Opens tools which process the whole package.
/// </summary>
internal static class PackageTools
{
    /// <summary>
    /// Longer selected texts are not used as a search query.
    /// </summary>
    private const int MaxQueryLength = 100;

    /// <summary>
    /// The found element is shown after this time even if the main window has not become active.
    /// </summary>
    private static readonly TimeSpan MaxActivationTime = TimeSpan.FromMilliseconds(500);

    private static ValidationWindow? _validationWindow;
    private static ReplaceWindow? _replaceWindow;

    /// <summary>
    /// Opens the window which changes many questions at once.
    /// </summary>
    public static void OpenBulkEdit(QDocument document) =>
        ShowDialog(document, () => new BulkEditWindow { DataContext = new BulkEditViewModel(document, App.Current!.Services) });

    /// <summary>
    /// Checks the package. The window stays open while the document is being edited and is reused for other documents.
    /// </summary>
    public static void OpenValidation(QDocument document)
    {
        try
        {
            EditCommands.Flush();

            if (_validationWindow is { DataContext: ValidationViewModel current } opened)
            {
                if (current.Document != document || current.IsFile)
                {
                    current.ShowDocument(document);
                }

                opened.Activate();
                opened.FocusList();
                return;
            }

            var viewModel = new ValidationViewModel(document) { ShowInMainWindow = ShowInMainWindow };

            _validationWindow = new ValidationWindow { DataContext = viewModel };
            _validationWindow.Closed += (_, _) => _validationWindow = null;
            Show(_validationWindow, () => viewModel.Document);
        }
        catch (Exception exc)
        {
            MainViewModel.ShowError(exc);
        }
    }

    /// <summary>
    /// Opens the window which reduces the size of package media.
    /// </summary>
    public static void OpenMediaOptimizer(QDocument document) =>
        ShowDialog(document, () => new MediaOptimizerWindow { DataContext = new MediaOptimizerViewModel(document) });

    /// <summary>
    /// Finds and replaces texts. The window stays open while the document is being edited and is reused for other documents.
    /// </summary>
    public static void OpenReplace(QDocument document)
    {
        try
        {
            EditCommands.Flush();
            var query = GetSelectedText();

            if (_replaceWindow is { DataContext: ReplaceViewModel current } opened)
            {
                if (current.Document != document)
                {
                    current.ShowDocument(document);
                }

                current.Query = query ?? current.Query;
                opened.Activate();
                opened.FocusQuery();
                return;
            }

            var viewModel = new ReplaceViewModel(document) { Query = query ?? document.SearchText, ShowInMainWindow = ShowInMainWindow };

            _replaceWindow = new ReplaceWindow { DataContext = viewModel };
            _replaceWindow.Closed += (_, _) => _replaceWindow = null;
            Show(_replaceWindow, () => viewModel.Document);
        }
        catch (Exception exc)
        {
            MainViewModel.ShowError(exc);
        }
    }

    /// <summary>
    /// Can the film search be used: the answer is a text.
    /// </summary>
    public static bool CanFindFilm(IItemViewModel? node) =>
        node is QuestionViewModel { Model.Price: not Question.InvalidPrice } question && PackageTexts.HasTextAnswers(question.Parameters.AnswerType);

    /// <summary>
    /// Finds the film which is the answer of the question and adds its other titles to right answers.
    /// </summary>
    public static async void FindFilm(QDocument document, QuestionViewModel question)
    {
        try
        {
            EditCommands.Flush();
            string[] known = [.. question.Right];
            var answers = await FilmSearchWindow.AskAsync(Owner, known, document.Package.Model.Language, prepare: window => CloseWithDocument(window, () => document));

            // The main window is not always blocked, see ShowModalAsync
            if (answers != null && question.OwnerTheme?.Questions.Contains(question) == true && CanFindFilm(question))
            {
                // Answers changed in the meantime are not replaced by old ones
                DocumentCommands.Edit(document, () => AnswerVariantsOperation.Write(
                    question.Right,
                    question.Right.SequenceEqual(known) ? answers : [.. question.Right, .. answers.Except(known).Except(question.Right)]));
            }
        }
        catch (Exception exc)
        {
            MainViewModel.ShowError(exc);
        }
    }

    /// <summary>
    /// Main window if it is shown.
    /// </summary>
    private static Window? Owner => EditCommands.MainWindow is { IsVisible: true } window ? window : null;

    /// <summary>
    /// Gets a text selected in the main window: most likely the user wants to replace it.
    /// </summary>
    private static string? GetSelectedText() =>
        EditCommands.MainWindow?.FocusManager?.GetFocusedElement() is TextBox { SelectedText: { Length: > 0 and <= MaxQueryLength } text } && !text.Contains('\n') ? text : null;

    /// <summary>
    /// Activates the tab of the document and the main window and then shows an element.
    /// </summary>
    /// <remarks>
    /// An activated window returns the focus to its last control, and the element with this control becomes selected in the document.
    /// So the navigation must be the last.
    /// </remarks>
    private static void ShowInMainWindow(QDocument document, Action navigate)
    {
        if (App.Current?.MainWindow is not { } window)
        {
            navigate();
            return;
        }

        window.Activate(document);

        if (window.IsActive && HasFocus(window))
        {
            navigate();
            return;
        }

        var isExecuted = false;
        window.Activated += onActivated;
        window.Activate();
        DispatcherTimer.RunOnce(execute, MaxActivationTime); // The system can refuse to activate the window

        void onActivated(object? sender, EventArgs e) => Dispatcher.UIThread.Post(execute, DispatcherPriority.Background);

        void execute()
        {
            window.Activated -= onActivated;

            if (isExecuted)
            {
                return;
            }

            isExecuted = true;

            if (!HasFocus(window))
            {
                window.FocusManager?.Focus(null); // Otherwise the tool would get keys pressed in the main window
            }

            navigate();
        }
    }

    private static bool HasFocus(Window window) => (window.FocusManager?.GetFocusedElement() as Visual)?.FindAncestor<Window>() == window;

    private static async void ShowDialog(QDocument document, Func<ToolWindow> factory)
    {
        try
        {
            EditCommands.Flush();
            var window = factory();
            CloseWithDocument(window, () => document);
            window.Place(Owner, false);
            await window.ShowModalAsync(Owner);
        }
        catch (Exception exc)
        {
            MainViewModel.ShowError(exc);
        }
    }

    /// <summary>
    /// Shows a window which does not block the main one.
    /// </summary>
    private static void Show(ToolWindow window, Func<QDocument> getDocument)
    {
        CloseWithDocument(window, getDocument);
        window.Place(Owner, true);

        if (Owner is { } owner)
        {
            window.Show(owner);
        }
        else
        {
            window.Show();
        }
    }

    private static void CloseWithDocument(ToolWindow window, Func<QDocument> getDocument)
    {
        var documents = App.Current!.MainViewModel.DocList;

        void onDocumentsChanged(object? sender, NotifyCollectionChangedEventArgs e)
        {
            if (!documents.Contains(getDocument()))
            {
                window.Close();
            }
        }

        documents.CollectionChanged += onDocumentsChanged;
        window.Closed += (_, _) => documents.CollectionChanged -= onDocumentsChanged;
    }
}
