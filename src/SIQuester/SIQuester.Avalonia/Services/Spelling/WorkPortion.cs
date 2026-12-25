using Avalonia.Threading;
using System.Diagnostics;

namespace SIQuester.Mac.Services.Spelling;

/// <summary>
/// Divides a long operation of the UI thread into portions: input is processed and windows are drawn between them.
/// </summary>
internal sealed class WorkPortion
{
    private static readonly TimeSpan Duration = TimeSpan.FromMilliseconds(6);

    private long _start = Stopwatch.GetTimestamp();

    /// <summary>
    /// Must be awaited after every short step of the operation. Does nothing until the portion is finished.
    /// </summary>
    public ValueTask ContinueAsync(CancellationToken cancellationToken) =>
        Stopwatch.GetElapsedTime(_start) < Duration ? ValueTask.CompletedTask : BreakAsync(cancellationToken);

    private async ValueTask BreakAsync(CancellationToken cancellationToken)
    {
        // On macOS operations of the dispatcher are executed one after another for 50 ms, and only then the keyboard and the mouse get their turn
        // (ExecuteJobsCore in Dispatcher.Queue.cs of Avalonia). The turn comes earlier if there are no operations for a moment
        await Task.Delay(1, cancellationToken);
        await Dispatcher.Yield(DispatcherPriority.Background);
        cancellationToken.ThrowIfCancellationRequested();
        _start = Stopwatch.GetTimestamp();
    }
}
