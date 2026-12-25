using Avalonia.Threading;
using SIQuester.ViewModel;
using SIQuester.ViewModel.Helpers;
using System.Collections.Specialized;
using System.ComponentModel;

namespace SIQuester.Mac.Views.Sidebar;

/// <summary>
/// Files of a media storage prepared for the view: filtered, sorted, with sizes and usage. Follows all changes of the document.
/// </summary>
internal sealed class MediaFileList
{
    private readonly QDocument _document;
    private readonly MediaStorageViewModel _storage;
    private Dictionary<MediaItemViewModel, MediaFileItem> _items = [];
    private bool _isUnusedOnly;
    private bool _isAttached;
    private bool _isUpdateScheduled;

    /// <summary>
    /// Visible files.
    /// </summary>
    public SideCollection<MediaFileItem> Items { get; } = [];

    /// <summary>
    /// Raised before the list is updated.
    /// </summary>
    public event Action? Updating;

    /// <summary>
    /// Raised after the list has been updated.
    /// </summary>
    public event Action? Updated;

    /// <summary>
    /// Show only the files which are not used in the package.
    /// </summary>
    public bool IsUnusedOnly
    {
        get => _isUnusedOnly;
        set
        {
            _isUnusedOnly = value;
            ScheduleUpdate();
        }
    }

    /// <summary>
    /// Total size of all files of the storage in bytes.
    /// </summary>
    public long TotalSize { get; private set; }

    public MediaFileList(QDocument document, MediaStorageViewModel storage)
    {
        _document = document;
        _storage = storage;
    }

    /// <summary>
    /// Starts following the document.
    /// </summary>
    public void Attach()
    {
        _storage.Files.CollectionChanged += OnFilesChanged;
        _storage.PropertyChanged += OnStorageChanged;
        _document.OperationsManager.Changed += ScheduleUpdate;
        _isAttached = true;
        Update();
    }

    /// <summary>
    /// Stops following the document. The list keeps its content, so the view looks the same when it is shown again.
    /// </summary>
    public void Detach()
    {
        _storage.Files.CollectionChanged -= OnFilesChanged;
        _storage.PropertyChanged -= OnStorageChanged;
        _document.OperationsManager.Changed -= ScheduleUpdate;
        _isAttached = false;
    }

    /// <summary>
    /// Shows the changes which have been already made in the document but wait for their turn to be shown.
    /// </summary>
    public void Flush()
    {
        if (_isUpdateScheduled)
        {
            Update();
        }
    }

    /// <summary>
    /// Finds a visible item of the file.
    /// </summary>
    public MediaFileItem? Find(MediaItemViewModel? file) =>
        file != null && _items.TryGetValue(file, out var item) && Items.Contains(item) ? item : null;

    private void OnFilesChanged(object? sender, NotifyCollectionChangedEventArgs e) => ScheduleUpdate();

    private void OnStorageChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MediaStorageViewModel.Filter) or nameof(MediaStorageViewModel.SortField) or nameof(MediaStorageViewModel.SortDirection))
        {
            ScheduleUpdate();
        }
    }

    /// <summary>
    /// Merges a burst of changes to one update.
    /// </summary>
    private void ScheduleUpdate()
    {
        if (!_isUpdateScheduled)
        {
            _isUpdateScheduled = true;
            Dispatcher.UIThread.Post(Update, DispatcherPriority.Background);
        }
    }

    private void Update()
    {
        _isUpdateScheduled = false;

        if (!_isAttached)
        {
            return; // The view has been hidden while the update was waiting
        }

        var usage = MediaUsage.Collect(_document);
        var items = new Dictionary<MediaItemViewModel, MediaFileItem>(_storage.Files.Count);
        var visibleItems = new List<MediaFileItem>();
        var totalSize = 0L;

        foreach (var file in _storage.Files)
        {
            var item = items[file] = _items.GetValueOrDefault(file) ?? new MediaFileItem(file);
            item.Update(usage, GetSize(_storage, file));
            totalSize += item.Size;

            if ((!_isUnusedOnly || !item.IsUsed) && item.Name.Contains(_storage.Filter, StringComparison.CurrentCultureIgnoreCase))
            {
                visibleItems.Add(item);
            }
        }

        IEnumerable<MediaFileItem> sortedItems = _storage.SortField == MediaSortField.Size
            ? visibleItems.OrderBy(item => item.Size).ThenBy(item => item.Name, FileNameComparer.Instance)
            : visibleItems.OrderBy(item => item.Name, FileNameComparer.Instance);

        Updating?.Invoke();
        _items = items;
        Items.Update([.. _storage.SortDirection == SortDirection.Descending ? sortedItems.Reverse() : sortedItems]);
        TotalSize = totalSize;
        Updated?.Invoke();
    }

    private static long GetSize(MediaStorageViewModel storage, MediaItemViewModel file) => Math.Max(0, storage.GetLength(file.Name));

    /// <summary>
    /// Calculates the size of all media files of the document in bytes.
    /// </summary>
    public static long GetDocumentMediaSize(QDocument document) =>
        new[] { document.Images, document.Audio, document.Video, document.Html }.Sum(storage => storage.Files.Sum(file => GetSize(storage, file)));
}
