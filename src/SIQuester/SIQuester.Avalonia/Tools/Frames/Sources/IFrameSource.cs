namespace SIQuester.Mac.Tools.Frames.Sources;

/// <summary>
/// Description of an opened video.
/// </summary>
/// <param name="Duration">Duration.</param>
/// <param name="Width">Width of the picture in pixels.</param>
/// <param name="Height">Height of the picture in pixels.</param>
/// <param name="FrameRate">Number of frames per second. Zero if it is unknown.</param>
internal sealed record VideoInfo(TimeSpan Duration, int Width, int Height, double FrameRate);

/// <summary>
/// Frame of a video.
/// </summary>
/// <param name="Time">Exact time of the frame.</param>
/// <param name="Data">Picture file.</param>
internal sealed record FramePicture(TimeSpan Time, byte[] Data);

/// <summary>
/// Opened video from which frames can be taken.
/// </summary>
internal interface IFrameSource : IDisposable
{
    VideoInfo Info { get; }

    /// <summary>
    /// Number of frames that can be taken at the same time.
    /// </summary>
    int Parallelism { get; }

    /// <summary>
    /// Takes the frame which is shown at the given moment.
    /// </summary>
    /// <param name="position">Moment.</param>
    /// <param name="maxSize">Maximum width and height of the picture.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <exception cref="FrameSourceException">The frame cannot be taken.</exception>
    Task<FramePicture> CaptureAsync(TimeSpan position, int maxSize, CancellationToken cancellationToken);
}

/// <summary>
/// Program which decodes video files.
/// </summary>
internal interface IFrameEngine
{
    /// <summary>
    /// Opens the video.
    /// </summary>
    /// <exception cref="FrameSourceException">The file cannot be opened.</exception>
    Task<IFrameSource> OpenAsync(string path, CancellationToken cancellationToken);
}

/// <summary>
/// Defines why a video cannot be used.
/// </summary>
internal enum FrameSourceProblem
{
    /// <summary>
    /// The file is damaged or it is not a video.
    /// </summary>
    Broken,

    /// <summary>
    /// The file does not exist.
    /// </summary>
    NotFound,

    /// <summary>
    /// The engine does not know the format.
    /// </summary>
    UnknownFormat,

    /// <summary>
    /// The engine does not answer.
    /// </summary>
    NoAnswer,

    /// <summary>
    /// The engine cannot be started.
    /// </summary>
    NoEngine,
}

/// <summary>
/// The video cannot be opened or its frame cannot be taken.
/// </summary>
internal sealed class FrameSourceException(FrameSourceProblem problem, string details, Exception? innerException = null) : Exception(details, innerException)
{
    public FrameSourceProblem Problem { get; } = problem;
}
