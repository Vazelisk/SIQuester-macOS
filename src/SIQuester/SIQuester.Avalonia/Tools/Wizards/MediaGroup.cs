namespace SIQuester.Mac.Tools.Wizards;

/// <summary>
/// Defines how files are divided into questions.
/// </summary>
internal enum GroupingMode
{
    /// <summary>
    /// Detect by file names and folders.
    /// </summary>
    Auto,

    /// <summary>
    /// The file name contains the question and the frame number: film01_1, film01_2.
    /// </summary>
    ByName,

    /// <summary>
    /// Every folder is a question. The outer folder is a theme.
    /// </summary>
    ByFolder,

    /// <summary>
    /// A fixed number of successive files.
    /// </summary>
    FixedCount,

    /// <summary>
    /// Every file is a question.
    /// </summary>
    SingleFile,
}

/// <summary>
/// Files of one question.
/// </summary>
/// <param name="title">Name from files or folders. Can be used as an answer.</param>
/// <param name="number">Number of the question found in names.</param>
/// <param name="folders">Folders that contain the question: the last one is a theme, the previous one is a round.</param>
/// <param name="files">Files in the order of showing.</param>
internal sealed class MediaGroup(string title, int? number, IReadOnlyList<string> folders, IEnumerable<MediaFile> files)
{
    public string Title { get; } = title;

    public int? Number { get; } = number;

    /// <summary>
    /// Name of the folder that can be used as a theme name.
    /// </summary>
    public string? ThemeFolder { get; } = folders.Count > 0 ? folders[^1] : null;

    /// <summary>
    /// Name of the folder that can be used as a round name.
    /// </summary>
    public string? RoundFolder { get; } = folders.Count > 1 ? folders[^2] : null;

    public List<MediaFile> Files { get; } = [.. files];

    /// <summary>
    /// Picture which is shown with the right answer.
    /// </summary>
    public MediaFile? Poster { get; set; }

    public override string ToString() => $"{Title}: {Files.Count}";
}

/// <summary>
/// Result of dividing files into questions.
/// </summary>
/// <param name="Mode">Mode that has been used. Never equal to <see cref="GroupingMode.Auto" />.</param>
/// <param name="FilesPerQuestion">Most frequent number of files in a question.</param>
/// <param name="Groups">Questions.</param>
/// <param name="Unused">Files which do not belong to any question.</param>
internal sealed record GroupingResult(GroupingMode Mode, int FilesPerQuestion, IReadOnlyList<MediaGroup> Groups, IReadOnlyList<MediaFile> Unused)
{
    public static GroupingResult Empty { get; } = new(GroupingMode.SingleFile, 1, [], []);
}
