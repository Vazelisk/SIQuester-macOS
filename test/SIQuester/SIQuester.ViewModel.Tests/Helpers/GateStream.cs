namespace SIQuester.ViewModel.Tests.Helpers;

/// <summary>
/// Read-only stream that can be paused (a big package or a slow disk) or broken (a network volume after sleep).
/// </summary>
internal sealed class GateStream(Stream inner) : Stream
{
    private readonly ManualResetEventSlim _gate = new(true);
    private readonly TaskCompletionSource _reading = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private volatile bool _isBroken;

    /// <summary>
    /// Is completed when somebody has tried to read the paused stream.
    /// </summary>
    public Task Reading => _reading.Task;

    public void Pause() => _gate.Reset();

    public void Resume() => _gate.Set();

    public void Break() => _isBroken = true;

    public override int Read(byte[] buffer, int offset, int count)
    {
        if (_isBroken)
        {
            throw new IOException("Stale file handle");
        }

        if (!_gate.IsSet)
        {
            _reading.TrySetResult();
            _gate.Wait();
        }

        return inner.Read(buffer, offset, count);
    }

    public override bool CanRead => inner.CanRead;

    public override bool CanSeek => inner.CanSeek;

    public override bool CanWrite => false;

    public override long Length => inner.Length;

    public override long Position { get => inner.Position; set => inner.Position = value; }

    public override long Seek(long offset, SeekOrigin origin) => inner.Seek(offset, origin);

    public override void Flush() { }

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            inner.Dispose();
        }

        base.Dispose(disposing);
    }
}
