using SIQuester.ViewModel.Helpers;
using System.Text.RegularExpressions;

namespace SIQuester.Mac.Tools.Wizards;

/// <summary>
/// Borders between questions set by the user in a sequence of files.
/// </summary>
/// <param name="FirstFiles">Paths of files which start a question.</param>
/// <param name="JoinedFiles">Paths of files which belong to the same question as the previous file.</param>
/// <param name="SkippedFiles">Paths of files which are not counted.</param>
internal sealed record SequenceBorders(IReadOnlySet<string> FirstFiles, IReadOnlySet<string> JoinedFiles, IReadOnlySet<string> SkippedFiles);

/// <summary>
/// Divides media files into questions.
/// </summary>
internal static partial class QuestionGrouper
{
    /// <summary>
    /// Maximum number of files in a question which is supported by the game.
    /// </summary>
    public const int MaxFilesPerQuestion = 30;

    /// <summary>
    /// Part of files that must belong to numbered sequences to consider names as "question + frame".
    /// </summary>
    private const double RequiredSequencePart = 0.6;

    /// <summary>
    /// Part of files that can be missing or superfluous when the number of files in a question is calculated by the number of answers.
    /// </summary>
    private const double AllowedMissingPart = 0.05;

    [GeneratedRegex(@"раунд|round|финал|final", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RoundWord { get; }

    [GeneratedRegex(@"тема|theme|категори|categor|раунд|round|финал|final", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ThemeWord { get; }

    [GeneratedRegex(@"\d+")]
    private static partial Regex NumberPattern { get; }

    [GeneratedRegex(@"(?<!\d)0+(?=\d)")]
    private static partial Regex LeadingZeros { get; }

    [GeneratedRegex(@"^\s*0*(?<number>\d{1,4})(?!\d)|(?<!\d)0*(?<number>\d{1,4})\s*$")]
    private static partial Regex OuterNumberPattern { get; }

    /// <summary>
    /// Defines what files of one folder look like.
    /// </summary>
    private enum FolderKind
    {
        /// <summary>
        /// Several questions, names contain question and frame numbers.
        /// </summary>
        NumberedQuestions,

        /// <summary>
        /// One numbered sequence: frames of one question or a list of questions.
        /// </summary>
        Sequence,

        /// <summary>
        /// Files with different names.
        /// </summary>
        DifferentNames,
    }

    /// <summary>
    /// Divides files into questions.
    /// </summary>
    /// <param name="files">Files in the order defined by <see cref="MediaFolderScanner.Compare" />.</param>
    /// <param name="mode">Grouping mode except <see cref="GroupingMode.Auto" />.</param>
    /// <param name="filesPerQuestion">Number of files in a question for <see cref="GroupingMode.FixedCount" />.</param>
    /// <param name="borders">Borders set by the user for <see cref="GroupingMode.FixedCount" />.</param>
    public static GroupingResult Group(IReadOnlyList<MediaFile> files, GroupingMode mode, int filesPerQuestion = 1, SequenceBorders? borders = null)
    {
        List<MediaGroup> groups = mode switch
        {
            GroupingMode.ByName => [.. GroupByFolder(files).SelectMany(GroupByName)],
            GroupingMode.ByFolder => [.. GroupByFolder(files).Where(folder => folder.Key.Count > 0).Select(CreateFolderGroup)],
            GroupingMode.FixedCount => [.. GroupByFolder(files).SelectMany(folder => GroupByCount(folder, Math.Max(1, filesPerQuestion), borders))],
            _ => [.. files.Select(CreateFileGroup)],
        };

        return new GroupingResult(mode, GetUsualCount(groups), groups, mode == GroupingMode.ByFolder ? [.. files.Where(file => file.Folders.Count == 0)] : []);
    }

    /// <summary>
    /// Gets the most frequent number of files in a question.
    /// </summary>
    public static int GetUsualCount(IReadOnlyCollection<MediaGroup> groups) =>
        groups.Count == 0 ? 1 : groups.GroupBy(group => group.Files.Count).OrderByDescending(group => group.Count()).ThenByDescending(group => group.Key).First().Key;

    #region Detection

    /// <summary>
    /// Selects the mode by names of files and folders.
    /// </summary>
    /// <param name="files">Files.</param>
    /// <param name="expectedCount">Number of answers or zero if it is unknown.</param>
    /// <returns>Mode and number of files in a question for <see cref="GroupingMode.FixedCount" />.</returns>
    public static (GroupingMode Mode, int FilesPerQuestion) Detect(IReadOnlyList<MediaFile> files, int expectedCount)
    {
        var folders = GroupByFolder(files).ToArray();
        var kinds = folders.Select(folder => GetKind(folder)).ToArray();

        // Files are counted, not folders: one more folder with posters or spare frames must not change the meaning of all others
        var numberedCount = folders.Zip(kinds).Where(folder => folder.Second == FolderKind.NumberedQuestions).Sum(folder => folder.First.Count());

        if (folders.Length == 1)
        {
            if (numberedCount > 0 && (expectedCount != files.Count || expectedCount == GroupByName(folders[0]).Count()))
            {
                return (GroupingMode.ByName, 0);
            }

            var count = expectedCount > 1 ? (int)Math.Round((double)files.Count / expectedCount) : 1;
            var isExact = Math.Abs(files.Count - count * expectedCount) <= Math.Max(1, files.Count * AllowedMissingPart);
            return isExact && count is > 1 and <= MaxFilesPerQuestion ? (GroupingMode.FixedCount, count) : (GroupingMode.SingleFile, 1);
        }

        if (expectedCount == files.Count)
        {
            return (GroupingMode.SingleFile, 1);
        }

        if (expectedCount != folders.Length && numberedCount * 2 > files.Count)
        {
            return (GroupingMode.ByName, 0);
        }

        return expectedCount == folders.Length || AreQuestionFolders(folders, kinds) ? (GroupingMode.ByFolder, 0) : (GroupingMode.SingleFile, 1);
    }

    /// <summary>
    /// Is every folder a question (not a theme with questions).
    /// </summary>
    private static bool AreQuestionFolders(IGrouping<IReadOnlyList<string>, MediaFile>[] folders, FolderKind[] kinds)
    {
        var inner = folders.Where(folder => folder.Key.Count > 0).ToArray();

        // "Раунд 1/Флаги/Франция.png": the inner folder is a theme
        if (inner.Count(folder => folder.Key.Count > 1 && RoundWord.IsMatch(folder.Key[^2]) && !RoundWord.IsMatch(folder.Key[^1])) * 2 > inner.Length
            || inner.Count(folder => ThemeWord.IsMatch(folder.Key[^1])) * 2 > inner.Length)
        {
            return false;
        }

        // "Комедии/Титаник/a.jpg"
        if (inner.Count(folder => folder.Key.Count > 1) * 2 > inner.Length)
        {
            return true;
        }

        return kinds.Count(kind => kind == FolderKind.Sequence) * 2 >= kinds.Length;
    }

    private static FolderKind GetKind(IEnumerable<MediaFile> files)
    {
        var groups = files.Select(file => FrameName.Parse(file.Title)).GroupBy(name => GetComparedKey(name.Key), StringComparer.OrdinalIgnoreCase).ToArray();
        var sequences = groups.Where(group => FrameName.IsSequence([.. group.Select(name => name.Frame)])).ToArray();
        var count = groups.Sum(group => group.Count());

        if (sequences.Length > 1 && sequences.Sum(group => group.Count()) >= count * RequiredSequencePart)
        {
            return FolderKind.NumberedQuestions;
        }

        return groups.Length == 1 || AreCameraNames(files) ? FolderKind.Sequence : FolderKind.DifferentNames;
    }

    /// <summary>
    /// Names which differ only by numbers: IMG_2034, IMG_2035.
    /// </summary>
    private static bool AreCameraNames(IEnumerable<MediaFile> files) =>
        files.Select(file => NumberPattern.Replace(file.Title, "#")).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 1;

    #endregion

    #region Grouping

    private static IEnumerable<IGrouping<IReadOnlyList<string>, MediaFile>> GroupByFolder(IEnumerable<MediaFile> files) =>
        files.GroupBy(file => file.Folders, FolderComparer.Instance);

    private static IEnumerable<MediaGroup> GroupByName(IGrouping<IReadOnlyList<string>, MediaFile> folder)
    {
        var names = folder.Select(file => (File: file, Name: FrameName.Parse(file.Title))).ToArray();
        var groups = names.GroupBy(item => GetComparedKey(item.Name.Key), StringComparer.OrdinalIgnoreCase).ToArray();

        // Number of frames in real sequences: helps to distinguish the third frame of "film05" from the movie "Форсаж 7"
        var maxFrame = groups
            .Select(group => group.Select(item => item.Name.Frame).ToArray())
            .Where(FrameName.IsSequence)
            .Select(frames => frames.Max() ?? 0)
            .DefaultIfEmpty(int.MaxValue)
            .Max();

        foreach (var group in groups)
        {
            if (group.Any(item => item.Name.Frame > maxFrame))
            {
                foreach (var (file, _) in group)
                {
                    yield return new MediaGroup(file.Title, GetNumber(file.Title), folder.Key, [file]);
                }

                continue;
            }

            var key = group.First().Name.Key;
            var title = key.Length > 0 ? key : string.Join(' ', folder.Key.TakeLast(1));
            var files = group.OrderBy(item => item.Name.Frame ?? 0).ThenBy(item => item.File.Name, FileNameComparer.Instance).Select(item => item.File);
            yield return new MediaGroup(title, GetNumber(key), folder.Key, files);
        }
    }

    /// <summary>
    /// "film5" and "film05" are the same question.
    /// </summary>
    public static string GetComparedKey(string key) => LeadingZeros.Replace(key, "");

    private static MediaGroup CreateFolderGroup(IGrouping<IReadOnlyList<string>, MediaFile> folder) =>
        new(folder.Key[^1], GetNumber(folder.Key[^1]), [.. folder.Key.SkipLast(1)], folder);

    private static MediaGroup CreateFileGroup(MediaFile file) => new(file.Title, GetNumber(file.Title), file.Folders, [file]);

    private static IEnumerable<MediaGroup> GroupByCount(IGrouping<IReadOnlyList<string>, MediaFile> folder, int count, SequenceBorders? borders)
    {
        var files = new List<MediaFile>();
        var countedFiles = 0;

        foreach (var file in folder)
        {
            if (borders?.SkippedFiles.Contains(file.Path) == true)
            {
                files.Add(file);
                continue;
            }

            var isFirst = borders?.FirstFiles.Contains(file.Path) == true || countedFiles >= count && borders?.JoinedFiles.Contains(file.Path) != true;

            if (isFirst && countedFiles > 0)
            {
                yield return CreateGroup();
                files.Clear();
                countedFiles = 0;
            }

            files.Add(file);
            countedFiles++;
        }

        if (files.Count > 0)
        {
            yield return CreateGroup();
        }

        MediaGroup CreateGroup() => new(files[0].Title, null, folder.Key, files);
    }

    /// <summary>
    /// Gets the number of the question: the leading number in the name ("01 Титаник") or the last one ("film01").
    /// </summary>
    private static int? GetNumber(string name)
    {
        var match = OuterNumberPattern.Match(name);
        return match.Success ? int.Parse(match.Groups["number"].Value, System.Globalization.CultureInfo.InvariantCulture) : null;
    }

    #endregion

    /// <summary>
    /// Compares folder paths.
    /// </summary>
    private sealed class FolderComparer : IEqualityComparer<IReadOnlyList<string>>
    {
        public static FolderComparer Instance { get; } = new();

        public bool Equals(IReadOnlyList<string>? x, IReadOnlyList<string>? y) => ReferenceEquals(x, y) || x != null && y != null && x.SequenceEqual(y);

        public int GetHashCode(IReadOnlyList<string> folders) => folders.Aggregate(folders.Count, (hash, name) => HashCode.Combine(hash, name));
    }
}
