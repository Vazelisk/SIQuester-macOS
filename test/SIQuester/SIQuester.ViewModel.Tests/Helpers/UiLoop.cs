using System.Collections.Concurrent;

namespace SIQuester.ViewModel.Tests.Helpers;

/// <summary>
/// Runs a test in a single thread with an event queue, like the interface thread of the application.
/// </summary>
internal sealed class UiLoop : SynchronizationContext
{
    private readonly BlockingCollection<(SendOrPostCallback Callback, object? State)> _queue = [];
    private readonly Thread _thread = Thread.CurrentThread;

    public override void Post(SendOrPostCallback d, object? state) => _queue.Add((d, state));

    public override void Send(SendOrPostCallback d, object? state)
    {
        if (Thread.CurrentThread == _thread)
        {
            d(state);
            return;
        }

        using var done = new ManualResetEventSlim();

        Post(
            _ =>
            {
                d(state);
                done.Set();
            },
            null);

        done.Wait();
    }

    public static void Run(Func<Task> action)
    {
        var previousContext = Current;
        var loop = new UiLoop();
        SetSynchronizationContext(loop);

        try
        {
            var task = action();
            task.ContinueWith(_ => loop.Post(_ => { }, null), TaskScheduler.Default); // Wakes the loop up

            while (!task.IsCompleted)
            {
                var (callback, state) = loop._queue.Take();
                callback(state);
            }

            task.GetAwaiter().GetResult();
        }
        finally
        {
            SetSynchronizationContext(previousContext);
        }
    }
}
