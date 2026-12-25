using SIQuester.Mac.Helpers;
using SIQuester.Mac.Views.Workspaces;
using System.Collections.ObjectModel;
using Utils.Commands;

namespace SIQuester.Mac.Tools.Wizards.Views;

/// <summary>
/// Divides media files into questions and keeps corrections made by the user.
/// </summary>
internal sealed class MediaGroupingViewModel : WizardOptions
{
    private readonly GroupCorrections _corrections = new();
    private GroupingMode _mode;
    private int _filesPerQuestion = 6;
    private bool _reverseFrames;
    private bool _hasMoves;
    private string _info = "";

    public IReadOnlyDictionary<string, string> Modes { get; } = EnumOptions.Create(
        (GroupingMode.Auto, Loc.T("определить автоматически", "detect automatically")),
        (GroupingMode.ByName, Loc.T("файлы вида film01_1, film01_2…", "files like film01_1, film01_2…")),
        (GroupingMode.ByFolder, Loc.T("отдельная папка", "a separate folder")),
        (GroupingMode.FixedCount, Loc.T("несколько файлов подряд", "several successive files")),
        (GroupingMode.SingleFile, Loc.T("один файл", "one file")));

    /// <summary>
    /// Name of the <see cref="GroupingMode" /> value.
    /// </summary>
    public string Mode
    {
        get => _mode.ToString();
        set
        {
            if (Enum.TryParse<GroupingMode>(value, out var mode) && SetOption(ref _mode, mode))
            {
                _corrections.ClearMoves();
                OnPropertyChanged(nameof(IsFixedCount));
            }
        }
    }

    public bool IsFixedCount => _mode == GroupingMode.FixedCount;

    public int FilesPerQuestion
    {
        get => _filesPerQuestion;
        set
        {
            if (SetOption(ref _filesPerQuestion, value))
            {
                _corrections.ClearMoves();
            }
        }
    }

    public bool ReverseFrames
    {
        get => _reverseFrames;
        set => SetOption(ref _reverseFrames, value);
    }

    /// <summary>
    /// Current division.
    /// </summary>
    public GroupingResult Result { get; private set; } = GroupingResult.Empty;

    /// <summary>
    /// Explains how files have been divided.
    /// </summary>
    public string Info
    {
        get => _info;
        private set => Set(ref _info, value);
    }

    /// <summary>
    /// Files excluded by the user.
    /// </summary>
    public ObservableCollection<MediaFile> ExcludedFiles { get; } = [];

    public bool HasExcludedFiles => ExcludedFiles.Count > 0;

    /// <summary>
    /// Returns an excluded file (parameter) or all of them.
    /// </summary>
    public SimpleCommand Restore { get; }

    /// <summary>
    /// Has the user moved files between questions.
    /// </summary>
    public bool HasMoves
    {
        get => _hasMoves;
        private set => Set(ref _hasMoves, value);
    }

    /// <summary>
    /// Returns moved files to their places.
    /// </summary>
    public SimpleCommand ResetMoves { get; }

    public MediaGroupingViewModel()
    {
        Restore = new SimpleCommand(arg =>
        {
            foreach (var file in arg is MediaFile excluded ? [excluded] : ExcludedFiles.ToArray())
            {
                _corrections.Restore(file);
            }

            OnChanged();
        });

        ResetMoves = new SimpleCommand(_ =>
        {
            _corrections.ClearMoves();
            OnChanged();
        });
    }

    /// <summary>
    /// Divides files into questions.
    /// </summary>
    /// <param name="files">All found files.</param>
    /// <param name="expectedCount">Number of answers or zero if it is unknown.</param>
    public GroupingResult Divide(IReadOnlyList<MediaFile> files, int expectedCount)
    {
        Result = _corrections.Group(files, _mode, FilesPerQuestion, expectedCount);
        HasMoves = _corrections.HasMoves;
        Info = files.Count > 0 ? Describe(Result) : "";

        var excluded = files.Where(_corrections.IsExcluded).ToArray();

        if (!ExcludedFiles.SequenceEqual(excluded))
        {
            ExcludedFiles.Clear();

            foreach (var file in excluded)
            {
                ExcludedFiles.Add(file);
            }

            OnPropertyChanged(nameof(HasExcludedFiles));
        }

        return Result;
    }

    private static string Describe(GroupingResult result)
    {
        var groups = result.Groups;

        if (groups.Count == 0)
        {
            return Loc.T("Так файлы разделить нельзя: выберите другой способ", "Files cannot be divided this way: select another one");
        }

        var reason = result.Mode switch
        {
            GroupingMode.ByName => Loc.T("Номера вопроса и кадра — в именах файлов", "Numbers of questions and frames are in file names"),
            GroupingMode.ByFolder => Loc.T("Каждая папка — вопрос", "Every folder is a question"),
            GroupingMode.FixedCount => Loc.T("Файлы идут подряд", "Files go one after another"),
            _ => Loc.T("Каждый файл — вопрос", "Every file is a question"),
        };

        var posterCount = groups.Count(group => group.Poster != null);
        var posters = posterCount == 0 ? "" : Loc.T($". Постеров для ответов: {posterCount}", $". Posters for answers: {posterCount}");
        var questions = $"{reason}: {CountText.Questions(groups.Count)}";
        var usualCount = result.FilesPerQuestion;
        var usual = Loc.T($"по {usualCount} {Loc.Plural(usualCount, "файлу", "файла", "файлов")}", $"{WizardText.Files(usualCount)} each");
        var (minimum, maximum) = (groups.Min(group => group.Files.Count), groups.Max(group => group.Files.Count));

        return (minimum, maximum) switch
        {
            (1, 1) => questions + posters,
            _ when minimum == maximum => $"{questions}{Loc.T(" ", ", ")}{usual}{posters}",
            _ when groups.Count(group => group.Files.Count == usualCount) * 2 > groups.Count => $"{questions}{Loc.T($", обычно {usual}", $", usually {usual}")}{posters}",
            _ => $"{questions}{Loc.T($", файлов в вопросе от {minimum} до {maximum}", $", from {minimum} to {maximum} files each")}{posters}"
        };
    }

    #region Corrections

    public void Exclude(MediaFile file)
    {
        _corrections.Exclude(Result, file);
        OnChanged();
    }

    public bool CanMove(MediaFile file, int offset) => _corrections.CanMove(Result, file, offset);

    /// <inheritdoc cref="GroupCorrections.MoveToNeighbour" />
    public void Move(MediaFile file, int offset)
    {
        _corrections.MoveToNeighbour(Result, file, offset);
        OnChanged();
    }

    /// <summary>
    /// Puts the file next to another one.
    /// </summary>
    /// <param name="file">File to move.</param>
    /// <param name="neighbour">File which stands near the new place.</param>
    /// <param name="isAfter">Is the new place after the neighbour on the screen.</param>
    public void Place(MediaFile file, MediaFile neighbour, bool isAfter)
    {
        _corrections.Place(file, neighbour, isAfter != ReverseFrames);
        OnChanged();
    }

    /// <summary>
    /// Forgets all corrections because other files have been selected.
    /// </summary>
    public void ClearCorrections() => _corrections.Clear();

    #endregion
}
