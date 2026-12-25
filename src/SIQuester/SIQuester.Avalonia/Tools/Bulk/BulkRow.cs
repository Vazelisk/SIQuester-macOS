using Avalonia.Media;
using SIPackages;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services;
using SIQuester.Mac.Views.Workspaces;
using SIQuester.ViewModel;
using SIQuester.ViewModel.Helpers;

namespace SIQuester.Mac.Tools.Bulk;

/// <summary>
/// Row of the table: a theme or a question.
/// </summary>
public abstract class BulkTableRow : ToolViewModel, IToolRow
{
    internal ItemPath Path { get; }

    internal IItemViewModel Item { get; }

    object? IToolRow.Key => Item;

    private protected BulkTableRow(ItemPath path, IItemViewModel item)
    {
        Path = path;
        Item = item;
    }
}

/// <summary>
/// Title of a theme. The check box selects all its questions.
/// </summary>
/// <remarks>
/// A theme without questions and a round without themes have such a row too: they can be renamed and get authors.
/// </remarks>
public sealed class BulkGroupRow : BulkTableRow
{
    private bool _isChecked;

    /// <summary>
    /// Name of the round.
    /// </summary>
    public string Round { get; }

    /// <summary>
    /// Name of the theme. It is empty for a round without themes.
    /// </summary>
    public string Theme { get; }

    /// <summary>
    /// All questions of the theme.
    /// </summary>
    internal IReadOnlyList<BulkRow> Questions { get; }

    /// <summary>
    /// Questions which match the filter.
    /// </summary>
    internal IReadOnlyList<BulkRow> VisibleQuestions { get; private set; } = [];

    /// <summary>
    /// Is it a theme without questions or a round without themes.
    /// </summary>
    internal bool IsEmpty => Questions.Count == 0;

    /// <summary>
    /// Number of questions.
    /// </summary>
    public string QuestionCount { get; private set => Set(ref field, value); } = "";

    /// <summary>
    /// State of the check box. Null means that only a part of questions is selected.
    /// </summary>
    public bool? IsChecked => IsEmpty
        ? _isChecked
        : VisibleQuestions.All(question => question.IsChecked) ? true : VisibleQuestions.Any(question => question.IsChecked) ? null : false;

    internal BulkGroupRow(ItemPath path, IItemViewModel item, string round, string theme, IReadOnlyList<BulkRow> questions) : base(path, item)
    {
        Round = round;
        Theme = theme;
        Questions = questions;
    }

    /// <summary>
    /// Selects an empty theme or round.
    /// </summary>
    internal void SetChecked(bool value)
    {
        _isChecked = value;
        UpdateState();
    }

    /// <summary>
    /// Updates the check box after changes of questions.
    /// </summary>
    internal void UpdateState() => OnPropertyChanged(nameof(IsChecked));

    internal void SetVisibleQuestions(IReadOnlyList<BulkRow> questions)
    {
        VisibleQuestions = questions;

        QuestionCount = !IsEmpty
            ? CountText.Questions(questions.Count)
            : Path.Theme == -1 ? Loc.T("нет тем", "no themes") : Loc.T("нет вопросов", "no questions");

        UpdateState();
    }

    /// <summary>
    /// Do the names of the theme or the round contain the text.
    /// </summary>
    internal bool Contains(string text) =>
        Round.Contains(text, StringComparison.CurrentCultureIgnoreCase) || Theme.Contains(text, StringComparison.CurrentCultureIgnoreCase);

    public override string ToString() => RowText.Join(Round, Theme, QuestionCount, RowText.GetState(IsChecked));
}

/// <summary>
/// Question in the table.
/// </summary>
public sealed class BulkRow : BulkTableRow
{
    internal Question Question { get; }

    public string Price { get; }

    public string Type { get; }

    /// <summary>
    /// Colour of the question type, the same as in the tile view.
    /// </summary>
    public IBrush? TypeBrush { get; }

    public string Content { get; }

    public string Duration { get; }

    public string Answer { get; }

    /// <summary>
    /// Is it a cell of the table without a question.
    /// </summary>
    public bool IsEmpty { get; }

    internal string AnswerType { get; } = "";

    /// <summary>
    /// The question must have content but does not have it.
    /// </summary>
    internal bool HasNoContent { get; }

    /// <summary>
    /// The question must have an answer but does not have it.
    /// </summary>
    internal bool HasNoAnswer { get; }

    /// <summary>
    /// Is the question selected for changes.
    /// </summary>
    public bool IsChecked { get; internal set => Set(ref field, value); }

    /// <summary>
    /// Price after the change or null if it is not changed.
    /// </summary>
    public string? NewPrice
    {
        get;
        internal set
        {
            if (Set(ref field, value))
            {
                OnPropertyChanged(nameof(HasNewPrice));
            }
        }
    }

    public bool HasNewPrice => NewPrice != null;

    internal BulkRow(ItemPath path, QuestionViewModel question) : base(path, question)
    {
        Question = question.Model;
        IsEmpty = Question.Price == Question.InvalidPrice;
        Content = QuestionSummary.GetContent(Question);
        Duration = QuestionSummary.GetDuration(QuestionSummary.GetBody(Question));

        if (IsEmpty)
        {
            Price = "—";
            Type = Answer = "";
            return;
        }

        Price = Question.Price.ToString();
        Type = Question.TypeName.Length == 0 ? "" : OptionLists.GetName(OptionLists.QuestionTypes, Question.TypeName);
        TypeBrush = OptionLists.GetQuestionTypeBrush(Question.TypeName);
        Answer = QuestionSummary.GetAnswer(Question);
        AnswerType = QuestionSummary.GetAnswerType(Question);

        if (!Question.IsNormallyEmpty())
        {
            HasNoContent = !Question.HasContent();
            HasNoAnswer = !Question.HasAnswer();
        }
    }

    /// <summary>
    /// Do texts of the question contain the text: in the same places as the search in the document.
    /// </summary>
    internal bool Contains(string text) => Question.Contains(text);

    public override string ToString() => RowText.Join(Price, Type, Content, Duration, Answer, RowText.GetState(IsChecked));
}
