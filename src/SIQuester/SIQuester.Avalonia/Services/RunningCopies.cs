namespace SIQuester.Mac.Services;

/// <summary>
/// Detects other running copies of the application, e.g. started from the disk image.
/// All copies keep auto-saves and temporary files in the same folder, so none of them may delete files of the others.
/// </summary>
internal static class RunningCopies
{
    /// <summary>
    /// Another copy holds the exclusive lock only while it deletes temporary files.
    /// </summary>
    private const int AttemptCount = 50;

    private static readonly TimeSpan AttemptInterval = TimeSpan.FromMilliseconds(100);

    /// <summary>
    /// The lock of this copy. The system releases it when the process ends, even after a crash.
    /// </summary>
    private static FileStream? _lock;

    private static string LockFile => Path.Combine(AppEnvironment.DataFolder, "running.lock");

    /// <summary>
    /// Registers this copy.
    /// </summary>
    /// <returns>Is any other copy running.</returns>
    public static bool Register()
    {
        _lock?.Dispose();

        using var exclusiveLock = TryLock(FileShare.None);
        var isOtherCopyRunning = exclusiveLock == null;
        exclusiveLock?.Dispose();

        for (var i = 0; (_lock = TryLock(FileShare.Read)) == null && i < AttemptCount; i++)
        {
            Thread.Sleep(AttemptInterval);
        }

        return isOtherCopyRunning;
    }

    /// <summary>
    /// Unregisters this copy.
    /// </summary>
    /// <param name="whenLast">Action performed if there are no other copies. New copies wait for its end.</param>
    public static void Unregister(Action whenLast)
    {
        _lock?.Dispose();
        _lock = null;

        using var exclusiveLock = TryLock(FileShare.None);

        if (exclusiveLock != null)
        {
            whenLast();
        }
    }

    private static FileStream? TryLock(FileShare share)
    {
        try
        {
            return new FileStream(LockFile, FileMode.OpenOrCreate, FileAccess.Read, share);
        }
        catch (Exception exc) when (exc is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
