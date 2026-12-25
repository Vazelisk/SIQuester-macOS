using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using SIQuester.Mac.Helpers;

namespace SIQuester.Mac.Tools.Frames.Views;

/// <summary>
/// Shows frames of all films, so the user can look through them quickly.
/// </summary>
internal sealed partial class FilmListView : UserControl
{
    private FrameGrabberViewModel? ViewModel => DataContext as FrameGrabberViewModel;

    public FilmListView()
    {
        InitializeComponent();
        selectAllButton.Click += (_, _) => ViewModel?.Batch.SelectFrames();
        retryButton.Click += (_, _) => ViewModel?.Retry();
        titlesButton.Click += (_, _) => this.FindAncestor<FrameGrabberWindow>()?.PasteTitles();
        enlarged.PointerPressed += (_, _) => SetEnlarged(false);
    }

    /// <summary>
    /// Shows the film in detail.
    /// </summary>
    public void Open(FilmViewModel film)
    {
        SetEnlarged(false);
        ViewModel?.CurrentFilm = film;
        ViewModel?.IsList = false;
    }

    public void Remove(FilmViewModel film) => ViewModel?.Remove(film);

    public void Select(FilmViewModel film) => ViewModel?.CurrentFilm = film;

    /// <summary>
    /// Selects the frame, so keys of the list change it.
    /// </summary>
    public void SelectFrame(FilmViewModel film, FrameViewModel frame)
    {
        Select(film);
        film.SelectedFrame = frame;
        FocusFilms();
    }

    /// <summary>
    /// Shows the selected frame in a big size.
    /// </summary>
    public void Enlarge() => SetEnlarged(true);

    /// <summary>
    /// Moves the focus to the current film, so keys of the list work.
    /// </summary>
    public void FocusFilms() => films.FocusRow(ViewModel?.CurrentFilm);

    /// <summary>
    /// Starts typing of the title of a neighbour film.
    /// </summary>
    /// <param name="film">Current film.</param>
    /// <param name="offset">1 for the next film, -1 for the previous one.</param>
    public void FocusAnswers(FilmViewModel film, int offset)
    {
        if (ViewModel?.Films is not { } items || items.ElementAtOrDefault(items.IndexOf(film) + offset) is not { } target)
        {
            FocusFilms(); // The last title has been typed
            return;
        }

        films.ScrollIntoView(target);

        // The row is created by the layout pass
        Dispatcher.UIThread.Post(() => films.ContainerFromItem(target)?.FindDescendant<FilmRow>()?.FocusAnswers(), DispatcherPriority.Loaded);
    }

    #region Big picture

    private bool IsEnlarged => enlarged.IsVisible;

    private void SetEnlarged(bool isEnlarged)
    {
        enlarged.IsVisible = isEnlarged && ViewModel?.CurrentFilm?.SelectedFrame != null;
        UpdateEnlarged();
    }

    private void UpdateEnlarged()
    {
        if (!IsEnlarged || ViewModel?.CurrentFilm is not { } film || film.SelectedFrame is not { } frame)
        {
            enlarged.IsVisible = false;
            enlargedPicture.Path = null;
            return;
        }

        enlargedPicture.Path = frame.Path;

        enlargedText.Text = Loc.T(
            $"{film.AnswersText}: кадр {frame.Number} из {film.Frames.Count}, {frame.TimeText}\n← → — соседние кадры, ↑ ↓ — фильмы, R — другой кадр, ⌫ — убрать, пробел — закрыть",
            $"{film.AnswersText}: frame {frame.Number} of {film.Frames.Count}, {frame.TimeText}\n← →: other frames, ↑ ↓: films, R: another frame, ⌫: remove, space: close");
    }

    #endregion

    #region Keyboard

    /// <summary>
    /// Processes keys which work only in the list.
    /// </summary>
    /// <returns>Has the key been processed.</returns>
    public bool ProcessKey(KeyEventArgs e)
    {
        if (ViewModel is not { CurrentFilm: { } film } viewModel)
        {
            return false;
        }

        switch (e.Key, e.KeyModifiers)
        {
            case (Key.Space, KeyModifiers.None):
                film.SelectedFrame ??= film.Frames.FirstOrDefault();
                SetEnlarged(!IsEnlarged);
                return true;

            case (Key.Escape, KeyModifiers.None) when IsEnlarged:
                SetEnlarged(false);
                return true;

            case (Key.Enter, KeyModifiers.None):
                Open(film);
                return true;

            case (Key.Left or Key.Right, KeyModifiers.None):
                SelectFrame(film, film.SelectedFrame == null
                    ? e.Key == Key.Left ? film.Frames.Count - 1 : 0
                    : film.Frames.IndexOf(film.SelectedFrame) + (e.Key == Key.Left ? -1 : 1));
                return true;

            case (Key.Up or Key.Down, KeyModifiers.None):
                SelectFilm(viewModel, film, e.Key == Key.Up ? -1 : 1);
                return true;
        }

        var frame = film.SelectedFrame;

        if (!FrameKeys.Process(film, e))
        {
            return false;
        }

        if (IsEnlarged && e.Key == Key.R && frame != null)
        {
            _ = ShowReplacedAsync(film);
        }

        UpdateEnlarged();
        return true;
    }

    /// <summary>
    /// Shows the new frame when it has been taken.
    /// </summary>
    private async Task ShowReplacedAsync(FilmViewModel film)
    {
        while (film.SelectedFrame is { IsWaiting: true })
        {
            await Task.Delay(50);
        }

        UpdateEnlarged();
    }

    private void SelectFrame(FilmViewModel film, int index)
    {
        if (film.Frames.ElementAtOrDefault(index) is { } frame)
        {
            film.SelectedFrame = frame;
            UpdateEnlarged();
        }
    }

    /// <summary>
    /// Goes to a neighbour film. The frame with the same number is selected there.
    /// </summary>
    private void SelectFilm(FrameGrabberViewModel viewModel, FilmViewModel film, int offset)
    {
        if (viewModel.Films.ElementAtOrDefault(viewModel.Films.IndexOf(film) + offset) is not { } next)
        {
            return;
        }

        var index = film.SelectedFrame == null ? -1 : film.Frames.IndexOf(film.SelectedFrame);
        viewModel.CurrentFilm = next;
        FocusFilms();

        if (index >= 0 && next.Frames.Count > 0)
        {
            SelectFrame(next, Math.Min(index, next.Frames.Count - 1));
        }

        UpdateEnlarged();
    }

    #endregion
}
