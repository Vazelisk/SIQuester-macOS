namespace Utils;

/// <summary>
/// Provides helper method to execute the code in the UI thread.
/// </summary>
public static class UI
{
    public static TaskScheduler? Scheduler { get; private set; } // TODO: -> private

    private static int _threadId;

    /// <summary>
    /// Should the code be sent to the UI thread. In the UI thread itself it is executed at once:
    /// otherwise, it would run after the caller has finished (e.g. outside of its group of changes).
    /// </summary>
    private static bool IsSwitchRequired => Scheduler != null && Environment.CurrentManagedThreadId != _threadId;

    /// <summary>
    /// Captures UI thread task scheduler.
    /// </summary>
    public static void Initialize()
    {
        Scheduler = TaskScheduler.FromCurrentSynchronizationContext();
        _threadId = Environment.CurrentManagedThreadId;
    }

    public static void Execute(Action action, Action<Exception> onError, CancellationToken cancellationToken = default)
    {
        void wrappedAction()
        {
            try
            {
                action();
            }
            catch (Exception exc)
            {
                onError(exc);
            }
        }

        if (IsSwitchRequired)
        {
            Task.Factory.StartNew(wrappedAction, cancellationToken, TaskCreationOptions.DenyChildAttach, Scheduler!);
            return;
        }

        wrappedAction();
    }

    public static async Task<T?> ExecuteAsync<T>(Func<T> func, Action<Exception> onError, CancellationToken cancellationToken = default)
    {
        T? wrappedAction()
        {
            try
            {
                return func();
            }
            catch (Exception exc)
            {
                onError(exc);
                return default;
            }
        }

        if (IsSwitchRequired)
        {
            return await Task.Factory.StartNew(wrappedAction, cancellationToken, TaskCreationOptions.DenyChildAttach, Scheduler!);
        }

        return wrappedAction();
    }
}
