using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tools.Frames.Views;
using SIQuester.ViewModel;
using System.Collections.Specialized;
using System.Runtime.CompilerServices;

namespace SIQuester.Mac.Tools.Frames;

/// <summary>
/// Opens the tool which takes frames from films and creates questions from them.
/// </summary>
internal static class FrameGrabber
{
    /// <summary>
    /// Films stay here when the window is closed by accident: selection of frames takes a lot of time.
    /// </summary>
    private static readonly ConditionalWeakTable<App, FrameGrabberViewModel> ViewModels = [];

    private static FrameGrabberWindow? _window;

    /// <summary>
    /// Number of films in the opened window whose frames have been selected but not added to the package.
    /// </summary>
    public static int UnusedFilmCount => _window?.DataContext is FrameGrabberViewModel viewModel ? viewModel.Films.Count(film => film.CanBeAdded) : 0;

    /// <summary>
    /// Opens the window from the main menu. A suitable place for questions is selected automatically.
    /// </summary>
    /// <param name="document">Document which gets questions.</param>
    public static void Open(QDocument document) => Open(document, document.ActiveNode, false);

    /// <summary>
    /// Opens the window from the menu of a question or a theme.
    /// </summary>
    /// <param name="document">Document which gets questions.</param>
    /// <param name="node">Question which gets frames or theme for new questions.</param>
    public static void Open(QDocument document, IItemViewModel? node) => Open(document, node, true);

    /// <summary>
    /// Opens the window or activates the opened one.
    /// </summary>
    private static void Open(QDocument document, IItemViewModel? node, bool isChosen)
    {
        try
        {
            EditCommands.Flush();

            if (_window is { DataContext: FrameGrabberViewModel current } opened)
            {
                current.SetDocument(document, node, isChosen);
                opened.Activate();
                return;
            }

            var viewModel = ViewModels.GetValue(App.Current!, _ => new FrameGrabberViewModel());
            viewModel.SetDocument(document, node, isChosen);
            Show(new FrameGrabberWindow(viewModel), viewModel);
        }
        catch (Exception exc)
        {
            MainViewModel.ShowError(exc);
        }
    }

    /// <summary>
    /// Shows the window which does not block the main one. It is closed together with its document.
    /// </summary>
    private static void Show(FrameGrabberWindow window, FrameGrabberViewModel viewModel)
    {
        var documents = App.Current!.MainViewModel.DocList;

        void onDocumentsChanged(object? sender, NotifyCollectionChangedEventArgs e)
        {
            if (viewModel.Document is { } document && !documents.Contains(document))
            {
                window.Close();
            }
        }

        // The user sees in the main window what has been added
        void onAdded(QuestionViewModel question) => viewModel.Document?.Navigate.Execute(question);

        documents.CollectionChanged += onDocumentsChanged;
        viewModel.Added += onAdded;

        window.Closed += (_, _) =>
        {
            documents.CollectionChanged -= onDocumentsChanged;
            viewModel.Added -= onAdded;
            _window = null;
        };

        _window = window;
        var owner = EditCommands.MainWindow is { IsVisible: true } main ? main : null;
        window.Place(owner, false);

        if (owner != null)
        {
            window.Show(owner);
        }
        else
        {
            window.Show();
        }
    }
}
