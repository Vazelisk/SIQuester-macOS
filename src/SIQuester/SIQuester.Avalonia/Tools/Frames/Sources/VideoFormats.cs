namespace SIQuester.Mac.Tools.Frames.Sources;

/// <summary>
/// Knows extensions of video files.
/// </summary>
internal static class VideoFormats
{
    /// <summary>
    /// Formats which are played by macOS itself.
    /// </summary>
    private static readonly HashSet<string> SystemFormats = new(StringComparer.OrdinalIgnoreCase) { ".mp4", ".m4v", ".mov" };

    private static readonly string[] OtherFormats =
    [
        ".mkv", ".avi", ".webm", ".wmv", ".ts", ".m2ts", ".mts", ".mpg", ".mpeg", ".vob", ".flv", ".ogv", ".3gp", ".divx", ".asf", ".rmvb"
    ];

    /// <summary>
    /// All extensions with a dot.
    /// </summary>
    public static IReadOnlyList<string> Extensions { get; } = [.. SystemFormats, .. OtherFormats];

    /// <summary>
    /// Is it a video file.
    /// </summary>
    public static bool IsVideo(string path) => Extensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Can the file be usually played without additional programs.
    /// </summary>
    public static bool IsSystemFormat(string path) => SystemFormats.Contains(Path.GetExtension(path));
}
