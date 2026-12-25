using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services;
using SIQuester.Mac.Tools.Wizards.Table;
using SIQuester.Mac.Views.Workspaces;

namespace SIQuester.Mac.Tools.Wizards.Views;

/// <summary>
/// Row of the package preview.
/// </summary>
internal abstract class PreviewRow : WizardOptions
{
    private string _title = "";
    private string _details = "";

    /// <summary>
    /// Name of the round or the theme.
    /// </summary>
    public string Title
    {
        get => _title;
        protected set => Set(ref _title, value);
    }

    /// <summary>
    /// Additional information.
    /// </summary>
    public string Details
    {
        get => _details;
        protected set => Set(ref _details, value);
    }
}

/// <summary>
/// Header of a round.
/// </summary>
internal sealed class RoundRow : PreviewRow
{
    private bool _isFinal;

    public bool IsFinal
    {
        get => _isFinal;
        private set => Set(ref _isFinal, value);
    }

    public void Show(DraftRound round)
    {
        Title = round.Model.Name;
        IsFinal = round.Model.Type == RoundTypes.Final;

        var count = round.Themes.Sum(theme => theme.Questions.Count);
        Details = $"{CountText.Themes(round.Themes.Count)}, {CountText.Questions(count)}";
    }
}

/// <summary>
/// Header of a theme.
/// </summary>
internal sealed class ThemeRow : PreviewRow
{
    public void Show(DraftTheme theme)
    {
        Title = theme.Model.Name;
        Details = theme.Questions.Count == 0 ? CountText.Questions(0) : "";
    }
}

/// <summary>
/// Question of the preview.
/// </summary>
internal sealed class QuestionRow : PreviewRow
{
    private DraftQuestion? _question;
    private string _price = "";
    private string _text = "";
    private string _answer = "";
    private string _typeName = "";
    private string _options = "";
    private string _problems = "";
    private bool _isAnswerMissing;
    private IReadOnlyList<FrameItem> _frames = [];
    private IReadOnlyList<FrameItem> _answerFrames = [];

    /// <summary>
    /// Question of the last shown draft.
    /// </summary>
    public DraftQuestion? Question => _question;

    public string Price
    {
        get => _price;
        private set => Set(ref _price, value);
    }

    public string Text
    {
        get => _text;
        private set => Set(ref _text, value);
    }

    /// <summary>
    /// Right answers.
    /// </summary>
    public string Answer
    {
        get => _answer;
        private set => Set(ref _answer, value);
    }

    public bool IsAnswerMissing
    {
        get => _isAnswerMissing;
        private set => Set(ref _isAnswerMissing, value);
    }

    /// <summary>
    /// Name of the question type. Empty for the default type.
    /// </summary>
    public string TypeName
    {
        get => _typeName;
        private set => Set(ref _typeName, value);
    }

    /// <summary>
    /// Answer options.
    /// </summary>
    public string Options
    {
        get => _options;
        private set => Set(ref _options, value);
    }

    /// <summary>
    /// Description of problems.
    /// </summary>
    public string Problems
    {
        get => _problems;
        private set => Set(ref _problems, value);
    }

    /// <summary>
    /// Media files of the question.
    /// </summary>
    public IReadOnlyList<FrameItem> Frames
    {
        get => _frames;
        private set => Set(ref _frames, value);
    }

    /// <summary>
    /// Media files which are shown with the right answer.
    /// </summary>
    public IReadOnlyList<FrameItem> AnswerFrames
    {
        get => _answerFrames;
        private set => Set(ref _answerFrames, value);
    }

    public void Show(DraftQuestion question, DraftMedia media)
    {
        _question = question;
        var model = question.Model;
        var body = GetContent(model, QuestionParameterNames.Question);

        Title = question.IsTableRow ? $"{Loc.T("строка", "row")} {question.Number}" : $"{Loc.T("№", "No.")} {question.Number}";
        Price = CellFormats.FormatPrice(model.Price);
        TypeName = model.TypeName == QuestionTypes.Default ? "" : OptionLists.GetName(OptionLists.QuestionTypes, model.TypeName);
        Text = string.Join('\n', body.Where(item => item.Type == ContentTypes.Text && !string.IsNullOrWhiteSpace(item.Value)).Select(item => item.Value.Trim()));
        Details = model.Info.Comments.Text;
        Problems = string.Join('\n', question.Problems.Select(problem => problem.Message));
        IsAnswerMissing = !question.HasAnswer;
        (Options, Answer) = GetAnswers(model);

        // The same list is kept if nothing has been changed, so pictures do not blink
        Frames = Update(Frames, body, media);
        AnswerFrames = Update(AnswerFrames, GetContent(model, QuestionParameterNames.Answer), media);
    }

    private static IReadOnlyList<ContentItem> GetContent(Question model, string name) =>
        model.Parameters.TryGetValue(name, out var parameter) && parameter.ContentValue != null ? parameter.ContentValue : [];

    private static IReadOnlyList<FrameItem> Update(IReadOnlyList<FrameItem> frames, IReadOnlyList<ContentItem> content, DraftMedia media)
    {
        FrameItem[] result = [.. content.Where(item => item.Type != ContentTypes.Text).Select(item => new FrameItem(item, media.Find(item)?.Source))];
        return frames.SequenceEqual(result) ? frames : result;
    }

    private static (string Options, string Answer) GetAnswers(Question model)
    {
        var answer = string.Join(", ", model.Right.Where(item => item.Length > 0));

        if (!model.Parameters.TryGetValue(QuestionParameterNames.AnswerOptions, out var parameter) || parameter.GroupValue is not { } options)
        {
            return ("", answer);
        }

        var texts = options.ToDictionary(option => option.Key, option => string.Join(' ', option.Value.ContentValue?.Select(item => item.Value) ?? []));

        return (
            string.Join("   ", texts.Select(option => $"{option.Key}) {option.Value}")),
            texts.TryGetValue(answer, out var text) ? $"{answer}) {text}" : answer);
    }
}
