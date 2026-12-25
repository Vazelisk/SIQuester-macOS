using SIQuester.Mac.Tools.Frames.Sources;

namespace SIQuester.Mac.Tools.Frames;

/// <summary>
/// Keeps a few last videos opened: the user looks through one film while frames of another one are being taken.
/// </summary>
/// <remarks>
/// A browser engine opens only six connections to a server, and every video takes one or two of them. Must be used from the UI thread.
/// </remarks>
/// <param name="engine">Opens videos.</param>
internal sealed class FrameSourcePool(IFrameEngine engine) : IDisposable
{
    private const int Capacity = 2;

    /// <summary>
    /// Opened videos. The last used ones are at the end.
    /// </summary>
    private readonly List<Entry> _entries = [];

    private TaskCompletionSource _released = CreateSignal();
    private bool _isDisposed;

    private static TaskCompletionSource CreateSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private sealed class Entry(string path, IFrameEngine engine)
    {
        private readonly CancellationTokenSource _cancellation = new();

        public string Path { get; } = path;

        public int UserCount { get; set; }

        public Task<IFrameSource> Opening { get; private set; } = null!;

        public void Open() => Opening = engine.OpenAsync(Path, _cancellation.Token);

        public async Task CloseAsync()
        {
            await _cancellation.CancelAsync();

            try
            {
                (await Opening).Dispose();
            }
            catch (Exception exc) when (exc is FrameSourceException or OperationCanceledException or ObjectDisposedException)
            {
                // The video has not been opened
            }
        }
    }

    /// <summary>
    /// Video which is used at the moment. It must be returned after the work.
    /// </summary>
    internal sealed class Lease(IFrameSource source, Action release) : IDisposable
    {
        private Action? _release = release;

        public IFrameSource Source { get; } = source;

        public void Dispose()
        {
            _release?.Invoke();
            _release = null;
        }
    }

    /// <summary>
    /// Opens the video or gets the opened one.
    /// </summary>
    /// <exception cref="FrameSourceException">The video cannot be opened.</exception>
    public async Task<Lease> RentAsync(string path, CancellationToken cancellationToken)
    {
        var entry = await GetEntryAsync(path, cancellationToken);

        try
        {
            return new Lease(await entry.Opening.WaitAsync(cancellationToken), () => Release(entry));
        }
        catch
        {
            if (entry.Opening.IsFaulted || entry.Opening.IsCanceled)
            {
                _entries.Remove(entry); // The next attempt can be successful
            }

            Release(entry);
            throw;
        }
    }

    /// <summary>
    /// Gets an entry which cannot be closed until it is released.
    /// </summary>
    private async Task<Entry> GetEntryAsync(string path, CancellationToken cancellationToken)
    {
        while (true)
        {
            ObjectDisposedException.ThrowIf(_isDisposed, this);

            if (_entries.Find(item => item.Path == path) is { } opened)
            {
                opened.UserCount++;
                _entries.Remove(opened);
                _entries.Add(opened);
                return opened;
            }

            if (_entries.Count < Capacity)
            {
                var entry = new Entry(path, engine) { UserCount = 1 };
                _entries.Add(entry);
                entry.Open();
                return entry;
            }

            if (_entries.Find(item => item.UserCount == 0) is { } unused)
            {
                _entries.Remove(unused);
                await unused.CloseAsync();
            }
            else
            {
                await _released.Task.WaitAsync(cancellationToken);
            }
        }
    }

    private void Release(Entry entry)
    {
        entry.UserCount--;

        if (entry.UserCount == 0 && _isDisposed)
        {
            _ = entry.CloseAsync();
        }

        var released = _released;
        _released = CreateSignal();
        released.SetResult();
    }

    public void Dispose()
    {
        _isDisposed = true;

        foreach (var entry in _entries)
        {
            if (entry.UserCount == 0)
            {
                _ = entry.CloseAsync();
            }
        }

        _entries.Clear();
    }
}
