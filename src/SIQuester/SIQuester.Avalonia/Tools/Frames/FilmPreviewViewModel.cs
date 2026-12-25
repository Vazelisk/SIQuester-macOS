using Avalonia.Media.Imaging;
using SIQuester.Mac.Tools.Bulk;

namespace SIQuester.Mac.Tools.Frames;

/// <summary>
/// Shows a moment of the film selected by the user.
/// </summary>
/// <remarks>
/// While the user drags the time line, only the last requested moment matters, so moments between it and the shown one are skipped.
/// </remarks>
internal sealed class FilmPreviewViewModel : ToolViewModel
{
    /// <summary>
    /// The picture must be clear on screens with a high density too.
    /// </summary>
    private const int PictureSize = 1280;

    /// <summary>
    /// Usual length of a frame. It is used until the real one is known.
    /// </summary>
    private const double DefaultFrameRate = 24;

    private FilmViewModel? _film;
    private CancellationTokenSource _cancellation = new();
    private TimeSpan? _requested;

    /// <summary>
    /// Beginning of the last requested frame. Steps are counted from it, so quick presses of a key are not lost.
    /// </summary>
    private TimeSpan _frameStart;

    private Bitmap? _previousPicture;
    private bool _isWorking;

    /// <summary>
    /// Picture of the film.
    /// </summary>
    public Bitmap? Picture
    {
        get;
        private set
        {
            var old = field;

            if (Set(ref field, value))
            {
                // The old picture can be still drawn at this moment, so the one before it is released
                _previousPicture?.Dispose();
                _previousPicture = old;
                OnPropertyChanged(nameof(HasPicture));
            }
        }
    }

    public bool HasPicture => Picture != null;

    /// <summary>
    /// The picture of the required moment is being loaded.
    /// </summary>
    public bool IsLoading { get; private set => Set(ref field, value); }

    /// <summary>
    /// Film duration. Zero until the film is opened.
    /// </summary>
    public TimeSpan Duration
    {
        get;
        private set
        {
            if (Set(ref field, value))
            {
                OnPropertyChanged(nameof(DurationText));
            }
        }
    }

    /// <summary>
    /// Moment selected by the user.
    /// </summary>
    public TimeSpan Position
    {
        get;
        private set
        {
            if (Set(ref field, value))
            {
                OnPropertyChanged(nameof(PositionText));
            }
        }
    }

    public string PositionText => FrameText.ExactTime(Position);

    public string DurationText => FrameText.Time(Duration);

    /// <summary>
    /// Why the required moment cannot be shown. Null if everything is all right.
    /// </summary>
    public Exception? Problem { get; private set => Set(ref field, value); }

    /// <summary>
    /// Shows another film.
    /// </summary>
    /// <param name="film">Film or null to clear the picture.</param>
    /// <param name="part">Part of the film from 0 to 1 which is shown first.</param>
    public void SetFilm(FilmViewModel? film, double part = 0.1)
    {
        _cancellation.Cancel();
        _cancellation = new CancellationTokenSource();
        (_film, _requested, _isWorking) = (film, null, false);
        (Picture, Problem, IsLoading, Position, Duration) = (null, null, false, TimeSpan.Zero, film?.Info?.Duration ?? TimeSpan.Zero);

        if (film != null)
        {
            _ = OpenAsync(film, part, _cancellation.Token);
        }
    }

    private async Task OpenAsync(FilmViewModel film, double part, CancellationToken cancellationToken)
    {
        IsLoading = true;

        try
        {
            // The duration is necessary to select a moment
            Duration = await film.OpenAsync(cancellationToken);
            SeekTo(Duration * part);
        }
        catch (OperationCanceledException)
        {
            // Another film has been selected
        }
        catch (Exception exc)
        {
            (IsLoading, Problem) = (false, exc);
        }
    }

    /// <summary>
    /// Shows the moment.
    /// </summary>
    public void SeekTo(TimeSpan position) => Request(position, position);

    /// <summary>
    /// Goes forward or back.
    /// </summary>
    public void Shift(TimeSpan offset) => SeekTo(Position + offset);

    /// <summary>
    /// Shows the next or the previous frame.
    /// </summary>
    /// <param name="direction">1 or -1.</param>
    public void Step(int direction)
    {
        // The middle of the frame is requested: rounding of time cannot lead to its neighbour then
        var start = _frameStart + GetFrameLength() * direction;
        Request(start + GetFrameLength() / 2, start);
    }

    /// <param name="moment">Moment inside the frame.</param>
    /// <param name="start">Beginning of the frame.</param>
    private void Request(TimeSpan moment, TimeSpan start)
    {
        if (_film == null || Duration == TimeSpan.Zero)
        {
            return;
        }

        var last = Duration - GetFrameLength();
        Position = _frameStart = start < TimeSpan.Zero ? TimeSpan.Zero : start > last ? last : start;
        _requested = moment < TimeSpan.Zero ? TimeSpan.Zero : start > last ? last + GetFrameLength() / 2 : moment;

        if (!_isWorking)
        {
            _ = ShowAsync(_film, _cancellation.Token);
        }
    }

    private TimeSpan GetFrameLength() => TimeSpan.FromSeconds(1 / (_film?.Info is { FrameRate: > 0 } info ? info.FrameRate : DefaultFrameRate));

    private async Task ShowAsync(FilmViewModel film, CancellationToken cancellationToken)
    {
        (_isWorking, IsLoading) = (true, true);

        while (_requested is { } position)
        {
            _requested = null;

            try
            {
                var frame = await film.CaptureAsync(position, PictureSize, cancellationToken);
                var picture = await Task.Run(() => new Bitmap(new MemoryStream(frame.Data, false)), cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();

                (Picture, Problem) = (picture, null);

                if (_requested == null)
                {
                    Position = _frameStart = frame.Time; // The exact time of the shown frame
                }
            }
            catch (OperationCanceledException)
            {
                return; // Another film has been selected, and it has its own loading
            }
            catch (Exception exc)
            {
                Problem = exc; // Other moments of the film can be all right
            }
        }

        (_isWorking, IsLoading) = (false, false);
    }

    protected override void Dispose(bool disposing)
    {
        SetFilm(null);
        base.Dispose(disposing);
    }
}
