using SIQuester.Mac.Services;
using SIQuester.Model;

namespace SIQuester.Mac.Tools.Frames;

/// <summary>
/// Keeps taken pictures in the temporary folder of the application until the tool is closed.
/// </summary>
internal sealed class FrameStorage : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), AppSettings.ProductName, AppSettings.MediaFolderName, $"frames-{Guid.NewGuid():N}");
    private int _lastNumber;

    /// <summary>
    /// Saves a picture.
    /// </summary>
    /// <returns>Path to the file.</returns>
    public string Save(byte[] data)
    {
        var path = CreatePath(".jpg");
        File.WriteAllBytes(path, data);
        return path;
    }

    /// <summary>
    /// Creates a unique path for a new file.
    /// </summary>
    public string CreatePath(string extension)
    {
        Directory.CreateDirectory(_folder);
        return Path.Combine(_folder, $"{Interlocked.Increment(ref _lastNumber)}{extension}");
    }

    /// <summary>
    /// Deletes files which are not needed any more.
    /// </summary>
    public static void Delete(IEnumerable<string> paths)
    {
        foreach (var path in paths)
        {
            try
            {
                File.Delete(path);
            }
            catch (Exception exc) when (exc is IOException or UnauthorizedAccessException)
            {
                // The whole temporary folder is removed when the application is closed
                FileLog.Write("Warning", nameof(FrameStorage), exc.Message);
            }
        }
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_folder))
            {
                Directory.Delete(_folder, true);
            }
        }
        catch (Exception exc) when (exc is IOException or UnauthorizedAccessException)
        {
            FileLog.Write("Warning", nameof(FrameStorage), exc.Message);
        }
    }
}
