using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Views.Editors;
using SIQuester.Mac.Views.Flat;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Views;

/// <content>
/// Dragging of package items and dropping of files.
/// </content>
public sealed partial class FlatDocView
{
    /// <summary>
    /// Distance to the edge where files dragged from Finder scroll the tiles. Items of the application are scrolled by <see cref="ItemDrag" />.
    /// </summary>
    private const double ScrollZone = 40;

    /// <summary>
    /// Highlights the place for files dragged from Finder.
    /// </summary>
    private readonly Border _dropArea = new() { Classes = { "dropArea" }, IsHitTestVisible = false, IsVisible = false };

    /// <summary>
    /// Explains what will happen with dropped media.
    /// </summary>
    private readonly Border _dropHint = new()
    {
        Classes = { "dropHint" },
        IsHitTestVisible = false,
        IsVisible = false,
        Child = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis, MaxLines = 1 }
    };

    private FlatDropTargets? _dropTargets;

    /// <summary>
    /// Window which is listened to while an item is being dragged over the tiles.
    /// </summary>
    private TopLevel? _dragWindow;

    /// <summary>
    /// Has the hint been updated since the last movement of the pointer. Otherwise the item is outside of the tiles.
    /// </summary>
    private bool _isHintActual;

    private void InitializeDragging()
    {
        overlay.Children.Add(_dropArea);
        overlay.Children.Add(_dropHint);

        ItemDrag.SetTarget(tiles, GetDropPlace);
        ItemDrag.SetTarget(roundStrip, GetTabDropPlace);

        DragDrop.SetAllowDrop(tiles, true);
        tiles.AddHandler(DragDrop.DragOverEvent, OnFilesDragOver);
        tiles.AddHandler(DragDrop.DragLeaveEvent, OnFilesDragLeave);
        tiles.AddHandler(DragDrop.DropEvent, OnFilesDrop);

        DragDrop.SetAllowDrop(roundStrip, true);
        roundStrip.AddHandler(DragDrop.DragOverEvent, OnFilesDragOverTab);
    }

    #region Places

    /// <summary>
    /// Gets the area of a control in the coordinates of the tiles.
    /// </summary>
    private Rect GetArea(Visual control) => control.TranslatePoint(default, tiles) is { } position ? new Rect(position, control.Bounds.Size) : default;

    private Rect ClipToTiles(Rect area) => area.Intersect(new Rect(tiles.Bounds.Size));

    private FlatHit? HitTest(Point point)
    {
        FlatRowView? lowest = null;

        foreach (var row in GetRowViews())
        {
            var area = GetArea(row);

            if (point.Y >= area.Top && point.Y < area.Bottom)
            {
                var cell = row.Cells
                    .Where(item => item.Cell.Kind != FlatCellKind.RoundPanel)
                    .OrderByDescending(item => item.ZIndex)
                    .FirstOrDefault(item => GetArea(item).Contains(point));

                var position = point - area.Position;
                return new FlatHit(row, cell, cell?.Cell.Block ?? row.Row.Data.GetBlock(position.X), position);
            }

            if (row.Row == _rows[^1])
            {
                lowest = row;
            }
        }

        return lowest != null && GetArea(lowest) is var last && point.Y >= last.Bottom
            ? new FlatHit(lowest, null, lowest.Row.Data.GetBlock(point.X - last.X), new Point(point.X - last.X, last.Height - 1), true)
            : null;
    }

    private DropPlace? GetDropPlace(object item, Point point, bool isCopy)
    {
        WatchDragging();
        HideFloatingPanel(item is not IItemViewModel);

        var place = HitTest(point) is { } hit ? _dropTargets?.GetPlace(item, hit, isCopy) : null;
        ShowDropHint(place?.Hint, point);

        return place?.Place is { } result ? result with { Mark = ClipToTiles(result.Mark) } : null;
    }

    /// <summary>
    /// An item dragged over a round name shows this round.
    /// </summary>
    private DropPlace? GetTabDropPlace(object item, Point point, bool isCopy)
    {
        if (roundStrip.GetTab(point) is not var (round, area))
        {
            return null;
        }

        ShowRound(round, false);
        return _dropTargets?.GetTabPlace(item, round, area, point, isCopy);
    }

    #endregion

    #region Files from Finder

    /// <summary>
    /// Gets media files in the order of their names. Folders are replaced with files they contain.
    /// Other files are not included: packages and texts are processed by the document page and by the main window.
    /// </summary>
    private static IReadOnlyList<string> GetFiles(DragEventArgs e)
    {
        var paths = (e.DataTransfer.TryGetFiles() ?? []).Select(file => file.TryGetLocalPath()).OfType<string>();
        return MediaFiles.Collect(paths.Where(path => MediaFiles.HasMedia([path])));
    }

    private void OnFilesDragOver(object? sender, DragEventArgs e)
    {
        var point = e.GetPosition(tiles);
        ScrollNearEdge(point);

        if (GetFiles(e) is not { Count: > 0 } files)
        {
            return;
        }

        HideFloatingPanel(true);
        var place = HitTest(point) is { } hit ? _dropTargets?.GetPlace(files, hit) : null;

        _dropArea.IsVisible = place != null;
        ShowDropHint(place?.Hint, point);

        if (place == null)
        {
            return;
        }

        var area = ClipToTiles(place.Value.Place.Mark);
        _dropArea.Width = area.Width;
        _dropArea.Height = area.Height;
        Canvas.SetLeft(_dropArea, area.X);
        Canvas.SetTop(_dropArea, area.Y);

        e.DragEffects = DragDropEffects.Copy;
        e.Handled = true;
    }

    private void OnFilesDragOverTab(object? sender, DragEventArgs e)
    {
        if (roundStrip.GetTab(e.GetPosition(roundStrip)) is var (round, _))
        {
            ShowRound(round, false);
        }
    }

    private void OnFilesDragLeave(object? sender, RoutedEventArgs e) => HideFileMarks();

    private void HideFileMarks()
    {
        _dropArea.IsVisible = false;
        HideDropHint();
        PlaceOverlays(); // The floating panel was hidden
    }

    private void OnFilesDrop(object? sender, DragEventArgs e)
    {
        HideFileMarks();

        if (GetFiles(e) is not { Count: > 0 } files || HitTest(e.GetPosition(tiles)) is not { } hit || _dropTargets?.GetPlace(files, hit) is not { } place)
        {
            return;
        }

        e.DragEffects = DragDropEffects.Copy;
        e.Handled = true;

        // Posted: the system must finish dragging before a message can be shown
        Dispatcher.UIThread.Post(() => EditorUi.Execute(place.Place.Drop));
    }

    private void ScrollNearEdge(Point point)
    {
        ScrollBy(new Vector(GetShift(point.X, tiles.Bounds.Width), GetShift(point.Y, tiles.Bounds.Height)));

        static double GetShift(double position, double size) =>
            (position < ScrollZone ? position - ScrollZone : Math.Max(0, position - size + ScrollZone)) / 2;
    }

    #endregion

    #region Hint

    private void ShowDropHint(string? text, Point point)
    {
        _dropHint.IsVisible = text != null;
        _isHintActual = true;

        if (text == null)
        {
            return;
        }

        ((TextBlock)_dropHint.Child!).Text = text;
        _dropHint.Measure(Size.Infinity);

        Canvas.SetLeft(_dropHint, Math.Max(0, Math.Min(point.X + 12, overlay.Bounds.Width - _dropHint.DesiredSize.Width)));
        Canvas.SetTop(_dropHint, point.Y > 40 ? point.Y - 34 : point.Y + 42);
    }

    private void HideDropHint() => _dropHint.IsVisible = false;

    /// <summary>
    /// There is no event when an item leaves the tiles or when dragging is finished, so the input of the window is watched.
    /// </summary>
    private void WatchDragging()
    {
        if (_dragWindow == null && ItemDrag.IsActive && TopLevel.GetTopLevel(this) is { } window)
        {
            _dragWindow = window;
            window.AddHandler(PointerMovedEvent, OnPointerMovedWhileDragging, RoutingStrategies.Bubble, true);
            window.AddHandler(PointerReleasedEvent, OnDraggingFinished, RoutingStrategies.Bubble, true);
            window.AddHandler(KeyUpEvent, OnDraggingFinished, RoutingStrategies.Bubble, true);
        }
    }

    private void OnPointerMovedWhileDragging(object? sender, PointerEventArgs e)
    {
        if (!_isHintActual)
        {
            HideDropHint();
        }

        _isHintActual = false;
        OnDraggingFinished(sender, e);
    }

    private void OnDraggingFinished(object? sender, RoutedEventArgs e)
    {
        if (ItemDrag.IsActive || _dragWindow is not { } window)
        {
            return;
        }

        _dragWindow = null;
        window.RemoveHandler(PointerMovedEvent, OnPointerMovedWhileDragging);
        window.RemoveHandler(PointerReleasedEvent, OnDraggingFinished);
        window.RemoveHandler(KeyUpEvent, OnDraggingFinished);

        HideDropHint();
        PlaceOverlays(); // The floating panel was hidden
    }

    #endregion
}
