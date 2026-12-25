using Avalonia.Threading;
using SIQuester.Mac.Tools.MediaOptimizer;
using SIQuester.Mac.Views;
using SIQuester.ViewModel;
using System.ComponentModel;

namespace SIQuester.Mac.Tools.Validation;

/// <summary>
/// Shows elements found by package tools in the document.
/// </summary>
internal static class DocumentNavigator
{
    /// <summary>
    /// Gets an action which selects the element: a package item, a content item or a media file.
    /// </summary>
    /// <param name="document">Document which contains the element.</param>
    /// <param name="element">Element to show.</param>
    /// <param name="takesFocus">The user is going to correct the found item. Otherwise the focus stays, for example, in the list of files.</param>
    /// <returns>Null if the element has been removed from the document.</returns>
    public static Action? GetNavigation(QDocument document, object? element, bool takesFocus = false) => element switch
    {
        ContentItemViewModel { Owner: { } owner } item when IsActual(document, owner.Owner) => () => ShowItem(document, owner, item, takesFocus),
        IItemViewModel node when IsActual(document, node) => () => document.Navigate.Execute(node),
        MediaFile file when file.Storage.Files.Contains(file.Item) => () => document.NavigateToStorageItem(file.Storage, file.Item),
        _ => null
    };

    /// <summary>
    /// Selects the content item inside its question.
    /// </summary>
    /// <remarks>
    /// The question becomes active later if its theme has to be expanded. Then the document view moves the focus to the question,
    /// and only after that something can be selected inside it.
    /// </remarks>
    private static void ShowItem(QDocument document, ContentItemsViewModel owner, ContentItemViewModel item, bool takesFocus)
    {
        var node = owner.Owner;

        if (document.ActiveNode == node)
        {
            select();
        }
        else
        {
            document.PropertyChanged += onPropertyChanged;
        }

        document.Navigate.Execute(node);

        void onPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(QDocument.ActiveNode))
            {
                document.PropertyChanged -= onPropertyChanged;
                select();
            }
        }

        void select() => Dispatcher.UIThread.Post(() =>
        {
            if (document.ActiveNode == node)
            {
                document.ActiveItem = owner;
                owner.CurrentItem = item;

                if (takesFocus)
                {
                    // The item looks like the one being edited. If the keyboard worked with the question, Backspace would delete it completely
                    DocumentCommands.GetShownView()?.FocusItem(item);
                }
            }
        }, DispatcherPriority.Background);
    }

    /// <summary>
    /// Does the item still belong to the document.
    /// </summary>
    private static bool IsActual(QDocument document, IItemViewModel item)
    {
        var root = item;

        while (root.Owner != null)
        {
            root = root.Owner;
        }

        return root == document.Package;
    }
}
