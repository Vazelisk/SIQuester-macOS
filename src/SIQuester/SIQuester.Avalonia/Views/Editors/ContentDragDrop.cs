using Avalonia;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using SIPackages;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Views.Tree;
using SIQuester.ViewModel;
using System.Runtime.CompilerServices;

namespace SIQuester.Mac.Views.Editors;

/// <summary>
/// Drags content items and accepts everything that can be dropped on a content list: items, files of the package, files from Finder.
/// </summary>
internal sealed class ContentDragDrop
{
    /// <summary>
    /// Items which are being dragged together with the key. Drop targets get only one of them.
    /// </summary>
    /// <remarks>
    /// The table does not keep its keys: otherwise the package of the last dragged frame would stay in memory after closing.
    /// </remarks>
    private static readonly ConditionalWeakTable<ContentItemViewModel, IReadOnlyList<ContentItemViewModel>> DraggedItems = [];

    private readonly ContentItemsView _view;

    private ContentPanel Panel => _view.ItemsPanel;

    public ContentDragDrop(ContentItemsView view)
    {
        _view = view;

        ItemDrag.SetTarget(view, GetDropPlace);
        DragDrop.SetAllowDrop(view, true);
        DragDrop.AddDragEnterHandler(view, OnFilesDragOver);
        DragDrop.AddDragOverHandler(view, OnFilesDragOver);
        DragDrop.AddDragLeaveHandler(view, (_, _) => Panel.ShowMark(null));
        DragDrop.AddDropHandler(view, OnFilesDrop);
    }

    #region Dragging

    /// <summary>
    /// Prepares dragging of all selected items.
    /// </summary>
    /// <param name="itemView">Item under the pointer.</param>
    /// <param name="e">Pointer event.</param>
    public void Prepare(ContentItemView itemView, PointerPressedEventArgs e)
    {
        var items = _view.Selection.Items;
        DraggedItems.AddOrUpdate(itemView.Item, items);
        ItemDrag.Prepare(itemView, itemView.Item, GetTitle(items), e);
    }

    /// <summary>
    /// Gets all items which are being dragged together with the provided one.
    /// </summary>
    public static IReadOnlyList<ContentItemViewModel> GetDraggedItems(ContentItemViewModel item) =>
        DraggedItems.TryGetValue(item, out var items) && items.Contains(item) ? items : [item];

    private static string GetTitle(IReadOnlyList<ContentItemViewModel> items) => items.Count == 1
        ? items[0].Model.Value.Length > 0 ? items[0].Model.Value.ReplaceLineEndings(" ") : ContentMenus.GetTypeName(items[0].Model.Type)
        : $"{items.Count} {Loc.T(Loc.Plural(items.Count, "элемент", "элемента", "элементов"), "items")}";

    #endregion

    #region Items

    private DropPlace? GetDropPlace(object data, Point point, bool isCopy)
    {
        if (_view.Items is not { } items || !_view.IsEffectivelyEnabled)
        {
            return null;
        }

        var position = _view.TranslatePoint(point, Panel) ?? point;
        var index = Panel.GetInsertIndex(position);

        switch (data)
        {
            case ContentItemViewModel item:
                var dragged = GetDraggedItems(item);

                if (dragged.Any(content => !ContentOperations.CanContain(items, content.Model.Type)))
                {
                    return null;
                }

                if (!isCopy && item.Owner == items && IsSamePlace(items, dragged, index))
                {
                    return new DropPlace(default, () => { });
                }

                return CreatePlace(() => _view.Reveal(ContentOperations.Transfer(dragged, items, index, isCopy)));

            case MediaItemViewModel media when CollectionNames.TryGetContentType(media.Type) is { } contentType && ContentOperations.CanContain(items, contentType):
                return CreatePlace(() => ContentCommands.UseFile(items.OwnerDocument!, media, file => _view.Reveal(ContentOperations.AddPackageFiles(items, index, [file]))));

            default:
                return null;
        }

        DropPlace CreatePlace(Action drop)
        {
            if (!items.IsTopLevel)
            {
                // The content of an answer option is replaced
                return new DropPlace(new Rect(_view.Bounds.Size), drop, true);
            }

            var mark = Panel.GetInsertMark(index, position);
            return new DropPlace(mark.Translate(Panel.TranslatePoint(default, _view) ?? default), drop);
        }
    }

    /// <summary>
    /// Will the order stay the same after the items are moved.
    /// </summary>
    private static bool IsSamePlace(ContentItemsViewModel items, IReadOnlyList<ContentItemViewModel> dragged, int index)
    {
        var first = items.IndexOf(dragged[0]);
        return index >= first && index <= first + dragged.Count && dragged.Select(items.IndexOf).SequenceEqual(Enumerable.Range(first, dragged.Count));
    }

    #endregion

    #region Files

    /// <summary>
    /// Gets dragged media files. Packages are opened by the main window.
    /// </summary>
    private static string[] GetFiles(DragEventArgs e)
    {
        var files = e.DataTransfer.TryGetFiles()?.Select(file => file.TryGetLocalPath()).OfType<string>().ToArray() ?? [];
        return MediaFiles.HasMedia(files) && !files.Any(file => Path.GetExtension(file).Equals(".siq", StringComparison.OrdinalIgnoreCase)) ? files : [];
    }

    /// <summary>
    /// Can the dragged data be added to the question: media files, or a picture which has no file, e.g. from a browser.
    /// </summary>
    private static bool CanDrop(DragEventArgs e) =>
        GetFiles(e).Length > 0 || (!e.DataTransfer.Contains(DataFormat.File) && e.DataTransfer.Contains(DataFormat.Bitmap));

    private void OnFilesDragOver(object? sender, DragEventArgs e)
    {
        if (_view.Items is not { } items || !_view.IsEffectivelyEnabled || !CanDrop(e))
        {
            return;
        }

        var position = e.GetPosition(Panel);
        Panel.ShowMark(items.IsTopLevel ? Panel.GetInsertMark(Panel.GetInsertIndex(position), position) : null);

        e.DragEffects = DragDropEffects.Copy;
        e.Handled = true;
    }

    private void OnFilesDrop(object? sender, DragEventArgs e)
    {
        Panel.ShowMark(null);

        if (_view.Items is not { } items || !_view.IsEffectivelyEnabled || !CanDrop(e))
        {
            return;
        }

        var files = GetFiles(e);
        var picture = files.Length == 0 ? e.DataTransfer.TryGetBitmap() : null; // Available only until the end of the event
        var index = Panel.GetInsertIndex(e.GetPosition(Panel));
        e.Handled = true;

        // Posted: the drag operation must be finished before a message can be shown
        Dispatcher.UIThread.Post(() => EditorUi.Execute(() =>
        {
            using (picture)
            {
                _view.Reveal(ContentOperations.AddFiles(items, index, picture == null ? files : [MediaFiles.SavePicture(picture)]));
            }
        }));
    }

    #endregion
}
