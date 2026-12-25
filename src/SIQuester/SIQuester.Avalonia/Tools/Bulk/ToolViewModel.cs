using Avalonia.Threading;
using SIQuester.ViewModel;
using System.Runtime.CompilerServices;

namespace SIQuester.Mac.Tools.Bulk;

/// <summary>
/// Base class for view models of package tools.
/// </summary>
public abstract class ToolViewModel : ModelViewBase
{
    /// <summary>
    /// Sets the value of a property and notifies about the change.
    /// </summary>
    /// <returns>Has the value been changed.</returns>
    protected bool Set<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }
}

/// <summary>
/// Runs an operation once after a series of requests: while the user is typing, only the last state matters.
/// </summary>
/// <param name="delay">Time without new requests after which the operation starts.</param>
/// <param name="operation">Operation. The token is cancelled when a new operation starts.</param>
/// <param name="onError">Error handler.</param>
internal sealed class DelayedOperation(TimeSpan delay, Func<CancellationToken, Task> operation, Action<Exception> onError) : IDisposable
{
    private DispatcherTimer? _timer;
    private CancellationTokenSource? _cancellation;

    /// <summary>
    /// Last started operation. Used in tests.
    /// </summary>
    internal Task Current { get; private set; } = Task.CompletedTask;

    /// <summary>
    /// Is the operation waiting for the end of requests.
    /// </summary>
    public bool IsWaiting => _timer != null;

    /// <summary>
    /// Is the operation waiting or being executed.
    /// </summary>
    public bool IsActive => IsWaiting || !Current.IsCompleted;

    /// <summary>
    /// Requests the operation. Must be called in the UI thread.
    /// </summary>
    public void Request()
    {
        StopTimer();
        _timer = new DispatcherTimer(delay, DispatcherPriority.Background, (_, _) => Run());
        _timer.Start();
    }

    /// <summary>
    /// Starts the operation immediately.
    /// </summary>
    public void Run()
    {
        StopTimer();
        _cancellation?.Cancel();
        var cancellation = _cancellation = new CancellationTokenSource();
        Current = RunAsync(cancellation.Token);
    }

    private async Task RunAsync(CancellationToken cancellationToken)
    {
        try
        {
            await operation(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            // Replaced by a newer operation
        }
        catch (Exception exc)
        {
            onError(exc);
        }
    }

    private void StopTimer()
    {
        _timer?.Stop();
        _timer = null;
    }

    /// <summary>
    /// Stops the waiting or running operation. It can be started again.
    /// </summary>
    public void Cancel()
    {
        StopTimer();
        _cancellation?.Cancel();
    }

    public void Dispose() => Cancel();
}
