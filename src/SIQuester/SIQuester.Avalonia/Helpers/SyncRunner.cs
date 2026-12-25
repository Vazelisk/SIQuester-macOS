using Avalonia.Threading;

namespace SIQuester.Mac.Helpers;

/// <summary>
/// Runs asynchronous UI operations (dialogs, clipboard) synchronously. Shared view models expect synchronous dialogs as in WPF.
/// </summary>
internal static class SyncRunner
{
    private static int _depth;

    /// <summary>
    /// Is any operation being executed: the user has to answer a question or to select a file.
    /// </summary>
    public static bool IsRunning => _depth > 0;

    /// <summary>
    /// Executes the operation in the UI thread and waits for its result processing UI events in a nested loop.
    /// </summary>
    /// <param name="operation">Operation to execute.</param>
    /// <param name="whenAborted">Result used when the application is being closed and the operation cannot be finished.</param>
    public static T Run<T>(Func<Task<T>> operation, T whenAborted = default!)
    {
        if (!Dispatcher.UIThread.CheckAccess())
        {
            return Dispatcher.UIThread.Invoke(() => Run(operation, whenAborted));
        }

        var task = operation();

        if (!task.IsCompleted)
        {
            var frame = new DispatcherFrame();

            task.ContinueWith(
                _ => frame.Continue = false,
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);

            _depth++;

            try
            {
                Dispatcher.UIThread.PushFrame(frame);
            }
            finally
            {
                _depth--;
            }
        }

        // The loop also ends when the application is being closed: waiting for an unfinished task would block it forever
        return task.IsCompleted ? task.GetAwaiter().GetResult() : whenAborted;
    }

    /// <inheritdoc cref="Run{T}(Func{Task{T}}, T)" />
    public static void Run(Func<Task> operation) => Run(async () =>
    {
        await operation();
        return true;
    });
}
