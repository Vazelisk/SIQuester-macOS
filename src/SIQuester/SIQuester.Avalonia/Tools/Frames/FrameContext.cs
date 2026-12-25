using SIQuester.Mac.Tools.Frames.Sources;

namespace SIQuester.Mac.Tools.Frames;

/// <summary>
/// Objects shared by all films of the tool.
/// </summary>
internal sealed class FrameContext : IDisposable
{
    private FrameSourcePool? _pool;
    private CancellationTokenSource _closing = new();
    private long _lastChange;

    /// <summary>
    /// Taken pictures.
    /// </summary>
    public FrameStorage Storage { get; } = new();

    public FrameSettings Settings { get; set; } = FrameSettings.Load();

    /// <summary>
    /// Creates a number for a change which can be reverted. Later changes have bigger numbers.
    /// </summary>
    public long CreateChangeNumber() => ++_lastChange;

    /// <summary>
    /// Can videos be opened: is the window of the tool shown.
    /// </summary>
    public bool IsOpened => _pool != null;

    /// <summary>
    /// Starts the work with videos.
    /// </summary>
    public void Open(IFrameEngine engine)
    {
        Close();
        _closing = new CancellationTokenSource();
        _pool = new FrameSourcePool(engine);
    }

    /// <summary>
    /// Stops all operations and closes videos.
    /// </summary>
    public void Close()
    {
        _closing.Cancel();
        _pool?.Dispose();
        _pool = null;
    }

    /// <summary>
    /// Opens the video if it is not opened yet and does some work with it.
    /// </summary>
    /// <exception cref="OperationCanceledException">The work has been cancelled or the window has been closed.</exception>
    /// <exception cref="FrameSourceException">The video cannot be opened.</exception>
    public async Task<T> UseAsync<T>(string path, Func<IFrameSource, CancellationToken, Task<T>> work, CancellationToken cancellationToken)
    {
        var pool = _pool ?? throw new OperationCanceledException();
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _closing.Token);
        using var lease = await pool.RentAsync(path, cancellation.Token);
        return await work(lease.Source, cancellation.Token);
    }

    public void Dispose()
    {
        Close();
        Storage.Dispose();
    }
}
