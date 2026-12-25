using Avalonia.Controls;
using Avalonia.Input;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tools.Wizards.Views;

namespace SIQuester.Mac.Tools.Frames.Views;

/// <summary>
/// Shows the picture which is added to the right answer. The data context is a film.
/// </summary>
internal sealed partial class PosterView : UserControl
{
    private FilmViewModel? Film => DataContext as FilmViewModel;

    public PosterView()
    {
        InitializeComponent();
        FileDropBehavior.Attach(this, paths => this.FindAncestor<FrameGrabberWindow>()?.DropFiles(paths, Film));

        removeButton.Click += (_, e) =>
        {
            e.Handled = true;
            Film?.Poster = null;
        };
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);

        if (e is { InitialPressMouseButton: MouseButton.Left, Handled: false } && Film is { } film)
        {
            this.FindAncestor<FrameGrabberWindow>()?.SelectPoster(film);
        }
    }
}
