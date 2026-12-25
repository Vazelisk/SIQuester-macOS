using Avalonia;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using SIPackages;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tools.MediaOptimizer;
using SIQuester.Mac.Views.Editors;
using SIQuester.Model;
using SIQuester.ViewModel;
using System.ComponentModel;
using CoreStrings = SIQuester.ViewModel.Properties.Resources;

namespace SIQuester.Mac.Views.Sidebar;

/// <summary>
/// Shows files of one media category and allows to manage them.
/// </summary>
public sealed partial class MediaStorageView : UserControl
{
    /// <summary>
    /// Maximum sizes of a package in megabytes accepted by the game server: usual and with quality control.
    /// </summary>
    private const int PackageSizeLimit = 100;
    private const int QualityPackageSizeLimit = 150;

    private MediaStorageViewModel? _storage;
    private QDocument? _document;
    private MediaFileList? _files;
    private bool _isAttached;
    private bool _isUpdating;

    /// <summary>
    /// The user works in the list which is being updated.
    /// </summary>
    private bool _hadFocus;

    /// <summary>
    /// Media category to the icon of the button which opens a file.
    /// </summary>
    public static IValueConverter OpenIcon { get; } = new FuncValueConverter<string?, Geometry?>(type =>
        EditorUi.GetGeometry(type == CollectionNames.HtmlStorageName ? "app_html" : "app_play"));

    /// <summary>
    /// Selected files in the order of the list.
    /// </summary>
    private IReadOnlyList<MediaItemViewModel> SelectedFiles =>
        [.. list.Selection.SelectedIndexes.Order().Select(index => list.Items[index]).OfType<MediaFileItem>().Select(item => item.File)];

    public MediaStorageView()
    {
        InitializeComponent();

        addButton.Click += (_, _) => AddFiles();
        directionButton.Click += (_, _) => ChangeDirection();
        sortBox.SelectionChanged += (_, _) => _storage?.SortField = sortBox.SelectedIndex == 1 ? MediaSortField.Size : MediaSortField.Name;
        unusedButton.IsCheckedChanged += (_, _) => _files?.IsUnusedOnly = unusedButton.IsChecked == true;

        list.SelectionChanged += (_, _) => OnSelectionChanged();
        list.AddHandler(PointerPressedEvent, OnListPointerPressed, RoutingStrategies.Bubble, true);
        list.AddHandler(KeyDownEvent, OnListKeyDown, RoutingStrategies.Tunnel); // The list uses Space and Enter for selection
        list.DoubleTapped += OnListDoubleTapped;
        filterBox.AddHandler(KeyDownEvent, OnFilterKeyDown, RoutingStrategies.Tunnel);

        var menu = new DocumentMenuFlyout { Placement = PlacementMode.Pointer };
        menu.Opening += (_, _) => menu.Add(CreateMenu());
        list.ContextFlyout = menu;

        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DragLeaveEvent, (_, _) => dropMark.Classes.Remove("active"));
        AddHandler(DragDrop.DropEvent, OnDrop);
    }

    #region Data

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        Update();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _isAttached = true;
        Update();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _isAttached = false;
        dropMark.Classes.Remove("active");
        Update();
    }

    /// <summary>
    /// Connects the view to the storage while it is visible.
    /// </summary>
    private void Update()
    {
        var storage = _isAttached ? DataContext as MediaStorageViewModel : null;

        if (_storage == storage)
        {
            return;
        }

        if (_storage != null)
        {
            _storage.PropertyChanged -= Storage_PropertyChanged;
            _files?.Detach();
        }

        _storage = storage;
        _document = this.FindAncestor<SidePanelView>()?.DataContext as QDocument;

        if (storage == null || _document == null)
        {
            return;
        }

        storage.PropertyChanged += Storage_PropertyChanged;

        if (_files == null)
        {
            _files = new MediaFileList(_document, storage);
            _files.Updating += OnFilesUpdating;
            _files.Updated += OnFilesUpdated;
        }

        sortBox.SelectedIndex = storage.SortField == MediaSortField.Size ? 1 : 0;
        ShowDirection();

        _files.Attach();
        list.ItemsSource = _files.Items;

        // The file could be selected by a command of a question or of the statistics before the list was shown
        ShowCurrentFile();
    }

    private void Storage_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MediaStorageViewModel.CurrentFile) && !_isUpdating)
        {
            ShowCurrentFile();
        }
        else if (e.PropertyName == nameof(MediaStorageViewModel.SortDirection))
        {
            ShowDirection();
        }
    }

    /// <summary>
    /// Selects the current file of the storage and scrolls to it.
    /// </summary>
    private void ShowCurrentFile()
    {
        if (_storage is not { CurrentFile: { } file } storage || _files == null)
        {
            return;
        }

        _files.Flush();

        if (storage.Files.Contains(file) && _files.Find(file) == null)
        {
            // The file is hidden by filters
            storage.Filter = "";
            unusedButton.IsChecked = false;
        }

        // Posted: the list could be not updated or measured yet
        Dispatcher.UIThread.Post(() =>
        {
            if (_files?.Find(file) is { } item)
            {
                list.SelectedItem = item;
                list.ScrollIntoView(item);
            }
        }, DispatcherPriority.Background);
    }

    private void OnSelectionChanged()
    {
        if (_isUpdating || _storage == null)
        {
            return;
        }

        _isUpdating = true;

        try
        {
            _storage.CurrentFile = (list.SelectedItem as MediaFileItem)?.File;
        }
        finally
        {
            _isUpdating = false;
        }
    }

    private void OnFilesUpdating()
    {
        _isUpdating = true;
        _hadFocus = list.IsKeyboardFocusWithin;
    }

    private void OnFilesUpdated()
    {
        if (_storage is not { } storage || _document is not { } document || _files is not { } files)
        {
            return;
        }

        if (files.Find(storage.CurrentFile) is { } item && !list.Selection.SelectedItems.Contains(item))
        {
            list.SelectedItem = item;
        }

        _isUpdating = false;

        var count = storage.Files.Count;
        var visibleCount = files.Items.Count;

        emptyText.IsVisible = visibleCount == 0;
        emptyText.Text = count > 0
            ? Loc.T("Нет подходящих файлов", "No matching files")
            : Loc.T("Здесь пока нет файлов. Нажмите «Добавить» или перетащите их из Finder", "There are no files yet. Press \"Add\" or drop them here from Finder");

        var countText = Loc.IsRussian ? $"{count} {Loc.Plural(count, "файл", "файла", "файлов")}" : $"{count} files";
        var shownText = visibleCount < count ? $" ({Loc.T("показано", "shown")}: {visibleCount})" : "";
        storageSizeText.Text = $"{countText}{shownText}, {FileSize.Format(files.TotalSize)}";

        ShowPackageSize(document);

        if (_hadFocus)
        {
            RestoreFocus();
        }
    }

    private void ShowPackageSize(QDocument document)
    {
        var size = MediaFileList.GetDocumentMediaSize(document);
        var limit = document.Package.HasQualityControl ? QualityPackageSizeLimit : PackageSizeLimit;
        var isLimited = document.Package.HasQualityControl || AppSettings.Default.CheckFileSize;
        var isExceeded = isLimited && size > limit * 1024L * 1024;

        packageSizeText.Text = $"{Loc.T("Всё медиа пакета", "All package media")}: {FileSize.Format(size)}"
            + (isLimited ? $" {Loc.T("из", "of")} {limit} {Loc.T("МБ", "MB")}" : "");

        packageSizeText[!TextBlock.ForegroundProperty] = this.GetResourceObservable(isExceeded ? "ErrorBrush" : "SecondaryForegroundBrush").ToBinding();
        ToolTip.SetTip(packageSizeText, isExceeded ? string.Format(CoreStrings.FileSizeLimitExceed, limit) : null);
    }

    #endregion

    #region Sorting

    private void ChangeDirection() =>
        _storage?.SortDirection = _storage.SortDirection == SortDirection.Ascending ? SortDirection.Descending : SortDirection.Ascending;

    private void ShowDirection()
    {
        var isDescending = _storage?.SortDirection == SortDirection.Descending;
        directionIcon.Data = EditorUi.GetGeometry(isDescending ? "app_down" : "app_up");
        ToolTip.SetTip(directionButton, isDescending ? CoreStrings.Descending : CoreStrings.Ascending);
    }

    #endregion

    #region Dragging

    private void OnListPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.Source is not Visual source || source.FindAncestor<ListBoxItem>() is not { DataContext: MediaFileItem item } container)
        {
            return;
        }

        if (!container.IsSelected && source.FindAncestor<Button>() != null)
        {
            list.SelectedItem = item; // A pressed button does not select its row itself
        }

        ItemDrag.Prepare(container, item.File, item.Name, e);
    }

    private void OnDragOver(object? sender, DragEventArgs e)
    {
        var canDrop = DocumentFileDrop.GetFiles(e).Count > 0;
        dropMark.Classes.Set("active", canDrop);

        if (canDrop)
        {
            e.DragEffects = DragDropEffects.Copy;
            e.Handled = true;
        }
    }

    private void OnDrop(object? sender, DragEventArgs e)
    {
        dropMark.Classes.Remove("active");
        var files = DocumentFileDrop.GetFiles(e);

        if (files.Count > 0)
        {
            e.Handled = true;

            // Posted: the drag operation must be finished before a message can be shown
            Dispatcher.UIThread.Post(() => AddFiles(files));
        }
    }

    #endregion
}
