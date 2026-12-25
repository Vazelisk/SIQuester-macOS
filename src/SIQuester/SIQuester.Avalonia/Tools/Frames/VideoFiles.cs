using SIQuester.Mac.Tools.Frames.Sources;
using SIQuester.ViewModel.Helpers;

namespace SIQuester.Mac.Tools.Frames;

/// <summary>
/// Finds video files.
/// </summary>
internal static class VideoFiles
{
    /// <summary>
    /// Protection from an accidentally dropped disk.
    /// </summary>
    public const int MaxCount = 500;

    /// <summary>
    /// Short fragments are often put next to a film.
    /// </summary>
    private const string SampleName = "sample";

    private static readonly EnumerationOptions Search = new()
    {
        RecurseSubdirectories = true,
        IgnoreInaccessible = true,
        AttributesToSkip = FileAttributes.Hidden | FileAttributes.System
    };

    /// <summary>
    /// Gets films from files and folders in the natural order of names.
    /// </summary>
    public static IReadOnlyList<string> Find(IEnumerable<string> paths) =>
    [
        .. paths
            .SelectMany(path => Directory.Exists(path)
                ? Directory.EnumerateFiles(path, "*", Search).Where(IsFilm).OrderBy(file => file, FileNameComparer.Instance)
                : VideoFormats.IsVideo(path) ? [path] : Enumerable.Empty<string>())
            .Distinct(StringComparer.Ordinal)
            .Take(MaxCount)
    ];

    private static bool IsFilm(string path) =>
        VideoFormats.IsVideo(path) && !Path.GetFileNameWithoutExtension(path).Equals(SampleName, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Finds the next film in the same folder.
    /// </summary>
    /// <param name="path">Current film.</param>
    /// <param name="known">Films which must be skipped.</param>
    public static string? FindNext(string path, IReadOnlyCollection<string> known)
    {
        try
        {
            return Path.GetDirectoryName(path) is { } folder && Directory.Exists(folder)
                ? Directory.EnumerateFiles(folder)
                    .Where(file => IsFilm(file) && !known.Contains(file) && FileNameComparer.Instance.Compare(Path.GetFileName(file), Path.GetFileName(path)) > 0)
                    .MinBy(file => Path.GetFileName(file), FileNameComparer.Instance)
                : null;
        }
        catch (Exception exc) when (exc is IOException or UnauthorizedAccessException)
        {
            return null; // The disk has been disconnected
        }
    }
}
