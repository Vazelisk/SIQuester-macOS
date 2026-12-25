using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services;
using SIQuester.ViewModel;
using System.Runtime.CompilerServices;
using Resources = SIQuester.Properties.Resources;

namespace SIQuester.Mac.Tools.Bulk;

/// <summary>
/// Value of a drop-down filter.
/// </summary>
/// <param name="Key">Filter key or null for all rows.</param>
/// <param name="Title">Title.</param>
public sealed record FilterOption(object? Key, string Title);

/// <summary>
/// Table with all questions of the package: check marks and a filter. Only visible checked rows are changed by bulk operations.
/// </summary>
public sealed class BulkTable : ToolViewModel
{
    private readonly QDocument _document;

    private IReadOnlyList<BulkGroupRow> _groups = [];

    /// <summary>
    /// Last row changed by the user: the start of a range.
    /// </summary>
    private BulkTableRow? _lastRow;

    private bool _isUpdating;

    /// <summary>
    /// Raised when another set of rows is selected for changes.
    /// </summary>
    internal event Action? SelectionChanged;

    public BulkTable(QDocument document)
    {
        _document = document;
        Load(GetActiveItems(document));
    }

    #region Rows

    /// <summary>
    /// Themes and questions which match the filter.
    /// </summary>
    public IReadOnlyList<BulkTableRow> VisibleRows { get; private set => Set(ref field, value); } = [];

    private IEnumerable<BulkRow> Questions => _groups.SelectMany(group => group.Questions);

    /// <summary>
    /// Shows prices which questions will get.
    /// </summary>
    internal void ShowPrices(IReadOnlyDictionary<ItemPath, string> prices)
    {
        foreach (var question in Questions)
        {
            question.NewPrice = prices.GetValueOrDefault(question.Path);
        }
    }

    /// <summary>
    /// Gets items selected in the document: a round or a theme means all its questions.
    /// </summary>
    private static HashSet<IItemViewModel> GetActiveItems(QDocument document)
    {
        var active = document.ActiveNode ?? document.Package;
        var result = new HashSet<IItemViewModel>(ReferenceEqualityComparer.Instance);

        foreach (var (_, item) in BulkPreview.GetItems(document.Package))
        {
            for (var owner = item; owner != null; owner = owner.Owner)
            {
                if (owner == active)
                {
                    result.Add(item);
                    break;
                }
            }
        }

        return result;
    }

    /// <summary>
    /// Creates rows again after a change of the package. Check marks are kept.
    /// </summary>
    internal void Reload() => Load(_groups
        .Where(group => group is { IsEmpty: true, IsChecked: true })
        .Select(group => group.Item)
        .Concat(Questions.Where(question => question.IsChecked).Select(question => question.Item))
        .ToHashSet<IItemViewModel>(ReferenceEqualityComparer.Instance));

    private void Load(HashSet<IItemViewModel> checkedItems)
    {
        var groups = new List<BulkGroupRow>();

        foreach (var (roundIndex, round) in _document.Package.Rounds.Index())
        {
            var roundName = GetName(round.Model.Name);

            if (round.Themes.Count == 0)
            {
                groups.Add(new BulkGroupRow(new ItemPath(roundIndex), round, roundName, "", []));
            }

            foreach (var (themeIndex, theme) in round.Themes.Index())
            {
                var questions = theme.Questions.Select((question, index) => new BulkRow(new ItemPath(roundIndex, themeIndex, index), question)
                {
                    IsChecked = checkedItems.Contains(question)
                });

                groups.Add(new BulkGroupRow(new ItemPath(roundIndex, themeIndex), theme, roundName, GetName(theme.Model.Name), [.. questions]));
            }
        }

        foreach (var group in groups.Where(group => group.IsEmpty && checkedItems.Contains(group.Item)))
        {
            group.SetChecked(true);
        }

        _groups = groups;
        UpdateFilterOptions();
        ApplyFilter();

        static string GetName(string name) => string.IsNullOrWhiteSpace(name) ? Resources.Empty : QuestionSummary.ToSingleLine(name);
    }

    #endregion

    #region Selection

    /// <summary>
    /// Rows which will be changed.
    /// </summary>
    internal IEnumerable<BulkTableRow> SelectedRows =>
        VisibleRows.Where(row => row is BulkRow { IsChecked: true } or BulkGroupRow { IsEmpty: true, IsChecked: true });

    /// <summary>
    /// Number of selected questions.
    /// </summary>
    public string SelectionText { get; private set => Set(ref field, value); } = "";

    /// <summary>
    /// Warns about checked rows which are hidden by the filter.
    /// </summary>
    public string HiddenText { get; private set => Set(ref field, value); } = "";

    /// <summary>
    /// Changes the check mark of the row. The title of a theme changes all its questions.
    /// </summary>
    /// <param name="row">Row.</param>
    /// <param name="isRange">Set the same mark for all rows between the previous changed row and this one.</param>
    public void Toggle(BulkTableRow row, bool isRange)
    {
        var rows = VisibleRows.ToList();
        var index = rows.IndexOf(row);

        if (index == -1)
        {
            return;
        }

        var lastIndex = isRange && _lastRow != null ? rows.IndexOf(_lastRow) : -1;

        if (lastIndex == -1)
        {
            var isChecked = IsChecked(row);
            Check(Expand(row), _ => !isChecked);
        }
        else
        {
            var isChecked = IsChecked(rows[lastIndex]);
            var (start, end) = (Math.Min(index, lastIndex), Math.Max(index, lastIndex));
            Check(rows.Skip(start).Take(end - start + 1).Concat(Expand(row)), _ => isChecked);
        }

        _lastRow = row;
    }

    private static bool IsChecked(BulkTableRow row) => row is BulkRow { IsChecked: true } or BulkGroupRow { IsChecked: true };

    private static IEnumerable<BulkTableRow> Expand(BulkTableRow row) => row is BulkGroupRow { IsEmpty: false } group ? group.VisibleQuestions : [row];

    /// <summary>
    /// Checks all visible rows.
    /// </summary>
    public void CheckAll() => Check(VisibleRows, _ => true);

    /// <summary>
    /// Clears all visible rows.
    /// </summary>
    public void CheckNone() => Check(VisibleRows, _ => false);

    /// <summary>
    /// Checks unchecked visible rows and clears the others.
    /// </summary>
    public void Invert() => Check(VisibleRows, row => !IsChecked(row));

    private void Check(IEnumerable<BulkTableRow> rows, Func<BulkTableRow, bool> selector)
    {
        foreach (var row in rows)
        {
            if (row is BulkRow question)
            {
                question.IsChecked = selector(row);
            }
            else if (row is BulkGroupRow { IsEmpty: true } group)
            {
                group.SetChecked(selector(row));
            }
        }

        foreach (var group in _groups)
        {
            group.UpdateState();
        }

        OnSelectionChanged();
    }

    private void OnSelectionChanged()
    {
        var questionCount = Questions.Count();
        var selectedCount = SelectedRows.OfType<BulkRow>().Count();
        var hiddenCount = Questions.Count(question => question.IsChecked) + _groups.Count(group => group is { IsEmpty: true, IsChecked: true }) - SelectedRows.Count();

        SelectionText = Loc.T(
            $"Отмечено {selectedCount} из {questionCount} {Loc.Plural(questionCount, "вопроса", "вопросов", "вопросов")}",
            $"{selectedCount} of {questionCount} questions are selected");

        HiddenText = hiddenCount == 0
            ? ""
            : Loc.T(
                $"Ещё {hiddenCount} {Loc.Plural(hiddenCount, "отмечен", "отмечены", "отмечены")}, но {Loc.Plural(hiddenCount, "скрыт", "скрыты", "скрыты")} фильтром и не {Loc.Plural(hiddenCount, "изменится", "изменятся", "изменятся")}",
                $"{hiddenCount} more selected items are hidden by the filter and will not be changed");

        SelectionChanged?.Invoke();
    }

    #endregion

    #region Filter

    public IReadOnlyList<FilterOption> Rounds { get; private set => Set(ref field, value); } = [];

    public IReadOnlyList<FilterOption> Themes { get; private set => Set(ref field, value); } = [];

    public IReadOnlyList<FilterOption> Types { get; private set => Set(ref field, value); } = [];

    public IReadOnlyList<FilterOption> AnswerTypes { get; private set => Set(ref field, value); } = [];

    public FilterOption? Round
    {
        get;
        set
        {
            if (SetOption(ref field, value, Rounds))
            {
                UpdateThemeOptions();
                ApplyFilter();
            }
        }
    }

    public FilterOption? Theme
    {
        get;
        set
        {
            if (SetOption(ref field, value, Themes))
            {
                ApplyFilter();
            }
        }
    }

    public FilterOption? Type
    {
        get;
        set
        {
            if (SetOption(ref field, value, Types))
            {
                ApplyFilter();
            }
        }
    }

    public FilterOption? AnswerType
    {
        get;
        set
        {
            if (SetOption(ref field, value, AnswerTypes))
            {
                ApplyFilter();
            }
        }
    }

    public string Text { get; set => SetFilter(ref field, value ?? ""); } = "";

    /// <summary>
    /// Show only questions without a right answer.
    /// </summary>
    public bool OnlyWithoutAnswer { get; set => SetFilter(ref field, value); }

    /// <summary>
    /// Show only questions without a text and media.
    /// </summary>
    public bool OnlyWithoutContent { get; set => SetFilter(ref field, value); }

    private void SetFilter<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (Set(ref field, value, propertyName))
        {
            ApplyFilter();
        }
    }

    /// <summary>
    /// Sets the filter value. A combo box writes null while its items are being replaced: this is not a user choice.
    /// </summary>
    private bool SetOption(ref FilterOption? field, FilterOption? value, IReadOnlyList<FilterOption> options, [CallerMemberName] string? propertyName = null) =>
        !_isUpdating && value != null && options.Contains(value) && Set(ref field, value, propertyName);

    /// <summary>
    /// Creates values of filters. Selected values are kept when it is possible.
    /// </summary>
    private void UpdateFilterOptions()
    {
        var questions = Questions.Where(question => !question.IsEmpty).ToArray();

        var rounds = CreateOptions(
            Loc.T("Все раунды", "All rounds"),
            _groups.Select(group => (Key: (object)group.Path.Round, Title: group.Round)));

        var types = CreateOptions(
            Loc.T("Тип: любой", "Any type"),
            questions.Select(question => (Key: (object)question.Question.TypeName, Title: OptionLists.GetName(OptionLists.QuestionTypes, question.Question.TypeName))));

        var answerTypes = CreateOptions(
            Loc.T("Ответ: любой", "Any answer"),
            questions.Select(question => (Key: (object)question.AnswerType, Title: OptionLists.GetName(OptionLists.AnswerTypes, question.AnswerType))));

        var (round, type, answerType) = (Select(rounds, Round), Select(types, Type), Select(answerTypes, AnswerType));
        ReplaceOptions(() => (Rounds, Types, AnswerTypes) = (rounds, types, answerTypes));
        (Round, Type, AnswerType) = (round, type, answerType);
        UpdateThemeOptions();
    }

    private void UpdateThemeOptions()
    {
        var themes = CreateOptions(
            Loc.T("Все темы", "All themes"),
            _groups
                .Where(group => group.Path.Theme != -1 && IsSelected(Round, group.Path.Round))
                .Select(group => (Key: (object)group.Path, Title: group.Theme)));

        var theme = Select(themes, Theme);
        ReplaceOptions(() => Themes = themes);
        Theme = theme;
    }

    private void ReplaceOptions(Action action)
    {
        _isUpdating = true;

        try
        {
            action();
        }
        finally
        {
            _isUpdating = false;
        }
    }

    private static FilterOption[] CreateOptions(string allTitle, IEnumerable<(object Key, string Title)> options) =>
        [new FilterOption(null, allTitle), .. options.DistinctBy(option => option.Key).Select(option => new FilterOption(option.Key, option.Title))];

    private static FilterOption Select(IReadOnlyList<FilterOption> options, FilterOption? selected) =>
        options.FirstOrDefault(option => Equals(option.Key, selected?.Key)) ?? options[0];

    /// <summary>
    /// Is the value allowed by the filter.
    /// </summary>
    private static bool IsSelected(FilterOption? option, object value) => option?.Key == null || option.Key.Equals(value);

    private void ApplyFilter()
    {
        var text = Text.Trim();
        var hasQuestionFilter = Type?.Key != null || AnswerType?.Key != null || OnlyWithoutAnswer || OnlyWithoutContent;
        var rows = new List<BulkTableRow>();

        foreach (var group in _groups)
        {
            var isVisible = IsSelected(Round, group.Path.Round) && IsSelected(Theme, group.Path);
            var isFound = text.Length == 0 || group.Contains(text);

            group.SetVisibleQuestions(isVisible
                ? [.. group.Questions.Where(question => IsVisible(question) && (isFound || question.Contains(text)))]
                : []);

            if (group.VisibleQuestions.Count > 0 || group.IsEmpty && isVisible && isFound && !hasQuestionFilter)
            {
                rows.Add(group);
                rows.AddRange(group.VisibleQuestions);
            }
        }

        VisibleRows = rows;
        OnSelectionChanged();
    }

    private bool IsVisible(BulkRow row) =>
        (Type?.Key == null || !row.IsEmpty && Type.Key.Equals(row.Question.TypeName))
        && IsSelected(AnswerType, row.AnswerType)
        && (!OnlyWithoutAnswer || row.HasNoAnswer)
        && (!OnlyWithoutContent || row.HasNoContent);

    #endregion
}
