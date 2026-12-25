namespace SIQuester.Mac.Tools.Wizards;

/// <summary>
/// Keeps manual corrections of the grouping: excluded files, files moved to other questions, changed borders between questions.
/// </summary>
/// <remarks>
/// Corrections are repeated after each new grouping, so they are kept when other options are changed. Files are identified by their paths:
/// corrections remain when the same folder is scanned again.
/// </remarks>
internal sealed class GroupCorrections
{
    private readonly HashSet<string> _excluded = new(StringComparer.Ordinal);
    private readonly HashSet<string> _firstFiles = new(StringComparer.Ordinal);
    private readonly HashSet<string> _joinedFiles = new(StringComparer.Ordinal);
    private readonly List<Move> _moves = [];

    /// <summary>
    /// The file stands next to another one.
    /// </summary>
    private sealed record Move(string File, string Neighbour, bool IsAfter);

    /// <summary>
    /// Has the user moved files or borders.
    /// </summary>
    public bool HasMoves => _moves.Count > 0 || _firstFiles.Count > 0 || _joinedFiles.Count > 0;

    public bool IsExcluded(MediaFile file) => _excluded.Contains(file.Path);

    /// <summary>
    /// Removes the file from the package.
    /// </summary>
    public void Exclude(GroupingResult grouping, MediaFile file)
    {
        _excluded.Add(file.Path);

        // The border of the question goes to the next file
        if (_firstFiles.Remove(file.Path) && FindGroup(grouping.Groups, file.Path)?.Files is { Count: > 1 } files && files[0] == file)
        {
            _firstFiles.Add(files[1].Path);
        }
    }

    public void Restore(MediaFile file) => _excluded.Remove(file.Path);

    /// <summary>
    /// Can the file be moved to the previous or to the next question.
    /// </summary>
    /// <param name="grouping">Current grouping.</param>
    /// <param name="file">File to move.</param>
    /// <param name="offset">-1 for the previous question, 1 for the next one.</param>
    public bool CanMove(GroupingResult grouping, MediaFile file, int offset)
    {
        var index = IndexOf(grouping.Groups, file.Path);

        if (index < 0)
        {
            return false;
        }

        if (offset < 0)
        {
            return index > 0;
        }

        // In a sequence the rest of the question can become a new one
        return IsInSequence(grouping, file) ? grouping.Groups[index].Files[0] != file : index < grouping.Groups.Count - 1;
    }

    /// <summary>
    /// Moves the file to the end of the previous question or to the beginning of the next one.
    /// </summary>
    /// <remarks>
    /// When files go one after another, the border between questions is moved instead and all next questions are divided again:
    /// one missing or superfluous frame must not be corrected in every question after it.
    /// </remarks>
    public void MoveToNeighbour(GroupingResult grouping, MediaFile file, int offset)
    {
        if (!CanMove(grouping, file, offset))
        {
            return;
        }

        var index = IndexOf(grouping.Groups, file.Path);
        var files = grouping.Groups[index].Files;

        if (!IsInSequence(grouping, file))
        {
            var target = grouping.Groups[index + offset].Files;
            Place(file, offset < 0 ? target[^1] : target[0], offset < 0);
            return;
        }

        var position = files.IndexOf(file);

        if (offset < 0)
        {
            // The beginning of the question up to this file joins the previous one
            var beginning = files.Take(position + 1).Select(item => item.Path).ToArray();
            _firstFiles.ExceptWith(beginning);
            _joinedFiles.UnionWith(beginning);

            if (GetNext(grouping.Groups, index, position) is { } next)
            {
                SetFirst(next);
            }

            return;
        }

        SetFirst(file.Path);

        if (index < grouping.Groups.Count - 1)
        {
            _firstFiles.Remove(grouping.Groups[index + 1].Files[0].Path);
        }
    }

    private void SetFirst(string path)
    {
        _firstFiles.Add(path);
        _joinedFiles.Remove(path);
    }

    private static string? GetNext(IReadOnlyList<MediaGroup> groups, int index, int position) =>
        position + 1 < groups[index].Files.Count ? groups[index].Files[position + 1].Path : groups.ElementAtOrDefault(index + 1)?.Files[0].Path;

    /// <summary>
    /// Is the file on its own place in a sequence which is divided into equal parts.
    /// </summary>
    private bool IsInSequence(GroupingResult grouping, MediaFile file) => grouping.Mode == GroupingMode.FixedCount && !_moves.Exists(move => move.File == file.Path);

    /// <summary>
    /// Puts the file before or after another one, in the same question or not.
    /// </summary>
    public void Place(MediaFile file, MediaFile neighbour, bool isAfter)
    {
        if (file.Path != neighbour.Path)
        {
            _moves.Add(new Move(file.Path, neighbour.Path, isAfter));
        }
    }

    /// <summary>
    /// Forgets moved files and borders: they have sense only for the current grouping mode.
    /// </summary>
    public void ClearMoves()
    {
        _moves.Clear();
        _firstFiles.Clear();
        _joinedFiles.Clear();
    }

    /// <summary>
    /// Forgets everything.
    /// </summary>
    public void Clear()
    {
        _excluded.Clear();
        ClearMoves();
    }

    /// <summary>
    /// Divides files into questions taking corrections into account. Questions which have lost all files are removed.
    /// </summary>
    /// <param name="files">Files in the order defined by <see cref="MediaFolderScanner.Compare" />.</param>
    /// <param name="mode">Grouping mode.</param>
    /// <param name="filesPerQuestion">Number of files in a question for <see cref="GroupingMode.FixedCount" />.</param>
    /// <param name="expectedCount">Number of answers. Helps to choose the mode when names are ambiguous. Zero if unknown.</param>
    public GroupingResult Group(IReadOnlyList<MediaFile> files, GroupingMode mode = GroupingMode.Auto, int filesPerQuestion = 1, int expectedCount = 0)
    {
        var included = files.Where(file => !IsExcluded(file)).ToArray();

        if (included.Length == 0)
        {
            return GroupingResult.Empty;
        }

        // Posters do not take part in dividing: they are not frames. When there is an answer for every file, every file is a question
        var posters = included.Length == expectedCount ? [] : PosterFinder.Find(included);

        if (posters.Count > 0)
        {
            included = [.. included.Where(file => !posters.ContainsKey(file))];
            files = [.. files.Where(file => !posters.ContainsKey(file))];
        }

        if (mode == GroupingMode.Auto)
        {
            (mode, filesPerQuestion) = QuestionGrouper.Detect(included, expectedCount);
        }

        // Excluded files are removed at the end: other files can be placed near them
        var result = QuestionGrouper.Group(files, mode, filesPerQuestion, new SequenceBorders(_firstFiles, _joinedFiles, _excluded));

        foreach (var (path, neighbour, isAfter) in _moves)
        {
            if (FindGroup(result.Groups, path) is { } source && FindGroup(result.Groups, neighbour) is { } target)
            {
                var file = source.Files.Find(item => item.Path == path)!;
                source.Files.Remove(file);
                target.Files.Insert(target.Files.FindIndex(item => item.Path == neighbour) + (isAfter ? 1 : 0), file);
            }
        }

        foreach (var group in result.Groups)
        {
            group.Files.RemoveAll(IsExcluded);
        }

        var groups = result.Groups.Where(group => group.Files.Count > 0).ToArray();

        return result with
        {
            Groups = groups,
            FilesPerQuestion = QuestionGrouper.GetUsualCount(groups),
            Unused = [.. result.Unused.Where(file => !IsExcluded(file)), .. PosterFinder.Attach(groups, posters)]
        };
    }

    private static MediaGroup? FindGroup(IReadOnlyList<MediaGroup> groups, string path) => groups.FirstOrDefault(group => group.Files.Exists(file => file.Path == path));

    private static int IndexOf(IReadOnlyList<MediaGroup> groups, string path) => groups.Index().FirstOrDefault(group => group.Item.Files.Exists(file => file.Path == path), (-1, null!)).Index;
}
