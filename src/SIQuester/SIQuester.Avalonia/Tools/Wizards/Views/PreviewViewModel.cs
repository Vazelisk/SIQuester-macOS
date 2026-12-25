using SIQuester.Mac.Tools.MediaOptimizer;
using SIQuester.Mac.Views.Workspaces;
using System.Collections.ObjectModel;

namespace SIQuester.Mac.Tools.Wizards.Views;

/// <summary>
/// Shows the structure of the package which will be created and its problems.
/// </summary>
internal sealed class PreviewViewModel : WizardOptions
{
    private string _summary = "";
    private bool _isEmpty = true;
    private PreviewRow? _selectedRow;
    private FrameItem? _selectedFrame;
    private IReadOnlyList<WizardProblem> _problems = [];

    /// <summary>
    /// Asks the view to show the row.
    /// </summary>
    public event Action<PreviewRow>? ScrollRequested;

    /// <summary>
    /// The user has dragged a file to another place: the file, the file which stands near the new place, is the place after it.
    /// </summary>
    public event Action<MediaFile, MediaFile, bool>? FrameDropped;

    /// <summary>
    /// Rounds, themes and questions.
    /// </summary>
    public ObservableCollection<PreviewRow> Rows { get; } = [];

    /// <summary>
    /// There are no questions.
    /// </summary>
    public bool IsEmpty
    {
        get => _isEmpty;
        private set => Set(ref _isEmpty, value);
    }

    /// <summary>
    /// Totals: rounds, themes, questions, files.
    /// </summary>
    public string Summary
    {
        get => _summary;
        private set => Set(ref _summary, value);
    }

    public IReadOnlyList<WizardProblem> Problems
    {
        get => _problems;
        private set
        {
            if (!_problems.Select(problem => problem.Message).SequenceEqual(value.Select(problem => problem.Message)))
            {
                Set(ref _problems, value);
                OnPropertyChanged(nameof(HasProblems));
            }
            else
            {
                _problems = value; // Texts are the same, questions belong to the new draft
            }
        }
    }

    public bool HasProblems => Problems.Count > 0;

    public PreviewRow? SelectedRow
    {
        get => _selectedRow;
        set => Set(ref _selectedRow, value);
    }

    /// <summary>
    /// Selected media file.
    /// </summary>
    public FrameItem? SelectedFrame
    {
        get => _selectedFrame;
        set
        {
            if (_selectedFrame != null)
            {
                _selectedFrame.IsSelected = false;
            }

            Set(ref _selectedFrame, value);

            if (value != null)
            {
                value.IsSelected = true;
            }
        }
    }

    /// <summary>
    /// Can files be dragged to other questions.
    /// </summary>
    public bool CanMoveFrames { get; init; }

    private IEnumerable<QuestionRow> Questions => Rows.OfType<QuestionRow>();

    private IEnumerable<FrameItem> Frames => Questions.SelectMany(row => row.Frames.Concat(row.AnswerFrames));

    /// <summary>
    /// Shows the draft. Existing rows are updated, so the scroll position is kept.
    /// </summary>
    public void Show(PackageDraft draft)
    {
        var index = 0;

        foreach (var round in draft.Rounds)
        {
            GetRow<RoundRow>(index++).Show(round);

            foreach (var theme in round.Themes)
            {
                GetRow<ThemeRow>(index++).Show(theme);

                foreach (var question in theme.Questions)
                {
                    GetRow<QuestionRow>(index++).Show(question, draft.Media);
                }
            }
        }

        while (Rows.Count > index)
        {
            Rows.RemoveAt(Rows.Count - 1);
        }

        IsEmpty = Rows.Count == 0;
        Problems = draft.Problems;
        Summary = IsEmpty ? "" : GetSummary(draft);

        // The same file can be shown by another item now
        SelectedFrame = SelectedFrame?.File is { } file ? Frames.FirstOrDefault(frame => frame.File == file) : null;
    }

    private static string GetSummary(PackageDraft draft)
    {
        var parts = new List<string>
        {
            CountText.Rounds(draft.Rounds.Count),
            CountText.Themes(draft.Themes.Count()),
            CountText.Questions(draft.Questions.Count()),
        };

        if (draft.Media.Files.Count > 0)
        {
            parts.Add($"{WizardText.Files(draft.Media.Files.Count)} ({FileSize.Format(draft.Media.Files.Sum(file => file.Source.Length))})");
        }

        return string.Join(" · ", parts);
    }

    private T GetRow<T>(int index) where T : PreviewRow, new()
    {
        if (index < Rows.Count && Rows[index] is T row)
        {
            return row;
        }

        row = new T();

        if (index < Rows.Count)
        {
            Rows[index] = row;
        }
        else
        {
            Rows.Add(row);
        }

        return row;
    }

    #region Navigation

    private void Show(QuestionRow? row)
    {
        if (row != null)
        {
            SelectedRow = row;
            ScrollRequested?.Invoke(row);
        }
    }

    /// <summary>
    /// Shows the question with the problem.
    /// </summary>
    public void ShowProblem(WizardProblem problem) => Show(Questions.FirstOrDefault(row => row.Question != null && row.Question == problem.Question));

    /// <summary>
    /// Shows the question with the file.
    /// </summary>
    public void ShowFile(MediaFile file) => Show(Questions.FirstOrDefault(row => row.Frames.Concat(row.AnswerFrames).Any(frame => frame.File == file)));

    /// <summary>
    /// Shows the question which corresponds to the line of the list of answers.
    /// </summary>
    public void ShowAnswer(int line)
    {
        if ((SelectedRow as QuestionRow)?.Question?.AnswerLine != line)
        {
            Show(Questions.FirstOrDefault(row => row.Question?.AnswerLine == line));
        }
    }

    /// <summary>
    /// Selects the next or the previous file.
    /// </summary>
    public void SelectNextFrame(int offset)
    {
        var frames = Frames.Where(frame => frame.File != null).ToArray();

        if (frames.Length == 0)
        {
            return;
        }

        var index = SelectedFrame == null ? -1 : Array.IndexOf(frames, SelectedFrame);
        SelectedFrame = frames[Math.Clamp(index < 0 ? 0 : index + offset, 0, frames.Length - 1)];
        ShowFile(SelectedFrame.File!);
    }

    #endregion

    /// <summary>
    /// Moves the file next to another one.
    /// </summary>
    public void DropFrame(FrameItem frame, FrameItem neighbour, bool isAfter)
    {
        if (frame.File != null && neighbour.File != null && frame.File != neighbour.File)
        {
            SelectedFrame = frame;
            FrameDropped?.Invoke(frame.File, neighbour.File, isAfter);
        }
    }
}
