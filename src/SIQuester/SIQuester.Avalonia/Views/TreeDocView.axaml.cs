using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services.Editing;
using SIQuester.Mac.Views.Tree;
using SIQuester.Model;
using SIQuester.ViewModel;
using System.ComponentModel;

namespace SIQuester.Mac.Views;

/// <summary>
/// Shows the package as a tree with inline editors. Every row is a package, a round, a theme or a question.
/// </summary>
/// <remarks>
/// The original editor creates controls for all expanded nodes at once. Packages with hundreds of pictures were opened for a long time,
/// so here only visible rows exist, see <see cref="TreeRowsPanel" /> and <see cref="TreeRowList" />.
/// </remarks>
public sealed partial class TreeDocView : UserControl
{
    private readonly NodeWatcher<QDocument> _document;
    private readonly TreeRowsPanel _panel;
    private TreeRowList? _rows;
    private ContentItemsViewModel? _activeContent;
    private bool _isRefreshScheduled;
    private bool _isFollowingScheduled;

    public TreeDocView()
    {
        InitializeComponent();

        _panel = new TreeRowsPanel
        {
            ViewFactory = row => new TreeRowView(row.Node),
            Background = Brushes.Transparent, // Otherwise the area below the last row does not accept dragged items
        };

        _panel.ViewShown += view => view.IsActive = view.Row?.Node == _document?.Value?.ActiveNode;
        _ = new TreeDropTargets(_panel, scroll);
        scroll.Content = _panel;

        // Before the scroll viewer: it uses Page Up and Page Down. Handled keys are needed too: a number field handles Enter and Escape
        _panel.AddHandler(KeyDownEvent, OnPanelKeyDown, RoutingStrategies.Bubble, true);
        _panel.AddHandler(PointerPressedEvent, OnRowPressed, RoutingStrategies.Bubble, true);
        _panel.AddHandler(DoubleTappedEvent, OnRowDoubleTapped);
        _panel.AddHandler(ContextRequestedEvent, OnRowContextRequested);

        _document = new NodeWatcher<QDocument>(this, Attach, Detach);
    }

    /// <summary>
    /// Rows of the tree. Used in tests.
    /// </summary>
    internal TreeRowList? Rows => _rows;

    /// <summary>
    /// Panel with controls of visible rows. Used in tests.
    /// </summary>
    internal TreeRowsPanel RowsPanel => _panel;

    /// <summary>
    /// Does the user see the row of the node.
    /// </summary>
    internal bool IsShown(IItemViewModel node) => _rows?.TryGetRow(node, out var row) == true && _panel.GetView(row) is { } view && _panel.IsInViewport(view);

    private void Attach(QDocument document)
    {
        if (document.ActiveNode is { } node)
        {
            NodeCommands.ExpandOwners(node); // Tiles show questions of collapsed themes too
        }

        _rows = new TreeRowList(document.Package);
        _rows.Changed += OnRowsChanged;
        _rows.RowChanged += OnRowChanged;
        _rows.NodeSelected += ScheduleFollowing;
        _panel.Rows = _rows;

        document.PropertyChanged += Document_PropertyChanged;
        document.OperationsManager.Changed += ScheduleRefresh;
        AppSettings.Default.PropertyChanged += Settings_PropertyChanged;

        if (_rows.TryGetRow(document.ActiveNode, out var row))
        {
            _panel.ScrollIntoView(row, RowPlacement.WithContext);
        }

        WatchActiveContent(document.ActiveItem);
        ScheduleRefresh();
    }

    private void Detach(QDocument document)
    {
        document.PropertyChanged -= Document_PropertyChanged;
        document.OperationsManager.Changed -= ScheduleRefresh;
        AppSettings.Default.PropertyChanged -= Settings_PropertyChanged;
        WatchActiveContent(null);

        _panel.Rows = null;
        _rows?.Dispose();
        _rows = null;
    }

    private void Settings_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(AppSettings.AlightAnswersRight) or nameof(AppSettings.QuestionBase))
        {
            ScheduleRefresh();
        }
    }

    private void Document_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(QDocument.ActiveNode):
                UpdateActiveRow();
                ScheduleFollowing();
                break;

            case nameof(QDocument.ActiveItem):
                WatchActiveContent(_document.Value?.ActiveItem);
                break;

            case nameof(QDocument.ShowQuestionStatistics):
            case nameof(QDocument.HasQuestionStatistics):
                ScheduleRefresh();
                break;
        }
    }

    #region Updates

    /// <summary>
    /// Watches the current item of the active list: it is marked in collapsed questions.
    /// </summary>
    private void WatchActiveContent(object? activeItem)
    {
        if (_activeContent != null)
        {
            ((INotifyPropertyChanged)_activeContent).PropertyChanged -= ActiveContent_PropertyChanged;
        }

        _activeContent = activeItem as ContentItemsViewModel;

        if (_activeContent != null)
        {
            ((INotifyPropertyChanged)_activeContent).PropertyChanged += ActiveContent_PropertyChanged;
        }

        ScheduleRefresh();
    }

    private void ActiveContent_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ContentItemsViewModel.CurrentItem))
        {
            ScheduleRefresh();
        }
    }

    /// <summary>
    /// Updates visible rows once after a series of changes. Can be called from any thread.
    /// </summary>
    private void ScheduleRefresh()
    {
        if (_isRefreshScheduled)
        {
            return;
        }

        _isRefreshScheduled = true;

        Dispatcher.UIThread.Post(() =>
        {
            _isRefreshScheduled = false;

            foreach (var view in _panel.RealizedViews)
            {
                view.Refresh();
            }

            ActivateNewItem();
        }, DispatcherPriority.Loaded);
    }

    /// <summary>
    /// Moves the focus to an element which has just been added by a command, see <see cref="QDocument.ActivatedObject" />.
    /// </summary>
    private void ActivateNewItem()
    {
        if (QDocument.ActivatedObject is not { } item
            || _document.Value is not { } document
            || !IsEffectivelyVisible
            || NodeCommands.FindOwner(document, item) is not { } node
            || PackageItemMover.GetDocument(node) != document)
        {
            return;
        }

        NodeCommands.ExpandOwners(node);

        if (item == node || node is QuestionViewModel)
        {
            node.IsExpanded = true; // A new round or theme is going to be filled, and a collapsed question has no editors
        }

        if (_rows?.TryGetRow(node, out var row) != true || row == null)
        {
            return;
        }

        // Editors of question parts take the focus themselves when they are loaded
        if (item == node)
        {
            QDocument.ActivatedObject = null;
        }

        ShowRow(row, view =>
        {
            if (item == node)
            {
                view.StartEditing();
                return;
            }

            Dispatcher.UIThread.Post(() =>
            {
                if (QDocument.ActivatedObject == item)
                {
                    // Nobody has taken the focus: an object left here would steal it later
                    QDocument.ActivatedObject = null;
                    view.Focus();
                }
            }, DispatcherPriority.Background);
        });
    }

    #endregion

    #region Active node

    private void UpdateActiveRow()
    {
        foreach (var view in _panel.RealizedViews)
        {
            view.IsActive = view.Row?.Node == _document.Value?.ActiveNode;
        }
    }

    /// <summary>
    /// Shows the active node after it has been changed or selected again. All changes made by a command are processed together.
    /// </summary>
    private void ScheduleFollowing()
    {
        if (_isFollowingScheduled)
        {
            return;
        }

        _isFollowingScheduled = true;

        Dispatcher.UIThread.Post(() =>
        {
            _isFollowingScheduled = false;
            FollowActiveNode();
        }, DispatcherPriority.Loaded);
    }

    /// <summary>
    /// Scrolls to the node that has been activated by a command, search or a link. The focus moves to it if it was in the tree.
    /// </summary>
    private void FollowActiveNode()
    {
        if (_rows?.TryGetRow(_document.Value?.ActiveNode, out var row) != true || row == null)
        {
            return;
        }

        if (_panel.GetView(row) is { IsKeyboardFocusWithin: true } view && _panel.IsInViewport(view))
        {
            return; // The user has clicked the row: it must stay under the pointer
        }

        _panel.ScrollIntoView(row, RowPlacement.WithContext);

        if (_hasFocus && QDocument.ActivatedObject == null)
        {
            _panel.UpdateLayout(); // The control of the row appears after scrolling
            _panel.GetView(row)?.Focus();
        }
    }

    private void OnRowsChanged(TreeRowsChange change)
    {
        UpdateActiveRow();

        // Commands which remove the active node activate another one themselves, but undo and bulk operations do not
        if (change.Removed.FirstOrDefault(row => row.Node == _document.Value?.ActiveNode)?.Node is { } node)
        {
            Dispatcher.UIThread.Post(() => ReplaceActiveNode(node, change.Index, change.Removed[0].Level), DispatcherPriority.Loaded);
        }
    }

    /// <summary>
    /// Activates the node that has taken the place of the removed one. When there is none, the previous one is activated, as after deletion:
    /// if it were the owner, the next press of Delete would remove the whole theme.
    /// </summary>
    private void ReplaceActiveNode(IItemViewModel removedNode, int index, int level)
    {
        if (_rows == null || _document.Value is not { } document || document.ActiveNode != removedNode || PackageItemMover.GetDocument(removedNode) == document)
        {
            return;
        }

        var row = index < _rows.Count && _rows[index].Level == level
            ? _rows[index]
            : _rows.Items.Take(index).LastOrDefault(item => item.Level <= level) ?? _rows[0];

        EditScope.SelectNode(document, row.Node);
    }

    private void OnRowChanged(TreeRow row)
    {
        _panel.GetView(row)?.UpdateExpander();

        // A hidden node cannot stay active: it could be removed or changed by mistake
        if (!row.Node.IsExpanded && _document.Value is { } document && NodeCommands.IsInside(document.ActiveNode, row.Node))
        {
            EditScope.SelectNode(document, row.Node);
        }
    }

    /// <summary>
    /// Scrolls to the row and executes the action with its control.
    /// </summary>
    private void ShowRow(TreeRow row, Action<TreeRowView> action)
    {
        _panel.ScrollIntoView(row);
        _panel.UpdateLayout();

        if (_panel.GetView(row) is { } view)
        {
            action(view);
        }
    }

    #endregion
}
