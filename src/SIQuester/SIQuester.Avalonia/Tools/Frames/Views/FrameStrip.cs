using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using SIQuester.Mac.Helpers;
using System.ComponentModel;

namespace SIQuester.Mac.Tools.Frames.Views;

/// <summary>
/// Shows frames of a film in the order of showing. The order is changed by dragging. The data context is a film.
/// </summary>
internal sealed class FrameStrip : ItemsControl
{
    private const double MarkWidth = 3;

    private FilmViewModel? _film;

    protected override Type StyleKeyOverride => typeof(ItemsControl);

    /// <summary>
    /// Raised when the user presses a frame.
    /// </summary>
    public event Action<FrameViewModel>? FramePressed;

    /// <summary>
    /// Raised after a double click on a frame.
    /// </summary>
    public event Action<FrameViewModel>? FrameOpened;

    public FrameStrip()
    {
        Background = Brushes.Transparent; // Empty places must accept dragged frames too
        ItemDrag.SetTarget(this, GetDropPlace);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        _film?.PropertyChanged -= Film_PropertyChanged;
        _film = DataContext as FilmViewModel;
        _film?.PropertyChanged += Film_PropertyChanged;
    }

    private void Film_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(FilmViewModel.SelectedFrame) && _film?.SelectedFrame is { } frame)
        {
            // A new tile gets its place in the layout pass
            Dispatcher.UIThread.Post(() => ContainerFromItem(frame)?.BringIntoView(), DispatcherPriority.Loaded);
        }
    }

    internal void OnPressed(FrameViewModel frame) => FramePressed?.Invoke(frame);

    internal void OnOpened(FrameViewModel frame) => FrameOpened?.Invoke(frame);

    private DropPlace? GetDropPlace(object item, Point point, bool isCopy)
    {
        if (item is not DraggedFrame dragged || dragged.Film != _film)
        {
            return null;
        }

        var tiles = dragged.Film.Frames
            .Select(frame => ContainerFromItem(frame))
            .Select(container => container?.TranslatePoint(default, this) is { } position ? new Rect(position, container.Bounds.Size) : default)
            .ToArray();

        // Frames can take several rows, so the nearest one is selected
        var nearest = Enumerable.Range(0, tiles.Length).MinBy(index => GetDistance(tiles[index], point));
        var tile = tiles[nearest];
        var isAfter = point.X > tile.Center.X;
        var mark = new Rect((isAfter ? tile.Right + 2 : tile.Left - 2) - MarkWidth / 2, tile.Top, MarkWidth, tile.Height);

        return new DropPlace(mark, () => dragged.Film.Move(dragged.Frame, isAfter ? nearest + 1 : nearest));
    }

    /// <summary>
    /// Rows are more important than columns: a frame must not jump to another row.
    /// </summary>
    private static double GetDistance(Rect tile, Point point)
    {
        var vertical = Math.Max(0, Math.Max(tile.Top - point.Y, point.Y - tile.Bottom));
        return vertical * 1000 + Math.Abs(tile.Center.X - point.X);
    }
}
