using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Helpers;
using SIQuester.ViewModel;
using SIQuester.ViewModel.PlatformSpecific;
using System.Windows.Input;

namespace SIQuester.Mac.Views.Editors;

/// <summary>
/// Commands of the content list. They act on selected items.
/// </summary>
public sealed partial class ContentItemsView
{
    /// <summary>
    /// Position after the current item, or the end of the list.
    /// </summary>
    internal int InsertIndex => _items == null ? 0 : Selection.Items is [.., var last] ? _items.IndexOf(last) + 1 : _items.Count;

    /// <summary>
    /// Can the item be removed. The only empty text always stays in the list.
    /// </summary>
    internal bool CanRemove(ContentItemViewModel item) => _items is { } items && (items.Count > 1 || !ContentOperations.IsBlank(item));

    internal void RemoveItem(ContentItemViewModel item)
    {
        if (_items != null)
        {
            ContentOperations.Remove(_items, [item]);
        }
    }

    /// <summary>
    /// Shows a picture in a separate window, plays a sound or a video, opens an HTML page.
    /// </summary>
    internal void Preview(ContentItemViewModel item)
    {
        switch (item.Model.Type)
        {
            case ContentTypes.Image:
                PictureWindow.Show(this, item);
                break;

            case ContentTypes.Audio or ContentTypes.Video:
                MediaPlayback.Play(item);
                break;

            case ContentTypes.Html:
                MediaPlayback.OpenInBrowser(item);
                break;
        }
    }

    /// <summary>
    /// Asks for a file and shows it instead of the current one.
    /// </summary>
    internal void ReplaceFile(ContentItemViewModel item)
    {
        if (_items?.OwnerDocument is not { } document || CollectionNames.TryGetCollectionName(item.Model.Type) is not { } storageName)
        {
            return;
        }

        if (PlatformManager.Instance.ShowMediaOpenUI(storageName, !document.Package.HasQualityControl, false) is [var file, ..]
            && ContentOperations.ReplaceFile(item, file) is { } newItem)
        {
            Reveal([newItem]);
        }
    }

    /// <summary>
    /// Writes an entered duration. It is applied to all selected items when the edited one is selected.
    /// </summary>
    internal void OnDurationEntered(ContentItemViewModel item, TimeSpan duration) =>
        ContentOperations.SetDuration(Selection.Contains(item) ? Selection.Items : [item], duration);

    /// <inheritdoc />
    public void Commit()
    {
        foreach (var view in panel.Items)
        {
            view.Commit();
        }

        _summary?.Commit();
    }

    /// <inheritdoc />
    bool ISelectionEditor.HasSelection => Selection.Count > 0;

    /// <inheritdoc />
    public void CopySelection() => ContentClipboard.Copy(Selection.Items);

    /// <inheritdoc />
    public void CutSelection()
    {
        CopySelection();
        DeleteSelection();
    }

    /// <inheritdoc />
    public void DeleteSelection()
    {
        if (_items != null)
        {
            ContentOperations.Remove(_items, Selection.Items);
        }
    }

    /// <summary>
    /// Inserts items from the clipboard after the selected ones.
    /// </summary>
    internal void PasteItems()
    {
        if (_items != null)
        {
            Reveal(ContentClipboard.Paste(_items, InsertIndex));
        }
    }

    /// <summary>
    /// Inserts copies of the selected items after them.
    /// </summary>
    internal void DuplicateSelection()
    {
        if (_items != null)
        {
            Reveal(ContentOperations.Transfer(Selection.Items, _items, InsertIndex, true));
        }
    }

    /// <summary>
    /// Executes a command of the toolbar for all selected items: the list itself knows only its current item.
    /// </summary>
    /// <returns>False when several items are not selected or the command does not depend on them.</returns>
    internal static bool TryExecuteForSelection(ContentItemsViewModel list, ICommand command)
    {
        if (Find(list) is not { Selection: { Count: > 1, Items: var selection } } view)
        {
            return false;
        }

        Action? action =
            command == list.RemoveItem ? view.DeleteSelection
            : command == list.MoveLeft ? () => ContentOperations.Shift(list, selection, false)
            : command == list.MoveRight ? () => ContentOperations.Shift(list, selection, true)
            : command == list.JoinWithNext ? () => ContentOperations.ToggleJoined(selection)
            : command == list.ChangePlacement ? () => ContentOperations.ToggleOral(selection)
            : command == list.CollapseMedia ? () => ContentOperations.Expand(selection, false)
            : command == list.ExpandMedia ? () => ContentOperations.Expand(selection, true)
            : command == list.ExportMedia ? () => MediaExporter.Export(selection)
            : null;

        if (action == null)
        {
            return false;
        }

        EditorUi.Execute(action);
        return true;
    }

    /// <summary>
    /// Inserts new items after the current one, or to the end of the list. Selects them if the list is shown.
    /// </summary>
    /// <param name="list">List to change.</param>
    /// <param name="insert">Inserts items at the provided position and returns them.</param>
    internal static void InsertAfterCurrent(ContentItemsViewModel list, Func<int, IReadOnlyList<ContentItemViewModel>> insert)
    {
        var view = Find(list);
        var position = list.CurrentPosition > -1 && list.CurrentPosition < list.Count ? list.CurrentPosition + 1 : list.Count;
        var added = insert(view?.InsertIndex ?? position);

        view?.Reveal(added);
    }

    /// <summary>
    /// Finds a shown editor of the list.
    /// </summary>
    private static ContentItemsView? Find(ContentItemsViewModel items) =>
        App.Current?.MainWindow?.FindDescendant<ContentItemsView>(view => view.Items == items && view.IsEffectivelyVisible);
}
