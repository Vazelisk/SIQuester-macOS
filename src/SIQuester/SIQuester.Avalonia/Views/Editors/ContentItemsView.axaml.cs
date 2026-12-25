using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using SIPackages.Core;
using SIQuester.Mac.Controls;
using SIQuester.Mac.Helpers;
using SIQuester.ViewModel;
using System.Collections.Specialized;
using System.ComponentModel;

namespace SIQuester.Mac.Views.Editors;

/// <summary>
/// Edits content of a question, of a complex answer or of an answer option: texts, pictures, sounds, videos, HTML pages.
/// </summary>
/// <remarks>
/// <para>
/// Media items which follow each other are shown as a timeline: small pictures of the same size with numbers and durations.
/// Several items can be selected (Shift, Cmd), dragged, copied and removed together, every action is a single undo step.
/// </para>
/// <para>
/// Parts of the editor: <see cref="ContentSelection" />, <see cref="ContentKeyboard" />, <see cref="ContentDragDrop" />,
/// <see cref="ContentPanel" /> with <see cref="ContentItemView" /> items. Changes are made by <see cref="ContentOperations" />.
/// </para>
/// </remarks>
public sealed partial class ContentItemsView : UserControl, ICommitEditor, ISelectionEditor
{
    public static readonly StyledProperty<double> ImageSizeProperty =
        AvaloniaProperty.Register<ContentItemsView, double>(nameof(ImageSize), 200);

    public static readonly StyledProperty<string?> PlaceholderProperty =
        AvaloniaProperty.Register<ContentItemsView, string?>(nameof(Placeholder));

    private readonly Dictionary<ContentItemViewModel, ContentItemView> _views = [];
    private readonly ContentDragDrop _dragDrop;

    private ContentItemsViewModel? _items;

    /// <summary>
    /// Document whose changes are being watched. Null when the view is not shown.
    /// </summary>
    private QDocument? _document;

    /// <summary>
    /// Item of a multiple selection under the pressed pointer. It becomes the only selected one if the selection is not dragged.
    /// </summary>
    private ContentItemViewModel? _pressedItem;

    private Button? _addButton;
    private TimelineSummary? _summary;
    private bool _isShown;
    private bool _isSyncScheduled;
    private bool _isRefreshScheduled;

    /// <summary>
    /// Maximum height of images in the list.
    /// </summary>
    public double ImageSize
    {
        get => GetValue(ImageSizeProperty);
        set => SetValue(ImageSizeProperty, value);
    }

    /// <summary>
    /// Hint shown in an empty text item.
    /// </summary>
    public string? Placeholder
    {
        get => GetValue(PlaceholderProperty);
        set => SetValue(PlaceholderProperty, value);
    }

    /// <summary>
    /// Raised when Enter is pressed in a text of an answer option. Texts of questions consist of several lines, so Enter works there as usual.
    /// </summary>
    internal event Action? EnterPressed;

    /// <summary>
    /// Raised when Backspace is pressed in an empty answer option: the option is not needed.
    /// </summary>
    internal event Action? EmptyOptionRemoved;

    /// <summary>
    /// Edited list.
    /// </summary>
    internal ContentItemsViewModel? Items => _items;

    /// <summary>
    /// Selected items.
    /// </summary>
    internal ContentSelection Selection { get; } = new();

    internal ContentKeyboard Keyboard { get; }

    /// <summary>
    /// Items as they are shown.
    /// </summary>
    internal IReadOnlyList<ContentItemView> ItemViews => panel.Items;

    /// <summary>
    /// Panel with items.
    /// </summary>
    internal ContentPanel ItemsPanel => panel;

    /// <summary>
    /// Total time of media items. Null when there are less than two of them.
    /// </summary>
    internal TimelineSummary? Summary => _summary is { Parent: not null } ? _summary : null;

    /// <summary>
    /// Is it a sequence of items. An answer option consists of a single text or picture, which has no duration.
    /// </summary>
    internal bool IsTopLevel => _items?.IsTopLevel == true;

    public ContentItemsView()
    {
        InitializeComponent();

        Keyboard = new ContentKeyboard(this);
        _dragDrop = new ContentDragDrop(this);

        Selection.Changed += ShowSelection;
        AddHandler(ContextRequestedEvent, OnContextRequested);
    }

    #region Showing

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);

        var items = DataContext as ContentItemsViewModel;

        if (items == _items)
        {
            return;
        }

        // The text being typed belongs to the previous list
        Commit();
        Unsubscribe();

        _views.Clear();
        panel.SetItems([], null);

        Selection.List = _items = items;
        EditScope.SetItem(this, items);

        if (_isShown)
        {
            Subscribe();
            Sync();
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _isShown = true;
        Subscribe();
        Sync();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _isShown = false;
        Unsubscribe();
        base.OnDetachedFromVisualTree(e);
    }

    private void Subscribe()
    {
        if (_items == null)
        {
            return;
        }

        _items.CollectionChanged += Items_CollectionChanged;
        ((INotifyPropertyChanged)_items).PropertyChanged += Items_PropertyChanged;

        _document = _items.OwnerDocument;

        if (_document != null)
        {
            _document.OperationsManager.Changed += Document_Changed;
        }
    }

    private void Unsubscribe()
    {
        if (_items != null)
        {
            _items.CollectionChanged -= Items_CollectionChanged;
            ((INotifyPropertyChanged)_items).PropertyChanged -= Items_PropertyChanged;
        }

        if (_document != null)
        {
            _document.OperationsManager.Changed -= Document_Changed;
            _document = null;
        }
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == ImageSizeProperty && _views.Count > 0)
        {
            // Sizes of all pictures are changed
            Commit();
            _views.Clear();
            Sync();
        }
    }

    private void Items_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) => ScheduleSync();

    private void Items_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ContentItemsViewModel.CurrentItem))
        {
            Selection.FollowCurrentItem();
        }
    }

    /// <summary>
    /// Updates items a bit later: a single command can change the list several times.
    /// </summary>
    internal void ScheduleSync()
    {
        if (!_isSyncScheduled)
        {
            _isSyncScheduled = true;
            Dispatcher.UIThread.Post(Sync);
        }
    }

    /// <summary>
    /// Shows current items of the list.
    /// </summary>
    private void Sync()
    {
        _isSyncScheduled = false;

        if (_items is not { } items || !_isShown)
        {
            return;
        }

        var shown = panel.Items;
        var focusedIndex = RemoveOldViews(items);
        var views = new List<ContentItemView>(items.Count);
        var frameNumber = 0;

        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];

            if (!_views.TryGetValue(item, out var view))
            {
                view = _views[item] = new ContentItemView(this, item) { IsSelected = Selection.Contains(item) };
            }

            // Media items which follow each other form a timeline. A single one is shown in its full size
            frameNumber = IsFrame(item) ? frameNumber + 1 : 0;
            var isTimeline = frameNumber > 1 || (frameNumber == 1 && i + 1 < items.Count && IsFrame(items[i + 1]));

            view.Update(isTimeline ? frameNumber : 0, frameNumber < 2);
            views.Add(view);
        }

        if (items.IsTopLevel)
        {
            _addButton ??= CreateAddButton();
        }

        panel.MaxFrameWidth = ImageSize;
        panel.SetItems(views, items.IsTopLevel ? _addButton : null);
        UpdateSummary();
        var isActivated = FocusActivatedItem();

        if (focusedIndex > -1 && views.Count > 0 && !isActivated)
        {
            // The focused item has been removed: its neighbour takes the focus, so the keyboard can be used further
            var next = shown.Skip(focusedIndex).Concat(shown.Take(focusedIndex).Reverse()).FirstOrDefault(view => _views.ContainsKey(view.Item)) ?? views[0];
            Dispatcher.UIThread.Post(() => FocusItem(next.Item), DispatcherPriority.Loaded);
        }
    }

    /// <summary>
    /// Forgets views of items which are not in the list any more.
    /// </summary>
    /// <returns>Position of a removed item which had the focus or -1.</returns>
    private int RemoveOldViews(ContentItemsViewModel items)
    {
        var focusedIndex = -1;

        foreach (var (item, view) in _views.Where(pair => !items.Contains(pair.Key)).ToArray())
        {
            if (view.IsKeyboardFocusWithin)
            {
                focusedIndex = panel.Items.TakeWhile(other => other != view).Count();
            }

            _views.Remove(item);
            Selection.Exclude(item);
        }

        return focusedIndex;
    }

    /// <summary>
    /// Can the item be a part of a timeline. Collapsed items are shown as lines.
    /// </summary>
    private static bool IsFrame(ContentItemViewModel item) => item.IsExpanded && ContentOperations.IsMedia(item.Model.Type);

    private Button CreateAddButton()
    {
        var button = EditorUi.CreateButton("app_add", Loc.T("Добавить в вопрос", "Add to the question"), source => ContentMenus.CreateAddMenu(this).ShowAt(source), 12, "IconAddBrush");
        button.Opacity = 0.9;
        return button;
    }

    /// <summary>
    /// Called when a property of an item has been changed.
    /// </summary>
    internal void OnItemChanged()
    {
        // Frames depend on the property
        if (panel.Items.SkipLast(1).Any(item => item.IsJoined) != (panel.Frames != null))
        {
            ScheduleSync();
        }

        panel.InvalidateMeasure();
        UpdateSummary();
        FocusActivatedItem();
    }

    private void UpdateSummary()
    {
        if (_items is not { IsTopLevel: true } items || items.Count(item => ContentOperations.IsMedia(item.Model.Type)) < 2)
        {
            if (_summary != null)
            {
                root.Children.Remove(_summary);
            }

            return;
        }

        if (_summary == null)
        {
            _summary = new TimelineSummary();
            _summary.Completed += () => EditorActivation.Focus(panel.Items.FirstOrDefault(view => view.IsSelected) ?? panel.Items[0]);
        }

        _summary.Update(items);

        if (_summary.Parent == null)
        {
            root.Children.Add(_summary);
        }
    }

    private void Document_Changed()
    {
        if (_isRefreshScheduled)
        {
            return;
        }

        _isRefreshScheduled = true;

        Dispatcher.UIThread.Post(() =>
        {
            _isRefreshScheduled = false;

            // Files can be added, renamed and removed in the side panel
            foreach (var view in panel.Items)
            {
                view.Refresh();
            }
        });
    }

    private void ShowSelection()
    {
        foreach (var (item, view) in _views)
        {
            view.IsSelected = Selection.Contains(item);
        }
    }

    #endregion

    #region Focus

    /// <summary>
    /// Moves the focus to the item.
    /// </summary>
    internal void FocusItem(ContentItemViewModel item)
    {
        if (_views.TryGetValue(item, out var view))
        {
            view.FocusEditor();
        }
    }

    /// <summary>
    /// Selects items which have been just added and moves the focus to them.
    /// </summary>
    internal void Reveal(IReadOnlyList<ContentItemViewModel> items)
    {
        if (items.Count == 0)
        {
            return;
        }

        Sync();
        Selection.Select(items, items[^1]);

        Dispatcher.UIThread.Post(() =>
        {
            if (_views.TryGetValue(items[^1], out var view))
            {
                view.Focus();
            }
        }, DispatcherPriority.Loaded);
    }

    /// <summary>
    /// Starts editing of an item created by a command.
    /// </summary>
    /// <returns>Has such an item been found.</returns>
    private bool FocusActivatedItem()
    {
        if (QDocument.ActivatedObject is not ContentItemViewModel item || !_views.TryGetValue(item, out var view) || !EditorActivation.Take(item))
        {
            return false;
        }

        Dispatcher.UIThread.Post(() =>
        {
            // The command which sets a duration activates an existing item, all others create new ones
            if (item.Model.Duration > TimeSpan.Zero)
            {
                view.EditDuration();
            }
            else
            {
                view.FocusEditor();
            }
        }, DispatcherPriority.Loaded);

        return true;
    }

    internal void OnItemFocused(ContentItemView view, FocusChangedEventArgs e)
    {
        // A pressed pointer selects items itself: modifier keys matter
        if (e.NavigationMethod == NavigationMethod.Pointer && ReferenceEquals(e.Source, view))
        {
            return;
        }

        if (Selection.Contains(view.Item))
        {
            Selection.Select(Selection.Items, view.Item);
        }
        else
        {
            Selection.Select(view.Item);
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);

        // Text fields process keys themselves
        if (!e.Handled && e.Source is ContentItemView view)
        {
            e.Handled = Keyboard.OnItemKeyDown(view, e);
        }
    }

    /// <summary>
    /// Called when Enter is pressed in a text which consists of a single line.
    /// </summary>
    internal void OnEnterPressed() => EnterPressed?.Invoke();

    /// <summary>
    /// Called when Backspace is pressed in an empty text which consists of a single line.
    /// </summary>
    internal void OnEmptyOptionRemoved() => EmptyOptionRemoved?.Invoke();

    #endregion

    #region Pointer

    internal void OnItemPressed(ContentItemView view, PointerPressedEventArgs e)
    {
        var item = view.Item;

        // The row of the question must not take the focus
        e.Handled = true;
        _pressedItem = null;

        if (!e.GetCurrentPoint(view).Properties.IsLeftButtonPressed)
        {
            if (!Selection.Contains(item))
            {
                Selection.Select(item);
            }

            return;
        }

        if (e.ClickCount == 2)
        {
            Open(view);
            return;
        }

        if ((e.KeyModifiers & KeyModifiers.Shift) != 0)
        {
            Selection.SelectRange(item);
        }
        else if (e.KeyModifiers.IsCommand())
        {
            Selection.Toggle(item);
        }
        else if (Selection.Count > 1 && Selection.Contains(item))
        {
            _pressedItem = item;
        }
        else
        {
            Selection.Select(item);
        }

        if (Selection.Contains(item))
        {
            _dragDrop.Prepare(view, e);
        }
    }

    internal void OnItemReleased(ContentItemView view, PointerReleasedEventArgs e)
    {
        if (_pressedItem == view.Item && e.InitialPressMouseButton == MouseButton.Left)
        {
            Selection.Select(view.Item);
        }

        _pressedItem = null;
    }

    /// <summary>
    /// Double click: plays media, expands a collapsed item, edits a text, selects a file instead of the missing one.
    /// </summary>
    private void Open(ContentItemView view)
    {
        if (view.IsMissing)
        {
            // Posted: the click must be finished before a dialog is opened
            Dispatcher.UIThread.Post(() => EditorUi.Execute(() => ReplaceFile(view.Item)));
        }
        else if (!view.Item.IsExpanded)
        {
            view.Item.IsExpanded = true;
        }
        else if (view.Item.Model.Type == ContentTypes.Text)
        {
            view.FocusEditor();
        }
        else
        {
            Preview(view.Item);
        }
    }

    private void OnContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        // Text fields have their own menu
        if (_items == null || e.Handled || (e.Source as Visual).FindAncestor<TextBox>() != null)
        {
            return;
        }

        var view = (e.Source as Visual).FindAncestor<ContentItemView>();

        if (view != null && !Selection.Contains(view.Item))
        {
            Selection.Select(view.Item);
        }

        var menu = view == null ? ContentMenus.CreateAddMenu(this) : ContentMenus.CreateItemMenu(this, view);

        menu.ShowAt(view ?? (Control)this, e.TryGetPosition(this, out _));
        e.Handled = true;
    }

    /// <summary>
    /// Gets all items which are being dragged together with the provided one.
    /// </summary>
    internal static IReadOnlyList<ContentItemViewModel> GetDraggedItems(ContentItemViewModel item) => ContentDragDrop.GetDraggedItems(item);

    #endregion
}
