using Avalonia.Threading;
using SIQuester.Mac.Services;
using SIQuester.Mac.Tools.Bulk;
using SIQuester.Mac.Tools.Frames.Sources;
using System.Collections.ObjectModel;

namespace SIQuester.Mac.Tools.Frames;

/// <summary>
/// Small pictures from the whole film. The user clicks them to select frames.
/// </summary>
/// <param name="load">Takes pictures: gets their number, distribution, format and the receiver of pictures.</param>
/// <param name="getNumber">Gets the position of the frame in the question or zero if it is not used.</param>
internal sealed class StoryboardViewModel(StoryboardViewModel.Loader load, Func<TimeSpan, int> getNumber) : ToolViewModel
{
    /// <summary>
    /// Number of pictures shown at once.
    /// </summary>
    private const int PictureCount = 24;

    private static readonly FrameFormat Format = new(400, 80);

    private CancellationTokenSource? _loading;

    public delegate Task Loader(int count, FrameDistribution distribution, FrameFormat format, Action<TakenFrame> onTaken, CancellationToken cancellationToken);

    public ObservableCollection<CandidateViewModel> Pictures { get; } = [];

    public bool IsLoading { get; private set => Set(ref field, value); }

    /// <summary>
    /// Shows pictures if they have not been shown yet.
    /// </summary>
    public Task LoadAsync() => Pictures.Count > 0 || IsLoading ? Task.CompletedTask : LoadAsync(FrameDistribution.Even);

    /// <summary>
    /// Shows other pictures.
    /// </summary>
    public Task LoadOthersAsync() => LoadAsync(FrameDistribution.Random);

    private async Task LoadAsync(FrameDistribution distribution)
    {
        _loading?.Cancel();
        var loading = _loading = new CancellationTokenSource();
        IsLoading = true;
        Clear();

        try
        {
            await load(PictureCount, distribution, Format, frame => Dispatcher.UIThread.Post(() => Show(frame, loading.Token)), loading.Token);

            // Pictures are posted with the same priority, so all of them are shown before the next line
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Default);
        }
        catch (OperationCanceledException)
        {
            // The user has gone to another film
        }
        catch (FrameSourceException)
        {
            // The film itself shows the problem
        }
        catch (Exception exc) when (exc is IOException or UnauthorizedAccessException)
        {
            FileLog.Write("Warning", nameof(StoryboardViewModel), exc.Message);
        }
        finally
        {
            if (_loading == loading)
            {
                IsLoading = false;
            }
        }
    }

    private void Show(TakenFrame frame, CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            FrameStorage.Delete([frame.Path]);
            return;
        }

        // Several pictures can be taken at the same time and come in another order
        var index = Pictures.TakeWhile(item => item.Frame.Time < frame.Time).Count();
        Pictures.Insert(index, new CandidateViewModel(frame) { Number = getNumber(frame.Time) });
    }

    /// <summary>
    /// Stops loading. Pictures are loaded again when the film is shown next time.
    /// </summary>
    public void Stop()
    {
        if (IsLoading)
        {
            _loading?.Cancel();
            Clear();
        }
    }

    /// <summary>
    /// Updates marks after a change of frames of the question.
    /// </summary>
    public void UpdateNumbers()
    {
        foreach (var picture in Pictures)
        {
            picture.Number = getNumber(picture.Frame.Time);
        }
    }

    private void Clear()
    {
        var files = Pictures.Select(picture => picture.Path).ToArray();
        Pictures.Clear();
        FrameStorage.Delete(files);
    }

    protected override void Dispose(bool disposing)
    {
        _loading?.Cancel();
        Clear();
        base.Dispose(disposing);
    }
}

/// <summary>
/// Small picture of a film which can be added to the question.
/// </summary>
internal sealed class CandidateViewModel(TakenFrame frame) : ToolViewModel
{
    public TakenFrame Frame { get; } = frame;

    public string Path => Frame.Path;

    public string TimeText { get; } = FrameText.Time(frame.Time);

    /// <summary>
    /// Position in the question. Zero if the frame is not used.
    /// </summary>
    public int Number
    {
        get;
        set
        {
            if (Set(ref field, value))
            {
                OnPropertyChanged(nameof(IsUsed));
            }
        }
    }

    public bool IsUsed => Number > 0;
}
