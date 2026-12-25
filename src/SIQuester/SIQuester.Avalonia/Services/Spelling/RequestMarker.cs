using Microsoft.Win32.SafeHandles;

namespace SIQuester.Mac.Services.Spelling;

/// <summary>
/// Remembers in a file that the system is performing a request. If the request terminates the application, this is noticed at the next start.
/// </summary>
/// <remarks>
/// The file stays opened and only its single byte is changed: there are thousands of requests, and to create a file takes longer than to look for a word.
/// Another copy of the application cannot open the file, so it does not take a request which is being performed for a crash.
/// </remarks>
internal sealed class RequestMarker : IDisposable
{
    private static readonly byte[] Performed = [0];
    private static readonly byte[] Performing = [1];

    private readonly SafeFileHandle _file;

    private RequestMarker(SafeFileHandle file) => _file = file;

    /// <summary>
    /// Is a request being performed.
    /// </summary>
    internal bool IsSet => Read(_file);

    /// <summary>
    /// Opens the file. Returns null if it is used by another copy of the application: requests of this copy are not remembered then.
    /// </summary>
    public static RequestMarker? TryOpen(string path) => TryOpen(path, FileMode.OpenOrCreate) is { } file ? new RequestMarker(file) : null;

    /// <summary>
    /// Was the application terminated while the system was performing a request.
    /// </summary>
    public static bool IsLeft(string path)
    {
        using var file = File.Exists(path) ? TryOpen(path, FileMode.Open) : null;
        return file != null && Read(file);
    }

    private static SafeFileHandle? TryOpen(string path, FileMode mode)
    {
        try
        {
            return File.OpenHandle(path, mode, FileAccess.ReadWrite, FileShare.None);
        }
        catch (Exception exc) when (exc is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static bool Read(SafeFileHandle file)
    {
        Span<byte> state = stackalloc byte[1];
        return RandomAccess.Read(file, state, 0) == 1 && state[0] == Performing[0];
    }

    public void Execute(Action request)
    {
        RandomAccess.Write(_file, Performing, 0);

        try
        {
            request();
        }
        finally
        {
            RandomAccess.Write(_file, Performed, 0);
        }
    }

    public void Dispose() => _file.Dispose();
}
