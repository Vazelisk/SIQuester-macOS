using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services.Editing;
using SIQuester.Mac.Views.Editors;
using SIQuester.Mac.Views.Sidebar;
using SIQuester.Mac.Views.Tree;
using SIQuester.Model;
using SIQuester.ViewModel;
using System.ComponentModel;

namespace SIQuester.Mac.Views;

/// <summary>
/// Page of an opened package: toolbars, side panel, tree or tiles, document dialogs.
/// </summary>
public sealed partial class DocumentView : UserControl
{
    private const double DefaultSidePanelWidth = 300;
    private const double MinSidePanelWidth = 260;
    private const double MinContentWidth = 200;

    /// <summary>
    /// Dialogs take the whole page when it is smaller.
    /// </summary>
    private static readonly Size CompactSize = new(900, 560);

    private readonly Dictionary<ViewMode, Control> _contentViews = [];
    private readonly DocumentFocus _focus;
    private readonly DocumentTypedText _typedText;
    private QDocument? _document;
    private TopLevel? _topLevel;
    private ViewMode? _viewMode;
    private double _sidePanelWidth = DefaultSidePanelWidth;
    private SidePanelView? _sidePanel;

    public DocumentView()
    {
        InitializeComponent();
        EditScope.Track(this);

        _focus = new DocumentFocus(page, () => FocusActiveNode(false));
        _typedText = new DocumentTypedText(body, value => toolbar.HasTypedText = value);

        toolbar.SearchCancelled += () => FocusActiveNode(true);
        closeDialogButton.Click += (_, _) => CloseDialog();

        DragDrop.SetAllowDrop(contentHost, true);
        contentHost.AddHandler(DragDrop.DragOverEvent, OnDragOver);
        contentHost.AddHandler(DragDrop.DropEvent, OnDrop);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);

        if (_document != null)
        {
            _document.PropertyChanged -= Document_PropertyChanged;
        }

        _document = DataContext as QDocument;
        _typedText.SetDocument(_document);

        if (_document != null)
        {
            _document.PropertyChanged += Document_PropertyChanged;
            UpdateSidePanel();
            UpdateDialog();
            UpdateContent();
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        AppSettings.Default.PropertyChanged += Settings_PropertyChanged;
        App.Current?.MainViewModel.PropertyChanged += Main_PropertyChanged;

        _topLevel = TopLevel.GetTopLevel(this);
        _topLevel?.AddHandler(KeyDownEvent, OnWindowPreviewKeyDown, RoutingStrategies.Tunnel);
        _topLevel?.AddHandler(KeyDownEvent, OnWindowKeyDown);
        UpdateContent();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        AppSettings.Default.PropertyChanged -= Settings_PropertyChanged;
        App.Current?.MainViewModel.PropertyChanged -= Main_PropertyChanged;

        if (_topLevel != null)
        {
            _topLevel.RemoveHandler(KeyDownEvent, OnWindowPreviewKeyDown);
            _topLevel.RemoveHandler(KeyDownEvent, OnWindowKeyDown);
            DocumentFocus.Leave(_topLevel);
            _topLevel = null;
        }
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        Classes.Set("compact", e.NewSize.Width < CompactSize.Width || e.NewSize.Height < CompactSize.Height);
    }

    private void Document_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(QDocument.IsSideOpened):
                UpdateSidePanel();
                break;

            case nameof(QDocument.Dialog):
                UpdateDialog();
                break;

            case nameof(QDocument.IsProgress):
                UpdateAvailability();
                RestoreFocus();
                break;
        }
    }

    /// <summary>
    /// When nothing has the focus, an arrow returns it to the document. Otherwise it would go to the first control of the window.
    /// </summary>
    private void OnWindowPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        if (e is { Key: Key.Up or Key.Down or Key.Left or Key.Right, KeyModifiers: KeyModifiers.None }
            && IsEffectivelyVisible
            && page.IsEnabled
            && _topLevel?.FocusManager?.GetFocusedElement() == null)
        {
            FocusActiveNode(true);
            e.Handled = true;
        }
    }

    /// <summary>
    /// The document cannot be changed while a dialog covers it or a long operation processes it.
    /// </summary>
    private void UpdateAvailability() => page.IsEnabled = _document is { Dialog: null, IsProgress: false };

    /// <summary>
    /// Is the focus in the tree or in tiles.
    /// </summary>
    internal bool IsContentFocused => contentHost.IsKeyboardFocusWithin;

    /// <summary>
    /// Returns the focus to the page or to the dialog which covers it. Does nothing if another control has the focus.
    /// </summary>
    internal void RestoreFocus()
    {
        if (dialogLayer.IsVisible)
        {
            Dispatcher.UIThread.Post(FocusDialog, DispatcherPriority.Loaded);
        }
        else
        {
            _focus.Restore();
        }
    }

    #region Content

    private void Settings_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AppSettings.View))
        {
            UpdateContent();
        }
    }

    private void Main_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.ActiveDocument) && _document != null && App.Current?.MainViewModel.ActiveDocument == _document)
        {
            UpdateContent();
            RestoreFocus();
        }
    }

    /// <summary>
    /// Shows the tree or the tiles. A view is created when it is needed for the first time.
    /// Only the visible view is attached to the page, so the other one does not follow the document.
    /// </summary>
    private void UpdateContent()
    {
        var mode = AppSettings.Default.View;

        // Views of inactive tabs are updated when the tab is opened
        if (_document is not { } document || mode == _viewMode || !IsEffectivelyVisible)
        {
            return;
        }

        if (_viewMode != null)
        {
            EditCommands.Flush();

            if (contentHost.IsKeyboardFocusWithin)
            {
                _topLevel?.FocusManager?.Focus(null);
            }

            document.ActiveItem = null;
        }

        _viewMode = mode;

        if (!_contentViews.TryGetValue(mode, out var view))
        {
            _contentViews[mode] = view = mode == ViewMode.Flat ? new FlatDocView() : new TreeDocView();
        }

        contentHost.Child = view;
        _focus.Restore();
    }

    /// <summary>
    /// Moves the focus to the active node of the document. Posted: the node could be not shown yet.
    /// </summary>
    /// <param name="canScroll">Scroll to the node when it is not visible. Otherwise it does not get the focus: the user is looking at another place.</param>
    private void FocusActiveNode(bool canScroll) => Dispatcher.UIThread.Post(() =>
    {
        switch (contentHost.Child)
        {
            case FlatDocView tiles:
                tiles.FocusTiles();
                break;

            case TreeDocView { Rows: { } rows } tree when rows.TryGetRow(_document?.ActiveNode, out var row):
                if (canScroll)
                {
                    tree.RowsPanel.ScrollIntoView(row);
                    tree.UpdateLayout();
                }

                tree.RowsPanel.GetView(row)?.Focus();
                break;
        }
    }, DispatcherPriority.Loaded);

    /// <summary>
    /// Selects the node if the user does not see its change. Posted: a restored node is not shown yet.
    /// </summary>
    /// <param name="node">Changed node.</param>
    /// <param name="isHidden">Neither the price nor the name has been changed, so nothing is different on tiles.</param>
    internal void Reveal(IItemViewModel node, bool isHidden) => Dispatcher.UIThread.Post(() =>
    {
        var isSeen = contentHost.Child switch
        {
            TreeDocView tree => tree.IsShown(node),
            FlatDocView tiles => tiles.IsShown(node) && (!isHidden || _document?.ActiveNode == node),
            _ => true
        };

        if (!isSeen && _document is { } document && PackageItemMover.GetDocument(node) == document)
        {
            NodeCommands.Show(document, node);
        }
    }, DispatcherPriority.Background);

    /// <summary>
    /// Moves the focus to a content item of the active question.
    /// </summary>
    internal void FocusItem(ContentItemViewModel item)
    {
        if (contentHost.Child is TreeDocView && item.Owner?.Owner is { } question)
        {
            question.IsExpanded = true;
        }

        var isOpened = (contentHost.Child as FlatDocView)?.ShowEditors() == true;

        // Editors of the activated question are created a bit later
        void focus() => contentHost.FindDescendant<ContentItemsView>(view => view.IsEffectivelyVisible && view.Items == item.Owner)?.FocusItem(item);

        Dispatcher.UIThread.Post(
            isOpened ? () => Dispatcher.UIThread.Post(focus, DispatcherPriority.Background) : focus, // A new panel is filled by the tiles first
            DispatcherPriority.Background);
    }

    #endregion

    #region Side panel

    private void UpdateSidePanel()
    {
        var column = body.ColumnDefinitions[0];

        if (_document?.IsSideOpened == true)
        {
            sidePanelHost.Child = _sidePanel ??= new SidePanelView();
            column.MinWidth = MinSidePanelWidth;
            column.Width = new GridLength(_sidePanelWidth);
            body.ColumnDefinitions[2].MinWidth = MinContentWidth;
        }
        else if (sidePanelHost.Child != null)
        {
            EditCommands.Flush();
            _sidePanelWidth = column.ActualWidth;
            sidePanelHost.Child = null;
            column.MinWidth = 0;
            column.Width = new GridLength(0);
            _focus.Restore();
        }
    }

    #endregion

    #region Dialog

    private void UpdateDialog()
    {
        var dialog = _document?.Dialog;
        var isOpened = dialog != null;
        dialogTitle.Text = (dialog as WorkspaceViewModel)?.Header;

        if (isOpened == dialogLayer.IsVisible)
        {
            return;
        }

        if (isOpened)
        {
            EditCommands.Flush();
        }

        dialogLayer.IsVisible = isOpened;
        UpdateAvailability();
        RestoreFocus();
    }

    /// <summary>
    /// Moves the focus to the opened dialog. A view of the dialog is created during a layout pass and can take the focus itself.
    /// </summary>
    private void FocusDialog()
    {
        if (!dialogLayer.IsEffectivelyVisible || dialogSurface.IsKeyboardFocusWithin)
        {
            return;
        }

        if (dialogContent.FindDescendant<InputElement>(item => item is { Focusable: true, IsEffectivelyVisible: true, IsEffectivelyEnabled: true })?.Focus() != true)
        {
            dialogSurface.Focus();
        }
    }

    private void CloseDialog()
    {
        if (_document?.Dialog is WorkspaceViewModel dialog)
        {
            dialog.Close.Execute(null);
        }
        else
        {
            _document?.Dialog = null;
        }
    }

    /// <summary>
    /// Closes the dialog. The window is listened to: the focus can be nowhere when the dialog has nothing to focus.
    /// </summary>
    private void OnWindowKeyDown(object? sender, KeyEventArgs e)
    {
        if (e is { Key: Key.Escape, Handled: false } && dialogLayer.IsVisible && IsEffectivelyVisible)
        {
            CloseDialog();
            e.Handled = true;
        }
    }

    #endregion

    #region Files from Finder

    private void OnDragOver(object? sender, DragEventArgs e)
    {
        if (!e.Handled && DocumentFileDrop.GetTarget(e) != null)
        {
            e.DragEffects = DragDropEffects.Copy;
            e.Handled = true;
        }
    }

    private void OnDrop(object? sender, DragEventArgs e)
    {
        if (!e.Handled && DocumentFileDrop.GetTarget(e) is { } drop)
        {
            e.Handled = true;

            // Posted: the drag operation must be finished before a message can be shown
            Dispatcher.UIThread.Post(drop);
        }
    }

    #endregion
}
