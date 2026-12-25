using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services.Editing;
using SIQuester.Mac.Views.Editors;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Views.Tree;

/// <summary>
/// Determines what can be dropped to rows of the tree: package nodes, content and media of this and other packages, media files from Finder.
/// </summary>
/// <remarks>
/// Packages and text files from Finder are processed by the main window and by the document page.
/// </remarks>
internal sealed class TreeDropTargets
{
    private const double MarkHeight = 3;

    /// <summary>
    /// Distance to the edge of the viewport where automatic scrolling starts.
    /// </summary>
    private const double ScrollZone = 40;

    /// <summary>
    /// A collapsed row is expanded when the dragged item stays over it for this time.
    /// </summary>
    private static readonly TimeSpan ExpandDelay = TimeSpan.FromMilliseconds(800);

    private const string PackageExtension = ".siq";

    private readonly TreeRowsPanel _panel;
    private readonly ScrollViewer _scroll;
    private readonly DispatcherTimer _expandTimer = new() { Interval = ExpandDelay };

    private TopLevel? _topLevel;
    private TreeRow? _hoveredRow;
    private bool _isFileDragged;

    public TreeDropTargets(TreeRowsPanel panel, ScrollViewer scroll)
    {
        _panel = panel;
        _scroll = scroll;
        _expandTimer.Tick += (_, _) => ExpandHoveredRow();

        ItemDrag.SetTarget(panel, GetPlace);
        panel.AttachedToVisualTree += (_, _) => WatchPointer(TopLevel.GetTopLevel(panel));
        panel.DetachedFromVisualTree += (_, _) => WatchPointer(null);

        // Editors inside rows accept files themselves. Handled events are needed to hide the mark of the row
        DragDrop.SetAllowDrop(panel, true);
        panel.AddHandler(DragDrop.DragOverEvent, OnFilesOver, RoutingStrategies.Bubble, true);
        panel.AddHandler(DragDrop.DragLeaveEvent, (_, _) => StopFileDrag(), RoutingStrategies.Bubble, true);
        panel.AddHandler(DragDrop.DropEvent, OnFilesDropped, RoutingStrategies.Bubble, true);
    }

    #region Items of the application

    /// <summary>
    /// Gets a place for the dragged item, see <see cref="ItemDrag.TargetHandler" />.
    /// </summary>
    private DropPlace? GetPlace(object item, Point point, bool isCopy)
    {
        if (_panel.Rows is not { Count: > 0 } rows)
        {
            return null;
        }

        // The empty area under the tree continues its last row
        var row = _panel.GetRowAtPoint(point.Y) ?? rows[^1];
        ExpandLater(row.Level < GetLevel(item) ? row : null);

        return item switch
        {
            QuestionViewModel question => GetQuestionPlace(question, row, point.Y, isCopy),
            ThemeViewModel theme => GetThemePlace(theme, row, point.Y, isCopy),
            RoundViewModel round => GetRoundPlace(round, row, point.Y, isCopy),
            ContentItemViewModel contentItem => GetContentPlace(contentItem, row, isCopy),
            MediaItemViewModel media => GetMediaPlace(media, row),
            _ => null
        };
    }

    /// <summary>
    /// Gets the nesting level of rows which accept the item.
    /// </summary>
    private static int GetLevel(object item) => item switch
    {
        RoundViewModel => 1,
        ThemeViewModel => 2,
        _ => 3 // Questions, their content and media
    };

    private DropPlace? GetQuestionPlace(QuestionViewModel question, TreeRow row, double y, bool isCopy) => row.Node switch
    {
        QuestionViewModel { OwnerTheme: { } theme } target => GetSiblingPlace(question, theme, theme.Questions.IndexOf(target), row, _panel.GetBounds(row), y, isCopy),
        ThemeViewModel theme => GetChildPlace(question, theme, theme.Questions.Count, row, isCopy),
        _ => null
    };

    private DropPlace? GetThemePlace(ThemeViewModel theme, TreeRow row, double y, bool isCopy)
    {
        if (row.Node is RoundViewModel round)
        {
            return GetChildPlace(theme, round, round.Themes.Count, row, isCopy);
        }

        // Questions belong to the area of their theme
        return FindRow<ThemeViewModel>(row) is { Node: ThemeViewModel { OwnerRound: { } owner } target } themeRow
            ? GetSiblingPlace(theme, owner, owner.Themes.IndexOf(target), themeRow, _panel.GetSubtreeBounds(themeRow), y, isCopy)
            : null;
    }

    private DropPlace? GetRoundPlace(RoundViewModel round, TreeRow row, double y, bool isCopy)
    {
        if (row.Node is PackageViewModel package)
        {
            return GetChildPlace(round, package, package.Rounds.Count, row, isCopy);
        }

        return FindRow<RoundViewModel>(row) is { Node: RoundViewModel { OwnerPackage: { } owner } target } roundRow
            ? GetSiblingPlace(round, owner, owner.Rounds.IndexOf(target), roundRow, _panel.GetSubtreeBounds(roundRow), y, isCopy)
            : null;
    }

    private TreeRow? FindRow<T>(TreeRow? row) where T : IItemViewModel
    {
        while (row is not (null or { Node: T }))
        {
            row = _panel.Rows!.GetParent(row);
        }

        return row;
    }

    /// <summary>
    /// Gets a place before or after the target: the closest edge of its area is used.
    /// </summary>
    private DropPlace? GetSiblingPlace(IItemViewModel item, IItemViewModel owner, int index, TreeRow row, Rect bounds, double y, bool isCopy)
    {
        var isAfter = y > bounds.Center.Y;
        return GetNodePlace(item, owner, isAfter ? index + 1 : index, GetLine(row.Level, isAfter ? bounds.Bottom : bounds.Top), false, isCopy);
    }

    /// <summary>
    /// Gets a place inside the owner: before the first item when items are visible, otherwise after the last one.
    /// </summary>
    private DropPlace? GetChildPlace(IItemViewModel item, IItemViewModel owner, int count, TreeRow row, bool isCopy) => owner.IsExpanded && count > 0
        ? GetNodePlace(item, owner, 0, GetLine(row.Level + 1, _panel.GetBounds(row).Bottom), false, isCopy)
        : GetNodePlace(item, owner, count, GetArea(row), true, isCopy);

    private static DropPlace? GetNodePlace(IItemViewModel item, IItemViewModel owner, int index, Rect mark, bool isArea, bool isCopy) =>
        PackageItemMover.IsChange(item, owner, index, isCopy)
            ? new DropPlace(mark, () => NodeCommands.MoveTo(item, owner, index, isCopy), isArea)
            : null;

    private Rect GetLine(int level, double y)
    {
        var left = TreeRowView.GetIndent(level);
        var top = Math.Clamp(y - MarkHeight / 2, 0, Math.Max(0, _panel.Bounds.Height - MarkHeight)); // The edge of a large theme can be far away
        return new Rect(left, top, Math.Max(0, _panel.Bounds.Width - left - TreeRowView.RightMargin), MarkHeight);
    }

    private Rect GetArea(TreeRow row)
    {
        var bounds = _panel.GetBounds(row).Intersect(new Rect(_panel.Bounds.Size));
        var left = TreeRowView.GetIndent(row.Level);
        return new Rect(left, bounds.Y, Math.Max(0, bounds.Width - left - TreeRowView.RightMargin), bounds.Height);
    }

    /// <summary>
    /// Several selected pictures of a question are dragged together.
    /// </summary>
    private DropPlace? GetContentPlace(ContentItemViewModel item, TreeRow row, bool isCopy)
    {
        if (row.Node is not QuestionViewModel question || !ContentCommands.CanContainMedia(question) || (!isCopy && item.Owner == NodeCommands.GetBody(question)))
        {
            return null;
        }

        var items = ContentItemsView.GetDraggedItems(item);
        return new DropPlace(GetArea(row), () => ContentCommands.Transfer(items, question, isCopy), true);
    }

    private DropPlace? GetMediaPlace(MediaItemViewModel media, TreeRow row) =>
        ContentCommands.CanContainMedia(row.Node) ? new DropPlace(GetArea(row), () => ContentCommands.Add(media, row.Node), true) : null;

    #endregion

    #region Expanding

    /// <summary>
    /// Watches the pointer in the whole window: the panel is not asked for a place after the dragged item has left it.
    /// </summary>
    private void WatchPointer(TopLevel? topLevel)
    {
        ExpandLater(null);
        _topLevel?.RemoveHandler(InputElement.PointerMovedEvent, OnPointerMoved);
        _topLevel = topLevel;
        _topLevel?.AddHandler(InputElement.PointerMovedEvent, OnPointerMoved, RoutingStrategies.Tunnel, true);
    }

    private void OnPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_hoveredRow != null && !new Rect(_panel.Bounds.Size).Contains(e.GetPosition(_panel)))
        {
            ExpandLater(null);
        }
    }

    /// <summary>
    /// Expands a collapsed row when the pointer stays over it: then the item can be dropped to a nested node.
    /// </summary>
    private void ExpandLater(TreeRow? row)
    {
        var target = row is { HasChildren: true, Node.IsExpanded: false } ? row : null;

        if (target == _hoveredRow)
        {
            return;
        }

        _hoveredRow = target;
        _expandTimer.Stop();

        if (target != null)
        {
            _expandTimer.Start();
        }
    }

    private void ExpandHoveredRow()
    {
        var row = _hoveredRow;
        ExpandLater(null);

        if (row is { Index: >= 0 } && (_isFileDragged || ItemDrag.IsActive))
        {
            _panel.KeepInPlace(row);
            row.Node.IsExpanded = true;
        }
    }

    #endregion

    #region Files

    private static string[] GetFiles(DragEventArgs e) => [.. (e.DataTransfer.TryGetFiles() ?? []).Select(file => file.TryGetLocalPath()).OfType<string>()];

    private static bool IsPackage(string path) => Path.GetExtension(path).Equals(PackageExtension, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Gets the row which accepts files.
    /// </summary>
    private TreeRow? GetFileTarget(DragEventArgs e, string[] files) =>
        !e.Handled && MediaFiles.HasMedia(files) && !files.Any(IsPackage) && _panel.GetRowAtPoint(e.GetPosition(_panel).Y) is { } row && ContentCommands.CanContainMedia(row.Node)
            ? row
            : null;

    private void OnFilesOver(object? sender, DragEventArgs e)
    {
        ScrollNearEdge(e.GetPosition(_scroll).Y);

        var files = GetFiles(e);
        _isFileDragged = MediaFiles.HasMedia(files);
        ExpandLater(_isFileDragged && !e.Handled ? _panel.GetRowAtPoint(e.GetPosition(_panel).Y) : null);

        var target = GetFileTarget(e, files);
        ShowFileTarget(target);

        if (target != null)
        {
            e.DragEffects = DragDropEffects.Copy;
            e.Handled = true;
        }
    }

    private void ScrollNearEdge(double y)
    {
        var shift = y < ScrollZone ? y - ScrollZone : Math.Max(0, y - _scroll.Bounds.Height + ScrollZone);

        if (shift != 0)
        {
            _panel.Offset = _panel.Offset.WithY(_panel.Offset.Y + shift / 2);
        }
    }

    private void ShowFileTarget(TreeRow? row)
    {
        foreach (var view in _panel.RealizedViews)
        {
            var isTarget = row != null && view.Row == row;

            if (view.IsDropTarget != isTarget)
            {
                view.IsDropTarget = isTarget;
            }
        }
    }

    private void StopFileDrag()
    {
        _isFileDragged = false;
        ExpandLater(null);
        ShowFileTarget(null);
    }

    private void OnFilesDropped(object? sender, DragEventArgs e)
    {
        StopFileDrag();
        var files = GetFiles(e);

        if (GetFileTarget(e, files) is not { Node: var node })
        {
            return;
        }

        e.Handled = true;

        // Posted: the drag operation must be finished before a message can be shown
        Dispatcher.UIThread.Post(() => EditorUi.Execute(() => ContentCommands.Import(files, node)));
    }

    #endregion
}
