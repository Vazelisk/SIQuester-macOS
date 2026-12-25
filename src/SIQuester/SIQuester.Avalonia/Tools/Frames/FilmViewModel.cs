using Avalonia.Threading;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services;
using SIQuester.Mac.Tools.Bulk;
using SIQuester.Mac.Tools.Frames.Sources;
using SIQuester.Mac.Tools.MediaOptimizer;
using SIQuester.Mac.Tools.Wizards;
using System.Collections.ObjectModel;

namespace SIQuester.Mac.Tools.Frames;

/// <summary>
/// Defines what happens with a film.
/// </summary>
internal enum FilmState
{
    /// <summary>
    /// Frames will be taken later.
    /// </summary>
    Waiting,

    /// <summary>
    /// Frames are being taken.
    /// </summary>
    Working,

    /// <summary>
    /// The user can change frames and add the film to the package.
    /// </summary>
    Ready,

    /// <summary>
    /// The video cannot be opened.
    /// </summary>
    Failed,

    /// <summary>
    /// The film has been added to the package.
    /// </summary>
    Added,
}

/// <summary>
/// Film with frames for a question.
/// </summary>
internal sealed class FilmViewModel : ToolViewModel
{
    /// <summary>
    /// Separates several answers in the field.
    /// </summary>
    private const string AnswerSeparator = " / ";

    /// <summary>
    /// Neighbour frames of any film differ more.
    /// </summary>
    private static readonly TimeSpan SameMoment = TimeSpan.FromMilliseconds(8);

    private readonly FrameContext _context;
    private readonly FrameTaker _taker;
    private readonly CancellationTokenSource _lifetime = new();

    /// <summary>
    /// Numbers of changes and frames before them.
    /// </summary>
    private readonly Stack<(long Number, FrameViewModel[] Frames)> _history = [];

    /// <summary>
    /// Frames which are being taken one by one at the user's request. The task never fails.
    /// </summary>
    private Task _taking = Task.CompletedTask;

    private long _selectionNumber;
    private string _fileSize = "";

    /// <summary>
    /// Path to the video.
    /// </summary>
    public string Path { get; }

    public string FileName { get; }

    /// <summary>
    /// Titles found in the file name.
    /// </summary>
    public IReadOnlyList<string> FileTitles { get; }

    public FilmViewModel(string path, FrameContext context)
    {
        Path = path;
        FileName = System.IO.Path.GetFileName(path);
        FileTitles = FilmTitle.Parse(path);
        AnswersText = string.Join(AnswerSeparator, FileTitles);

        _context = context;
        _taker = new FrameTaker(context.Storage, new Random());
        Storyboard = new StoryboardViewModel(LoadStoryboardAsync, moment => FindFrame(moment)?.Number ?? 0);
        Frames.CollectionChanged += (_, _) => UpdateFrames();
        UpdateFrames();
    }

    #region State

    public FilmState State
    {
        get;
        private set
        {
            if (Set(ref field, value))
            {
                OnPropertyChanged(nameof(IsWorking));
                OnPropertyChanged(nameof(IsAdded));
                OnPropertyChanged(nameof(HasError));
                OnPropertyChanged(nameof(CanBeAdded));
                OnPropertyChanged(nameof(StateText));
                OnPropertyChanged(nameof(SummaryText));
                OnPropertyChanged(nameof(IsWithoutFrames));
            }
        }
    }

    public bool IsWorking => State == FilmState.Working;

    public bool IsAdded => State == FilmState.Added;

    public bool HasError => State == FilmState.Failed;

    /// <summary>
    /// Are there frames which can be added to the package.
    /// </summary>
    public bool CanBeAdded => State == FilmState.Ready && Frames.Any(frame => frame.Frame != null);

    /// <summary>
    /// Explains the state in the list of films.
    /// </summary>
    public string StateText => State switch
    {
        FilmState.Waiting => Loc.T("в очереди", "in the queue"),
        FilmState.Working when Info == null => Loc.T("открывается…", "opening…"),
        FilmState.Working => Loc.T("выбираются кадры…", "selecting frames…"),
        FilmState.Failed => ErrorText,
        FilmState.Added => PlaceText,
        _ => InfoText
    };

    /// <summary>
    /// Short state for the title of the film: the problem itself is shown near the preview.
    /// </summary>
    public string SummaryText => HasError ? Loc.T("видео не открылось", "the video has not been opened") : StateText;

    /// <summary>
    /// Description of the video. Null until it is opened.
    /// </summary>
    public VideoInfo? Info
    {
        get;
        private set
        {
            if (Set(ref field, value))
            {
                _fileSize = FileSize.Format(new FileInfo(Path) is { Exists: true } file ? file.Length : 0);
                OnPropertyChanged(nameof(InfoText));
                OnPropertyChanged(nameof(StateText));
                OnPropertyChanged(nameof(SummaryText));
            }
        }
    }

    /// <summary>
    /// Duration, size of the picture, size of the file.
    /// </summary>
    public string InfoText => Info == null ? "" : $"{FrameText.Time(Info.Duration)} · {Info.Width}×{Info.Height} · {_fileSize}";

    /// <summary>
    /// Why the video cannot be used.
    /// </summary>
    public string ErrorText { get; private set => Set(ref field, value); } = "";

    /// <summary>
    /// The system does not know the format, so another program is required.
    /// </summary>
    public bool NeedsEngine { get; private set => Set(ref field, value); }

    /// <summary>
    /// Place in the package where the film has been added.
    /// </summary>
    public string PlaceText { get; private set => Set(ref field, value); } = "";

    private void SetError(Exception exception)
    {
        FileLog.Write("Warning", nameof(FilmViewModel), $"{System.IO.Path.GetExtension(Path)}: {exception.Message}");

        var hasFfmpeg = FfmpegLocator.Find(_context.Settings.FfmpegPath) != null;
        ErrorText = FrameText.Error(exception, Path, hasFfmpeg);
        NeedsEngine = !hasFfmpeg && exception is FrameSourceException { Problem: FrameSourceProblem.UnknownFormat or FrameSourceProblem.NoEngine };
        State = FilmState.Failed;
    }

    /// <summary>
    /// Marks the film as added.
    /// </summary>
    /// <param name="place">Theme and question.</param>
    public void SetAdded(string place)
    {
        PlaceText = place;
        State = FilmState.Added;
    }

    /// <summary>
    /// The user has reverted adding or wants to add the film again.
    /// </summary>
    public void SetNotAdded()
    {
        if (State == FilmState.Added)
        {
            State = FilmState.Ready;
        }
    }

    /// <summary>
    /// Puts the film into the queue again.
    /// </summary>
    public void SetWaiting()
    {
        _selectionNumber = _context.CreateChangeNumber();
        State = FilmState.Waiting;
    }

    /// <summary>
    /// The queue has been stopped: the film can be used with its old frames.
    /// </summary>
    public void StopWaiting()
    {
        if (State == FilmState.Waiting && HasFrames)
        {
            State = FilmState.Ready;
        }
    }

    #endregion

    #region Answers

    /// <summary>
    /// Titles typed by the user: "Рио / RIO".
    /// </summary>
    public string AnswersText
    {
        get;
        set
        {
            if (Set(ref field, value ?? ""))
            {
                Answers = AnswerSplitter.Split(field, false);
                OnPropertyChanged(nameof(HasNoAnswer));
            }
        }
    } = "";

    /// <summary>
    /// Right answers of the question.
    /// </summary>
    public IReadOnlyList<string> Answers { get; private set => Set(ref field, value); } = [];

    public bool HasNoAnswer => Answers.Count == 0;

    public void SetAnswers(IReadOnlyList<string> answers)
    {
        AnswersText = string.Join(AnswerSeparator, answers);

        // A title can contain a separator: "Steins;Gate"
        Answers = [.. answers.Select(answer => answer.Trim()).Where(answer => answer.Length > 0).Distinct()];
        OnPropertyChanged(nameof(HasNoAnswer));
    }

    /// <summary>
    /// Path to the picture which is shown with the right answer.
    /// </summary>
    public string? Poster
    {
        get;
        set
        {
            if (Set(ref field, value))
            {
                OnPropertyChanged(nameof(HasPoster));
            }
        }
    }

    public bool HasPoster => Poster != null;

    #endregion

    #region Frames

    /// <summary>
    /// Frames of the question in the order of showing.
    /// </summary>
    public ObservableCollection<FrameViewModel> Frames { get; } = [];

    public bool HasFrames => Frames.Count > 0;

    /// <summary>
    /// The film is opened, but all frames have been removed, so the user has to take new ones.
    /// </summary>
    public bool IsWithoutFrames => State is FilmState.Ready or FilmState.Added && !HasFrames;

    /// <summary>
    /// Number and size of frames.
    /// </summary>
    public string FramesText { get; private set => Set(ref field, value); } = "";

    /// <summary>
    /// Size of all frames in bytes.
    /// </summary>
    public long Length => Frames.Sum(frame => frame.Frame?.Length ?? 0);

    /// <summary>
    /// Raised when frames have been changed.
    /// </summary>
    public event Action? FramesChanged;

    public FrameViewModel? SelectedFrame
    {
        get;
        set
        {
            var old = field;

            if (Set(ref field, value))
            {
                old?.IsSelected = false;
                value?.IsSelected = true;
            }
        }
    }

    public bool CanUndo => _history.Count > 0;

    /// <summary>
    /// Number of the last change of frames.
    /// </summary>
    public long LastChange => _history.TryPeek(out var change) ? change.Number : 0;

    private void UpdateFrames()
    {
        foreach (var (index, frame) in Frames.Index())
        {
            frame.Number = index + 1;
        }

        Storyboard.UpdateNumbers();

        if (SelectedFrame != null && !Frames.Contains(SelectedFrame))
        {
            SelectedFrame = null;
        }

        var count = Frames.Count(frame => frame.Frame != null);
        FramesText = count == 0 ? Loc.T("Кадров нет", "No frames") : $"{FrameText.Frames(count)} · {FileSize.Format(Length)}";
        OnPropertyChanged(nameof(HasFrames));
        OnPropertyChanged(nameof(IsWithoutFrames));
        OnPropertyChanged(nameof(CanBeAdded));
        OnPropertyChanged(nameof(CanUndo));
        FramesChanged?.Invoke();
    }

    /// <summary>
    /// Takes frames from the whole film.
    /// </summary>
    /// <exception cref="OperationCanceledException">The operation has been cancelled, previous frames are kept.</exception>
    public async Task SelectFramesAsync(CancellationToken cancellationToken)
    {
        var settings = _context.Settings;
        var old = Frames.ToArray();
        State = FilmState.Working;
        ShowFrames([.. Enumerable.Range(0, settings.Count).Select(_ => new FrameViewModel())]);
        var places = Frames.ToArray();

        try
        {
            var lostCount = await UseAsync(
                (source, token) => Task.Run(() => _taker.SelectAsync(source, settings, (index, frame) => Dispatcher.UIThread.Post(() => places[index].Frame = frame), token), token),
                cancellationToken);

            // Frames are posted with the same priority, so all of them are shown before the next line
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Default);

            if (old.Length > 0)
            {
                _history.Push((_selectionNumber, old));
            }

            if (lostCount > 0)
            {
                ShowFrames([.. places.Where(frame => frame.Frame != null)]);
            }

            State = FilmState.Ready;
            UpdateFrames();
        }
        catch (OperationCanceledException)
        {
            ShowFrames(old);
            State = old.Length > 0 ? FilmState.Ready : FilmState.Waiting;
            throw;
        }
        catch (Exception exc)
        {
            // Any problem belongs to this film only: other films must be processed
            ShowFrames(old);
            SetError(exc);
        }
    }

    private void ShowFrames(IReadOnlyList<FrameViewModel> frames)
    {
        Frames.Clear();

        foreach (var frame in frames)
        {
            Frames.Add(frame);
        }
    }

    /// <summary>
    /// Changes the list of frames so that it can be reverted.
    /// </summary>
    private void Change(Action action)
    {
        _history.Push((_context.CreateChangeNumber(), [.. Frames]));
        action();
        UpdateFrames();
        SetNotAdded();
    }

    /// <summary>
    /// Takes another frame instead of the given one.
    /// </summary>
    public Task ReplaceAsync(FrameViewModel frame)
    {
        if (frame.IsWaiting)
        {
            return Task.CompletedTask;
        }

        var frames = Frames.Select(item => item.Frame).OfType<TakenFrame>().ToArray();
        return StartTaking(frame, (source, token) => _taker.TakeAnotherAsync(source, _context.Settings, frame.Frame!.Time, frames, token));
    }

    /// <summary>
    /// Takes the frame shown at the given moment.
    /// </summary>
    /// <param name="position">Moment.</param>
    /// <param name="replaced">Frame which must be replaced. If it is null, the new frame is added to the end.</param>
    public Task TakeAsync(TimeSpan position, FrameViewModel? replaced = null)
    {
        if (FindFrame(position) is { } same)
        {
            SelectedFrame = same; // The user sees that this frame is already in the question
            return Task.CompletedTask;
        }

        return StartTaking(replaced, (source, token) => _taker.TakeAsync(source, _context.Settings, position, token), position);
    }

    private Task StartTaking(FrameViewModel? replaced, Func<IFrameSource, CancellationToken, Task<TakenFrame>> take, TimeSpan? position = null) =>
        _taking = Task.WhenAll(_taking, TakeAsync(replaced, take, position));

    /// <summary>
    /// Waits for all requested frames: the user can add the film right after taking the last one.
    /// </summary>
    public Task FinishTakingAsync() => _taking;

    private async Task TakeAsync(FrameViewModel? replaced, Func<IFrameSource, CancellationToken, Task<TakenFrame>> take, TimeSpan? position)
    {
        // An empty place is shown at once, so several frames can be taken without waiting
        var place = replaced ?? new FrameViewModel(null, position);
        var old = Frames.ToArray();

        if (replaced == null)
        {
            Frames.Add(place);
        }
        else
        {
            replaced.IsReplaced = true;
        }

        try
        {
            var frame = await UseAsync(take, CancellationToken.None);
            State = FilmState.Ready;

            if (replaced == null)
            {
                place.Frame = frame;
                _history.Push((_context.CreateChangeNumber(), old));
                UpdateFrames();
            }
            else if (Frames.IndexOf(replaced) is >= 0 and var index)
            {
                var isSelected = SelectedFrame == replaced;
                Change(() => Frames[index] = new FrameViewModel(frame));

                if (isSelected)
                {
                    SelectedFrame = Frames[index];
                }
            }
        }
        catch (Exception exc)
        {
            if (replaced == null)
            {
                Frames.Remove(place);
            }

            if (exc is not OperationCanceledException)
            {
                ProblemFound?.Invoke($"{Loc.T("Не удалось сделать кадр", "The frame has not been taken")}: {FrameText.Error(exc, Path, true)}");
            }
        }
        finally
        {
            place.IsReplaced = false;
        }
    }

    /// <summary>
    /// Raised when a single frame cannot be taken. The film itself can be used further.
    /// </summary>
    public event Action<string>? ProblemFound;

    public void Remove(FrameViewModel frame)
    {
        if (Frames.IndexOf(frame) is >= 0 and var index)
        {
            var isSelected = SelectedFrame == frame;
            Change(() => Frames.RemoveAt(index));

            if (isSelected && Frames.Count > 0)
            {
                SelectedFrame = Frames[Math.Min(index, Frames.Count - 1)];
            }
        }
    }

    /// <summary>
    /// Moves the frame to another place.
    /// </summary>
    /// <param name="frame">Frame.</param>
    /// <param name="index">Position before which the frame is inserted while it is still at the old place.</param>
    public void Move(FrameViewModel frame, int index)
    {
        var oldIndex = Frames.IndexOf(frame);
        var newIndex = Math.Clamp(index > oldIndex ? index - 1 : index, 0, Frames.Count - 1);

        if (oldIndex >= 0 && newIndex != oldIndex)
        {
            Change(() => Frames.Move(oldIndex, newIndex));
        }
    }

    public void Reverse() => Arrange(Frames.Reverse());

    public void Shuffle()
    {
        var frames = Frames.ToArray();

        // Two frames can stay at their places by accident, and the button would seem broken
        do
        {
            Random.Shared.Shuffle(frames);
        }
        while (frames.Length > 1 && frames.SequenceEqual(Frames));

        Arrange(frames);
    }

    private void Arrange(IEnumerable<FrameViewModel> order)
    {
        var frames = order.ToArray();

        if (frames.Length > 1 && !frames.Any(frame => frame.IsWaiting))
        {
            Change(() => ShowFrames(frames));
        }
    }

    public void Clear()
    {
        if (Frames.Count > 0 && !IsWorking)
        {
            Change(Frames.Clear);
        }
    }

    /// <summary>
    /// Reverts the last change of frames.
    /// </summary>
    public void Undo()
    {
        if (!IsWorking && _history.TryPop(out var change))
        {
            // An empty place could be remembered while its frame was being taken
            ShowFrames([.. change.Frames.Where(frame => frame.Frame != null)]);
            SetNotAdded();
        }
    }

    /// <summary>
    /// Returns frames which the film had before.
    /// </summary>
    public void RestoreFrames(IReadOnlyList<FrameViewModel> frames)
    {
        // A film whose work is being cancelled returns its frames itself
        if (!IsWorking && frames.Count > 0 && !frames.SequenceEqual(Frames))
        {
            Change(() => ShowFrames(frames));
        }
    }

    #endregion

    #region Storyboard

    /// <summary>
    /// Small pictures from the whole film.
    /// </summary>
    public StoryboardViewModel Storyboard { get; }

    private Task LoadStoryboardAsync(int count, FrameDistribution distribution, FrameFormat format, Action<TakenFrame> onTaken, CancellationToken cancellationToken) => UseAsync(
        async (source, token) =>
        {
            await Task.Run(() => _taker.SelectSmallAsync(source, _context.Settings, count, distribution, format, onTaken, token), token);
            return true;
        },
        cancellationToken);

    /// <summary>
    /// Finds a frame of the question which shows the same moment.
    /// </summary>
    private FrameViewModel? FindFrame(TimeSpan moment) =>
        Frames.FirstOrDefault(frame => frame.Moment is { } other && (other - moment).Duration() < SameMoment);

    /// <summary>
    /// Adds the frame to the question, replaces the selected frame with it, or removes it if it is already used.
    /// </summary>
    public Task ToggleAsync(CandidateViewModel candidate)
    {
        if (FindFrame(candidate.Frame.Time) is { } used)
        {
            if (!used.IsWaiting)
            {
                Remove(used);
            }

            return Task.CompletedTask;
        }

        return TakeAsync(candidate.Frame.Time, SelectedFrame);
    }

    #endregion

    #region Video

    /// <summary>
    /// Does some work with the opened video.
    /// </summary>
    private async Task<T> UseAsync<T>(Func<IFrameSource, CancellationToken, Task<T>> work, CancellationToken cancellationToken)
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _lifetime.Token);

        return await _context.UseAsync(
            Path,
            (source, token) =>
            {
                Info = source.Info;
                return work(source, token);
            },
            cancellation.Token);
    }

    /// <summary>
    /// Opens the video.
    /// </summary>
    /// <returns>Duration.</returns>
    public Task<TimeSpan> OpenAsync(CancellationToken cancellationToken) => UseAsync((source, _) => Task.FromResult(source.Info.Duration), cancellationToken);

    /// <summary>
    /// Takes a picture for the preview.
    /// </summary>
    public Task<FramePicture> CaptureAsync(TimeSpan position, int maxSize, CancellationToken cancellationToken) =>
        UseAsync((source, token) => source.CaptureAsync(position, maxSize, token), cancellationToken);

    #endregion

    /// <summary>
    /// Creates a content for the package.
    /// </summary>
    public FilmContent CreateContent() => new(
        Answers,
        [.. Frames.Select(frame => frame.Path).OfType<string>()],
        TimeSpan.FromSeconds(_context.Settings.ActualSeconds))
    {
        Poster = Poster,
        HasTitle = _context.Settings.ShowTitle
    };

    /// <remarks>
    /// Is read by VoiceOver in the list of films.
    /// </remarks>
    public override string ToString() => RowText.Join(AnswersText, FileName, StateText);

    protected override void Dispose(bool disposing)
    {
        _lifetime.Cancel();
        Storyboard.Dispose();
        FrameStorage.Delete(Frames.Concat(_history.SelectMany(change => change.Frames)).Select(frame => frame.Path).OfType<string>().Distinct());

        base.Dispose(disposing);
    }
}
