using Avalonia.Controls;
using Avalonia.Input;
using System.ComponentModel;

namespace SIQuester.Mac.Tools.Frames.Views;

/// <summary>
/// Shows one film: selection of moments, small pictures from the whole film and frames of the question.
/// </summary>
internal sealed partial class FilmView : UserControl
{
    private static readonly TimeSpan ShortStep = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan LongStep = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Part of the height which can be taken by frames of the question: the preview is more important.
    /// </summary>
    private const double MaxStripPart = 0.28;

    /// <summary>
    /// Two rows of frames.
    /// </summary>
    private const double MinStripHeight = 112;

    private FrameGrabberViewModel? _viewModel;
    private FilmViewModel? _film;

    public FilmView()
    {
        InitializeComponent();

        timeline.Sought += position => _viewModel?.Preview.SeekTo(position);
        back10Button.Click += (_, _) => _viewModel?.Preview.Shift(-LongStep);
        back1Button.Click += (_, _) => _viewModel?.Preview.Shift(-ShortStep);
        previousButton.Click += (_, _) => _viewModel?.Preview.Step(-1);
        nextButton.Click += (_, _) => _viewModel?.Preview.Step(1);
        forward1Button.Click += (_, _) => _viewModel?.Preview.Shift(ShortStep);
        forward10Button.Click += (_, _) => _viewModel?.Preview.Shift(LongStep);

        takeButton.Click += (_, _) => Take(false);
        replaceButton.Click += (_, _) => Take(true);
        retryButton.Click += (_, _) => _viewModel?.Retry();
        otherPicturesButton.Click += (_, _) => _ = _film?.Storyboard.LoadOthersAsync();

        selectButton.Click += (_, _) => SelectAgain();
        shuffleButton.Click += (_, _) => _film?.Shuffle();
        reverseButton.Click += (_, _) => _film?.Reverse();
        clearButton.Click += (_, _) => _film?.Clear();
        undoButton.Click += (_, _) => _film?.Undo();
        strip.FramePressed += OnFramePressed;
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        stripScroll.MaxHeight = Math.Max(MinStripHeight, e.NewSize.Height * MaxStripPart);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        _viewModel?.PropertyChanged -= ViewModel_PropertyChanged;
        _viewModel = DataContext as FrameGrabberViewModel;
        _viewModel?.PropertyChanged += ViewModel_PropertyChanged;
        UpdateFilm();
    }

    private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(FrameGrabberViewModel.CurrentFilm))
        {
            UpdateFilm();
        }
    }

    private void UpdateFilm()
    {
        _film?.FramesChanged -= UpdateMarks;
        _film = _viewModel?.CurrentFilm;
        _film?.FramesChanged += UpdateMarks;
        storyboardScroll.Offset = default;
        UpdateMarks();
    }

    private void UpdateMarks() => timeline.SetMarks([.. (_film?.Frames ?? []).Where(frame => frame.Frame != null).Select(frame => (frame.Number, frame.Frame!.Time))]);

    /// <summary>
    /// Takes the shown frame.
    /// </summary>
    /// <param name="isReplacing">Put it instead of the selected one.</param>
    private void Take(bool isReplacing)
    {
        if (_viewModel is { Preview: { HasPicture: true } preview } && _film is { IsWorking: false } film)
        {
            _ = film.TakeAsync(preview.Position, isReplacing ? film.SelectedFrame : null);
        }
    }

    private void SelectAgain()
    {
        if (_film != null)
        {
            _viewModel?.SelectAgain(_film);
        }
    }

    /// <summary>
    /// The pressed frame is shown in a big size. The second press removes the selection.
    /// </summary>
    private void OnFramePressed(FrameViewModel frame)
    {
        if (_film == null || frame.Frame == null)
        {
            return;
        }

        _film.SelectedFrame = _film.SelectedFrame == frame ? null : frame;
        _viewModel?.Preview.SeekTo(frame.Frame.Time);
    }

    private void OnPicturePressed(object? sender, PointerPressedEventArgs e)
    {
        // The second press of a double click would cancel the first one
        if (sender is Control { DataContext: CandidateViewModel candidate } control
            && e.ClickCount == 1
            && e.GetCurrentPoint(control).Properties.IsLeftButtonPressed
            && _film is { IsWorking: false } film)
        {
            _viewModel?.Preview.SeekTo(candidate.Frame.Time);
            _ = film.ToggleAsync(candidate);
        }
    }

    /// <summary>
    /// Processes keys which work only while one film is shown.
    /// </summary>
    /// <returns>Has the key been processed.</returns>
    public bool ProcessKey(KeyEventArgs e)
    {
        if (_viewModel is not { } viewModel || _film is not { } film)
        {
            return false;
        }

        switch (e.Key, e.KeyModifiers)
        {
            case (Key.Space, KeyModifiers.None):
                Take(false);
                break;

            case (Key.Space, KeyModifiers.Shift):
                Take(true);
                break;

            case (Key.Left or Key.Right, KeyModifiers.None):
                viewModel.Preview.Shift(e.Key == Key.Left ? -ShortStep : ShortStep);
                break;

            case (Key.Left or Key.Right, KeyModifiers.Shift):
                viewModel.Preview.Shift(e.Key == Key.Left ? -LongStep : LongStep);
                break;

            case (Key.Left or Key.Right, KeyModifiers.Alt):
                viewModel.Preview.Step(e.Key == Key.Left ? -1 : 1);
                break;

            case (Key.Home, KeyModifiers.None):
                viewModel.Preview.SeekTo(TimeSpan.Zero);
                break;

            case (Key.End, KeyModifiers.None):
                viewModel.Preview.SeekTo(viewModel.Preview.Duration);
                break;

            case ( >= Key.D1 and <= Key.D9, KeyModifiers.None):
                if (film.Frames.ElementAtOrDefault(e.Key - Key.D1) is { } frame)
                {
                    OnFramePressed(frame);
                }

                break;

            default:
                return FrameKeys.Process(film, e);
        }

        return true;
    }
}
