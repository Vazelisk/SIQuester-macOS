using Avalonia.Controls;
using Avalonia.Input;
using SIQuester.Mac.Helpers;

namespace SIQuester.Mac.Tools.Frames.Views;

/// <summary>
/// Shows a frame of the question. It can be replaced, removed or dragged to another place.
/// </summary>
internal sealed partial class FrameTile : UserControl
{
    private bool _isPressedTwice;

    private FrameViewModel? Frame => DataContext as FrameViewModel;

    private FrameStrip? Strip => this.FindAncestor<FrameStrip>();

    private FilmViewModel? Film => Strip?.DataContext as FilmViewModel;

    public FrameTile()
    {
        InitializeComponent();

        anotherButton.Click += (_, e) =>
        {
            e.Handled = true;

            if (Frame is { } frame)
            {
                _ = Film?.ReplaceAsync(frame);
            }
        };

        removeButton.Click += (_, e) =>
        {
            e.Handled = true;

            if (Frame is { } frame)
            {
                Film?.Remove(frame);
            }
        };
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);

        if (Frame is not { IsWaiting: false } frame || Film is not { } film)
        {
            return;
        }

        _isPressedTwice = e.ClickCount == 2;
        Strip?.OnPressed(frame);
        ItemDrag.Prepare(this, new DraggedFrame(film, frame), $"{Loc.T("Кадр", "Frame")} {frame.Number}", e);
    }

    /// <remarks>
    /// Is not called after dragging, so a frame which is dragged twice in a row is not opened.
    /// </remarks>
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);

        if (_isPressedTwice && Frame is { IsWaiting: false } frame)
        {
            Strip?.OnOpened(frame);
        }

        _isPressedTwice = false;
    }
}

/// <summary>
/// Frame which is being dragged.
/// </summary>
internal sealed record DraggedFrame(FilmViewModel Film, FrameViewModel Frame);
