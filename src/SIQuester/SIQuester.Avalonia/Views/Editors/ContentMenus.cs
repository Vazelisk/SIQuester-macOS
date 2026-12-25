using Avalonia.Controls;
using Avalonia.Input;
using SIPackages.Core;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services;
using SIQuester.Properties;
using SIQuester.ViewModel;
using SIQuester.ViewModel.Helpers;
using VmResources = SIQuester.ViewModel.Properties.Resources;

namespace SIQuester.Mac.Views.Editors;

/// <summary>
/// Creates context menus of question content. Menus are created every time they are opened.
/// </summary>
internal static class ContentMenus
{
    /// <summary>
    /// Media types in the order of the original editor: type, "add" command name, icon.
    /// </summary>
    private static readonly (string type, string name, string icon)[] MediaTypes =
    [
        (ContentTypes.Image, Resources.AddImage, "app_image"),
        (ContentTypes.Audio, Resources.AddAudio, "app_audio"),
        (ContentTypes.Video, Resources.AddVideo, "app_video"),
        (ContentTypes.Html, Resources.AddHtml, "app_html"),
    ];

    /// <summary>
    /// Gets a localized name of a content type.
    /// </summary>
    public static string GetTypeName(string type) => type == ContentTypes.Text ? VmResources.Text : OptionLists.GetName(OptionLists.MediaTypes, type);

    /// <summary>
    /// Creates a menu which adds content.
    /// </summary>
    public static MenuFlyout CreateAddMenu(ContentItemsView view)
    {
        var menu = new MenuFlyout();

        foreach (var item in CreateAddItems(view))
        {
            menu.Items.Add(item);
        }

        menu.Items.Add(new Separator());
        menu.Items.Add(CreatePasteItem(view));
        return menu;
    }

    private static IEnumerable<Control> CreateAddItems(ContentItemsView view)
    {
        if (view.Items is not { OwnerDocument: { } document } items)
        {
            yield break;
        }

        yield return EditorUi.CreateMenuItem(Resources.AddText, () => items.AddText.Execute(null), "app_text");

        if (items.IsTopLevel)
        {
            yield return EditorUi.CreateMenuItem(Resources.AddOral, () => items.AddVoice.Execute(null), "app_message");
        }

        foreach (var (type, name, icon) in MediaTypes)
        {
            if (ContentOperations.CanContain(items, type))
            {
                yield return EditorUi.CreateSubmenu(name, MediaPicker.CreateItems(items, type, document), icon);
            }
        }
    }

    /// <remarks>
    /// Files and pictures are pasted by the main window, as with the keyboard.
    /// </remarks>
    private static MenuItem CreatePasteItem(ContentItemsView view)
    {
        Action paste = ContentClipboard.HasItems() ? view.PasteItems : () => App.Current?.MainWindow?.Paste();
        return EditorUi.CreateMenuItem(Resources.Paste, paste, "app_paste", PlatformKeys.Command(Key.V), ContentClipboard.CanPaste());
    }

    /// <summary>
    /// Creates a menu for the selected items.
    /// </summary>
    /// <param name="view">List with a selection.</param>
    /// <param name="itemView">Item under the pointer.</param>
    public static MenuFlyout CreateItemMenu(ContentItemsView view, ContentItemView itemView)
    {
        var items = view.Items!;
        var item = itemView.Item;
        var selection = view.Selection.Items;
        var isSingle = selection.Count == 1;
        var type = item.Model.Type;
        var isMedia = ContentOperations.IsMedia(type);
        var groups = new List<IEnumerable<Control>>();

        if (isSingle && isMedia && !itemView.IsMissing)
        {
            groups.Add([CreatePreviewItem(view, itemView)]);
        }

        if (items.IsTopLevel)
        {
            groups.Add(CreatePropertyItems(view, itemView, selection));
        }

        groups.Add(
        [
            EditorUi.CreateSubmenu(Resources.Add, CreateAddItems(view), "app_add"),
            .. CreateOrderItems(items, selection)
        ]);

        groups.Add(
        [
            EditorUi.CreateMenuItem(Resources.Cut, view.CutSelection, "app_cut", PlatformKeys.Command(Key.X)),
            EditorUi.CreateMenuItem(Resources.Copy, view.CopySelection, "app_copy", PlatformKeys.Command(Key.C)),
            CreatePasteItem(view),
            .. items.IsTopLevel ? [EditorUi.CreateMenuItem(Loc.T("Дублировать", "Duplicate"), view.DuplicateSelection, null, PlatformKeys.Command(Key.D))] : Array.Empty<Control>()
        ]);

        if (isMedia)
        {
            groups.Add(CreateMediaItems(view, itemView, selection));
        }

        groups.Add(
        [
            EditorUi.CreateMenuItem(Resources.Delete, view.DeleteSelection, "app_delete", new KeyGesture(Key.Back), selection.Any(view.CanRemove))
        ]);

        return CreateMenu(groups);
    }

    private static MenuFlyout CreateMenu(IEnumerable<IEnumerable<Control>> groups)
    {
        var menu = new MenuFlyout();

        foreach (var group in groups.Select(group => group.ToArray()).Where(group => group.Length > 0))
        {
            if (menu.Items.Count > 0)
            {
                menu.Items.Add(new Separator());
            }

            foreach (var item in group)
            {
                menu.Items.Add(item);
            }
        }

        return menu;
    }

    private static MenuItem CreatePreviewItem(ContentItemsView view, ContentItemView itemView) => itemView.Item.Model.Type switch
    {
        ContentTypes.Image => EditorUi.CreateMenuItem(Loc.T("Посмотреть", "View"), () => view.Preview(itemView.Item), "app_search", new KeyGesture(Key.Space)),
        ContentTypes.Html => EditorUi.CreateMenuItem(Loc.T("Открыть в браузере", "Open in browser"), () => view.Preview(itemView.Item), "app_html", new KeyGesture(Key.Space)),
        _ => EditorUi.CreateMenuItem(Loc.T("Воспроизвести", "Play"), () => view.Preview(itemView.Item), "app_play", new KeyGesture(Key.Space))
    };

    /// <summary>
    /// Duration, joining, placement.
    /// </summary>
    private static IEnumerable<Control> CreatePropertyItems(ContentItemsView view, ContentItemView itemView, IReadOnlyList<ContentItemViewModel> selection)
    {
        var item = itemView.Item;

        yield return EditorUi.CreateSubmenu(Resources.Duration, CreateDurationItems(view, itemView, selection), "app_time");

        yield return EditorUi.CreateMenuItem(
            ContentOperations.IsJoined(selection) ? Resources.UnlinkFromNext
                : selection.Count > 1 ? Loc.T("Играть одновременно", "Play together")
                : Loc.T("Играть одновременно со следующим", "Play together with the next one"),
            () => ContentOperations.ToggleJoined(selection),
            "app_layer",
            null,
            selection.Count > 1 || item != view.Items![^1] || !item.Model.WaitForFinish);

        if (item.Model.Type == ContentTypes.Text)
        {
            yield return EditorUi.CreateMenuItem(Resources.ToggleToOralAndBack, () => ContentOperations.ToggleOral(selection), "app_message");
        }
        else if (ContentOperations.GetPlacements(item.Model.Type) is [var placement, ..] && item.Model.Placement != placement)
        {
            yield return EditorUi.CreateMenuItem(
                Loc.T("Исправить размещение", "Fix placement"),
                () => ContentOperations.SetPlacement([item], placement),
                "app_warning");
        }
    }

    private static IEnumerable<Control> CreateDurationItems(ContentItemsView view, ContentItemView itemView, IReadOnlyList<ContentItemViewModel> selection)
    {
        var items = view.Items!;
        var duration = itemView.Item.Model.Duration;

        yield return EditorUi.CreateMenuItem(Loc.T("Изменить…", "Change…"), () => itemView.EditDuration(), "app_edit", new KeyGesture(Key.Enter));

        if (duration > TimeSpan.Zero)
        {
            var text = DurationText.FormatWithUnits(duration);

            if (selection.Count > 1)
            {
                yield return EditorUi.CreateMenuItem(
                    string.Format(Loc.T("{0} для выделенных элементов", "{0} for selected items"), text),
                    () => ContentOperations.SetDuration(selection, duration));
            }

            var sameType = items.Where(content => content.Model.Type == itemView.Item.Model.Type).ToArray();

            if (sameType.Length > 1 && sameType.Length < items.Count && itemView.Item.Model.Type == ContentTypes.Image)
            {
                yield return EditorUi.CreateMenuItem(
                    string.Format(Loc.T("{0} для всех изображений вопроса", "{0} for all images of the question"), text),
                    () => ContentOperations.SetDuration(sameType, duration));
            }

            if (items.Count > 1)
            {
                yield return EditorUi.CreateMenuItem(
                    string.Format(Loc.T("{0} для всех элементов вопроса", "{0} for all items of the question"), text),
                    () => ContentOperations.SetDuration([.. items], duration));
            }
        }

        if (selection.Any(content => content.Model.Duration > TimeSpan.Zero))
        {
            yield return EditorUi.CreateMenuItem(
                Loc.T("Убрать (выбирает игра)", "Remove (selected by the game)"),
                () => ContentOperations.SetDuration(selection, TimeSpan.Zero),
                "app_delete");
        }
    }

    /// <summary>
    /// Moving of selected items, sorting of selected items or of the whole question.
    /// </summary>
    private static IEnumerable<Control> CreateOrderItems(ContentItemsViewModel items, IReadOnlyList<ContentItemViewModel> selection)
    {
        if (items.Count < 2)
        {
            yield break;
        }

        yield return EditorUi.CreateMenuItem(
            Resources.MoveLeft,
            () => ContentOperations.Shift(items, selection, false),
            "app_left",
            new KeyGesture(Key.Left, KeyModifiers.Alt),
            items.IndexOf(selection[0]) > 0);

        yield return EditorUi.CreateMenuItem(
            Resources.MoveRight,
            () => ContentOperations.Shift(items, selection, true),
            "app_right",
            new KeyGesture(Key.Right, KeyModifiers.Alt),
            items.IndexOf(selection[^1]) < items.Count - 1);

        // A single selected item means that the user is speaking about the whole sequence
        var sorted = selection.Count > 1 ? selection : [.. items];

        yield return EditorUi.CreateSubmenu(
            Loc.T("Порядок", "Order"),
            [
                EditorUi.CreateMenuItem(Loc.T("По имени файла", "By file name"), () => Arrange(sorted.OrderBy(item => item.Model.Value, FileNameComparer.Instance))),
                EditorUi.CreateMenuItem(Loc.T("Обратный", "Reversed"), () => Arrange(sorted.Reverse()))
            ],
            "app_sort");

        // Sorted items take the same places
        void Arrange(IEnumerable<ContentItemViewModel> order)
        {
            var queue = new Queue<ContentItemViewModel>(order);
            ContentOperations.Arrange(items, [.. items.Select(item => sorted.Contains(item) ? queue.Dequeue() : item)]);
        }
    }

    private static IEnumerable<Control> CreateMediaItems(ContentItemsView view, ContentItemView itemView, IReadOnlyList<ContentItemViewModel> selection)
    {
        var item = itemView.Item;

        yield return EditorUi.CreateMenuItem(
            item.IsExpanded ? Resources.CollapseMedia : Resources.ExpandMedia,
            () => ContentOperations.Expand(selection, !item.IsExpanded),
            item.IsExpanded ? "app_collapsed" : "app_expanded");

        if (selection.Count == 1)
        {
            yield return EditorUi.CreateMenuItem(Loc.T("Заменить файл…", "Replace file…"), () => view.ReplaceFile(item), "mac_folder");
        }

        yield return EditorUi.CreateMenuItem(
            Resources.ExportMediaCommand,
            () => MediaExporter.Export(selection),
            "app_export",
            null,
            selection.Any(MediaExporter.CanExport));

        if (selection.Count == 1 && item.Model.IsRef)
        {
            yield return EditorUi.CreateMenuItem(Resources.NavigateToFile, () => NavigateToFile(item), "app_right", null, !itemView.IsMissing);
        }
        else if (selection.Count == 1)
        {
            yield return EditorUi.CreateMenuItem(Resources.OpenLink, () => MediaPlayback.ExternalOpener(item.Model.Value), "app_right");
        }
    }

    /// <summary>
    /// Shows the file in the side panel.
    /// </summary>
    private static void NavigateToFile(ContentItemViewModel item)
    {
        if (item.Owner is { } list)
        {
            list.CurrentItem = item;
            list.NavigateToFile.Execute(null);
        }
    }
}
