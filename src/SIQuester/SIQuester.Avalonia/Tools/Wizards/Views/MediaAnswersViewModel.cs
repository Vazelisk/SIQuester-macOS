using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tools.Wizards.Table;
using SIQuester.Mac.Views.Workspaces;
using System.Collections.ObjectModel;
using System.Text.RegularExpressions;
using Utils.Commands;

namespace SIQuester.Mac.Tools.Wizards.Views;

/// <summary>
/// Answers to questions of the media wizard: a list typed or pasted by the user, or names of files.
/// </summary>
internal sealed partial class MediaAnswersViewModel : WizardOptions
{
    /// <summary>
    /// Part of files which must have their own names to consider these names as answers.
    /// </summary>
    private const double RequiredNamePart = 0.8;

    private IReadOnlyList<TableColumnKind>? _columnKinds;
    private AnswerMatching _matching;
    private string _text = "";
    private string _info = "";
    private string _missingFilesText = MediaPackageOptions.DefaultMissingFilesText;
    private bool _useNames;
    private bool _createWithoutFiles = true;
    private bool _hasAnswersWithoutFiles;
    private bool _canSelectMatching;
    private bool _isComplete;
    private bool _hasMismatch;

    [GeneratedRegex(@"[^\p{L}]+")]
    private static partial Regex NotLetters { get; }

    /// <summary>
    /// Take answers from names of files and folders.
    /// </summary>
    public bool UseNames
    {
        get => _useNames;
        set
        {
            if (SetOption(ref _useNames, value))
            {
                OnPropertyChanged(nameof(UseList));
            }
        }
    }

    public bool UseList
    {
        get => !_useNames;
        set => UseNames = !value;
    }

    /// <summary>
    /// List of answers: one line per question.
    /// </summary>
    public string Text
    {
        get => _text;
        set
        {
            if (SetOption(ref _text, value ?? "") && _text.Length == 0)
            {
                ExpectedCount = 0;
            }
        }
    }

    /// <summary>
    /// Number of answers in the list which has been pasted as a whole. It helps to divide files into questions.
    /// </summary>
    /// <remarks>
    /// While the list is being typed, its length says nothing, and questions must not be mixed after every line.
    /// </remarks>
    public int ExpectedCount { get; private set; }

    /// <summary>
    /// Compares the number of answers with the number of questions.
    /// </summary>
    public string Info
    {
        get => _info;
        private set => Set(ref _info, value);
    }

    public bool IsComplete
    {
        get => _isComplete;
        private set => Set(ref _isComplete, value);
    }

    public bool HasMismatch
    {
        get => _hasMismatch;
        private set => Set(ref _hasMismatch, value);
    }

    /// <summary>
    /// Columns of the list if it is a table.
    /// </summary>
    public ObservableCollection<ColumnViewModel> Columns { get; } = [];

    public bool HasColumns => Columns.Count > 0;

    /// <summary>
    /// Answers can be matched in different ways: names of files contain numbers of questions or titles.
    /// </summary>
    public bool CanSelectMatching
    {
        get => _canSelectMatching;
        private set => Set(ref _canSelectMatching, value);
    }

    public IReadOnlyDictionary<string, string> Matchings { get; } = EnumOptions.Create(
        (AnswerMatching.Auto, Loc.T("автоматически", "automatically")),
        (AnswerMatching.ByNumber, Loc.T("по номеру в имени файла", "by number in the file name")),
        (AnswerMatching.ByTitle, Loc.T("по названию в имени файла", "by title in the file name")),
        (AnswerMatching.ByOrder, Loc.T("по порядку", "by order")));

    /// <summary>
    /// Name of the <see cref="AnswerMatching" /> value.
    /// </summary>
    public string Matching
    {
        get => _matching.ToString();
        set
        {
            if (Enum.TryParse<AnswerMatching>(value, out var matching))
            {
                SetOption(ref _matching, matching);
            }
        }
    }

    public AnswerMatching MatchingValue => _matching;

    /// <summary>
    /// Some answers have no files.
    /// </summary>
    public bool HasAnswersWithoutFiles
    {
        get => _hasAnswersWithoutFiles;
        private set => Set(ref _hasAnswersWithoutFiles, value);
    }

    public bool CreateWithoutFiles
    {
        get => _createWithoutFiles;
        set => SetOption(ref _createWithoutFiles, value);
    }

    public string MissingFilesText
    {
        get => _missingFilesText;
        set => SetOption(ref _missingFilesText, value ?? "");
    }

    /// <summary>
    /// Copies names of files to the list where they can be corrected.
    /// </summary>
    public SimpleCommand EditNames { get; }

    /// <summary>
    /// Questions whose names can be used as answers.
    /// </summary>
    private IReadOnlyList<MediaGroup> _groups = [];

    public MediaAnswersViewModel() => EditNames = new SimpleCommand(_ =>
    {
        var names = MediaPackagePlanner.GetAnswersFromNames(_groups);
        SetList(string.Join('\n', names.Select(name => string.Join("; ", name.Answers))));
    });

    /// <summary>
    /// The list is going to be replaced. The field does it itself, so the user can return the previous text.
    /// </summary>
    public event Action<string>? ListReplacing;

    /// <summary>
    /// Replaces the list with a complete one.
    /// </summary>
    public void SetList(string text)
    {
        ListReplacing?.Invoke(text);
        Text = text;
        UseList = true;
        ExpectedCount = AnswerList.Parse(text).Lines.Count;
        OnChanged();
    }

    /// <summary>
    /// Prepares copied text. Copied cells can contain line breaks: they are flattened, so one line is still one question.
    /// </summary>
    public static string Prepare(string text)
    {
        text = TextCleaner.Clean(text);
        var rows = DelimitedText.Parse(text, '\t');
        return text.Contains('\t') || rows.Count < text.TrimEnd().Count('\n') + 1 ? AnswerList.FromTable(rows) : text;
    }

    /// <summary>
    /// Reads a text file or a table.
    /// </summary>
    public async Task LoadAsync(string path)
    {
        if (await TableFile.TryReadTextAsync(path) is not { } data)
        {
            return;
        }

        var text = TextDecoder.Decode(data, TextDecoder.Detect(data));

        if (DelimitedText.TryReadDirective(text) is { } directive)
        {
            text = AnswerList.FromTable(DelimitedText.Parse(directive.Text, directive.Delimiter));
        }
        else if (!Path.GetExtension(path).Equals(".txt", StringComparison.OrdinalIgnoreCase) || text.Contains('\t'))
        {
            text = AnswerList.FromTable(DelimitedText.Parse(text, DelimitedText.DetectDelimiter(text)));
        }

        SetList(TextCleaner.Clean(text));
    }

    /// <summary>
    /// Selects names of files as answers if they are real names ("Франция.png") and there is no list.
    /// </summary>
    public void SuggestNames(IReadOnlyList<MediaGroup> groups)
    {
        if (Text.Length == 0)
        {
            var names = groups.Select(group => NotLetters.Replace(group.Title, " ").Trim().ToLowerInvariant()).Where(name => name.Length > 1).Distinct().Count();
            UseNames = groups.Count > 1 && names >= groups.Count * RequiredNamePart;
        }
    }

    /// <summary>
    /// Reads the list.
    /// </summary>
    public AnswerList Read()
    {
        var result = UseNames ? AnswerList.Empty : AnswerList.Parse(Text, _columnKinds);

        if (result.Columns.Select(column => column.Header).SequenceEqual(Columns.Select(column => column.Header)))
        {
            return result;
        }

        // Another table has been pasted: the meaning of columns is recognized again
        _columnKinds = null;
        result = UseNames ? AnswerList.Empty : AnswerList.Parse(Text);
        Columns.Clear();

        foreach (var column in result.Columns)
        {
            var item = new ColumnViewModel(column.Header, column.Sample, column.Kind, EnumOptions.Create(TableColumn.AnswerListKinds));

            item.Changed += () =>
            {
                _columnKinds = [.. Columns.Select(other => other.KindValue)];
                OnChanged();
            };

            Columns.Add(item);
        }

        OnPropertyChanged(nameof(HasColumns));
        return result;
    }

    /// <summary>
    /// Compares answers with questions.
    /// </summary>
    public void Compare(AnswerList answers, IReadOnlyList<MediaGroup> groups)
    {
        _groups = groups;

        var numbers = groups.Select(group => group.Number).ToArray();
        var hasNumbers = numbers.Length > 0 && !numbers.Contains(null) && numbers.Distinct().Count() == numbers.Length;
        var (matched, matching) = AnswerMatcher.Match(groups, answers.Lines, _matching);

        CanSelectMatching = answers.Lines.Count > 0 && (hasNumbers || matching == AnswerMatching.ByTitle || _matching != AnswerMatching.Auto);
        var withoutFiles = matched.Count(item => item.Group == null);
        var withoutAnswer = matched.Count(item => item.Group != null && item.Answer is not { Answers.Count: > 0 });
        var (answerCount, questionCount) = (answers.Lines.Count, groups.Count);

        HasAnswersWithoutFiles = questionCount > 0 && withoutFiles > 0;
        IsComplete = questionCount > 0 && (UseNames || answerCount > 0 && withoutAnswer == 0 && withoutFiles == 0);
        HasMismatch = questionCount > 0 && !UseNames && answerCount > 0 && !IsComplete;

        Info = (questionCount, answerCount) switch
        {
            (0, 0) => "",
            _ when UseNames => Loc.T("Ответы взяты из имён", "Answers are taken from names"),
            (_, 0) => Loc.T($"Нужно ответов: {questionCount}", $"Answers required: {questionCount}"),
            (0, _) => WizardText.Answers(answerCount),
            _ when IsComplete && matching == AnswerMatching.ByTitle => Loc.T(
                $"{WizardText.Answers(answerCount)}: по одному на каждый вопрос. Найдены по названиям в именах файлов",
                $"{WizardText.Answers(answerCount)}: one for every question. They are found by titles in file names"),
            _ when IsComplete => Loc.T($"{WizardText.Answers(answerCount)}: по одному на каждый вопрос", $"{WizardText.Answers(answerCount)}: one for every question"),
            _ when matching == AnswerMatching.ByTitle => Loc.T(
                $"{WizardText.Answers(answerCount)}. Без файлов: {withoutFiles}, без ответа: {withoutAnswer}. Сопоставлено по названиям в именах файлов",
                $"{WizardText.Answers(answerCount)}. Without files: {withoutFiles}, without an answer: {withoutAnswer}. Matched by titles in file names"),
            _ when matching == AnswerMatching.ByNumber => Loc.T(
                $"{WizardText.Answers(answerCount)}, а файлы есть для {questionCount}. Сопоставлено по номерам",
                $"{WizardText.Answers(answerCount)}, files exist for {questionCount}. Matched by numbers"),
            _ when answerCount < questionCount => Loc.T(
                $"{WizardText.Answers(answerCount)} на {CountText.Questions(questionCount)}: не хватает {questionCount - answerCount}",
                $"{WizardText.Answers(answerCount)} for {CountText.Questions(questionCount)}: {questionCount - answerCount} missing"),
            _ when answerCount > questionCount => Loc.T(
                $"{WizardText.Answers(answerCount)} на {CountText.Questions(questionCount)}: лишних {answerCount - questionCount}",
                $"{WizardText.Answers(answerCount)} for {CountText.Questions(questionCount)}: {answerCount - questionCount} extra"),
            _ => Loc.T($"{WizardText.Answers(answerCount)}, пустых: {withoutAnswer}", $"{WizardText.Answers(answerCount)}, empty: {withoutAnswer}"),
        };
    }
}
