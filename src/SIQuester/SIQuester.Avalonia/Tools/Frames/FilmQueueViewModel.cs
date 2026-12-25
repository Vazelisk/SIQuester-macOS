using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tools.Bulk;

namespace SIQuester.Mac.Tools.Frames;

/// <summary>
/// Takes frames from films one after another in background.
/// </summary>
/// <param name="films">All films.</param>
/// <param name="context">Shared objects.</param>
/// <param name="getCurrent">Gets the film shown to the user: it goes first.</param>
internal sealed class FilmQueueViewModel(IReadOnlyCollection<FilmViewModel> films, FrameContext context, Func<FilmViewModel?> getCurrent) : ToolViewModel
{
    private CancellationTokenSource? _cancellation;

    /// <summary>
    /// The work has been started again before its previous part has been stopped.
    /// </summary>
    private bool _isRestarted;

    /// <summary>
    /// Are frames being taken.
    /// </summary>
    public bool IsWorking { get; private set => Set(ref field, value); }

    /// <summary>
    /// Part of processed films from 0 to 1.
    /// </summary>
    public double Progress { get; private set => Set(ref field, value); }

    public string ProgressText { get; private set => Set(ref field, value); } = "";

    /// <summary>
    /// The user has stopped the work, and some films have no frames.
    /// </summary>
    public bool CanContinue { get; private set => Set(ref field, value); }

    /// <summary>
    /// Must be called after every change of films.
    /// </summary>
    public void Update() => CanContinue = !IsWorking && films.Any(film => film.State == FilmState.Waiting);

    /// <summary>
    /// Takes frames from all waiting films.
    /// </summary>
    public async Task StartAsync()
    {
        if (!context.IsOpened)
        {
            return;
        }

        if (IsWorking)
        {
            _isRestarted |= _cancellation is { IsCancellationRequested: true };
            return;
        }

        do
        {
            _isRestarted = false;
            await ProcessAsync();
        }
        while (_isRestarted);

        Update();
    }

    private async Task ProcessAsync()
    {
        using var cancellation = _cancellation = new CancellationTokenSource();
        IsWorking = true;

        try
        {
            while (GetNext() is { } film)
            {
                UpdateProgress();

                try
                {
                    await film.SelectFramesAsync(cancellation.Token);
                }
                catch (OperationCanceledException) when (!cancellation.IsCancellationRequested && context.IsOpened)
                {
                    // Only this film has been removed from the list
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Other films stay in the queue
        }
        finally
        {
            _cancellation = null;
            IsWorking = false;
        }
    }

    private FilmViewModel? GetNext() => getCurrent() is { State: FilmState.Waiting } current ? current : films.FirstOrDefault(film => film.State == FilmState.Waiting);

    private void UpdateProgress()
    {
        var doneCount = films.Count(film => film.State is not (FilmState.Waiting or FilmState.Working));
        Progress = (double)doneCount / films.Count;
        ProgressText = Loc.T($"Выбираются кадры: фильм {doneCount + 1} из {films.Count}", $"Selecting frames: film {doneCount + 1} of {films.Count}");
        Update();
    }

    /// <summary>
    /// Takes frames of films again.
    /// </summary>
    public void Repeat(IEnumerable<FilmViewModel> selected)
    {
        foreach (var film in selected.Where(film => !film.IsWorking))
        {
            film.SetWaiting();
        }

        _ = StartAsync();
    }

    /// <summary>
    /// Stops the work. Films which already have frames do not wait for new ones any more.
    /// </summary>
    public void Stop()
    {
        _isRestarted = false;
        _cancellation?.Cancel();

        foreach (var film in films)
        {
            film.StopWaiting();
        }

        Update();
    }
}
