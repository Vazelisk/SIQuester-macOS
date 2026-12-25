using Avalonia.Media;
using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services;
using SIQuester.Mac.Services.Editing;
using SIQuester.Mac.Views.Editors;
using SIQuester.ViewModel;
using SIQuester.ViewModel.Helpers;
using SIQuester.ViewModel.Model;
using System.Globalization;
using Resources = SIQuester.Properties.Resources;

namespace SIQuester.Mac.Views.Tree;

/// <summary>
/// Content item shown in the short form.
/// </summary>
/// <param name="Source">Content item. Provides access to the media file.</param>
/// <param name="Type">Content type.</param>
/// <param name="Text">Text without line breaks, or a file name.</param>
/// <param name="IsOral">The text is read by the showman.</param>
/// <param name="Duration">Duration or zero.</param>
/// <param name="IsJoined">The item is played together with the next one.</param>
/// <param name="IsMissing">The package does not contain the file.</param>
internal sealed record SummaryItem(ContentItemViewModel Source, string Type, string Text, bool IsOral, TimeSpan Duration, bool IsJoined, bool IsMissing);

/// <summary>
/// Short description of a question: allows to review the package without opening every question.
/// </summary>
internal sealed record QuestionSummary
{
    private const int MaxTextLength = 500;

    /// <summary>
    /// Type name. Empty for the default type.
    /// </summary>
    public string TypeName { get; init; } = "";

    /// <summary>
    /// Colour of the type in the table of questions. Null for simple questions.
    /// </summary>
    public IBrush? TypeBrush { get; init; }

    /// <summary>
    /// How the question is played, including the theme and the price of a secret question.
    /// </summary>
    public string TypeDetails { get; init; } = "";

    /// <summary>
    /// Question body in the order of playing. Blank texts are skipped.
    /// </summary>
    public IReadOnlyList<SummaryItem> Content { get; init; } = [];

    /// <summary>
    /// The question must have content, but it does not.
    /// </summary>
    public bool IsContentMissing { get; init; }

    /// <summary>
    /// Content of the complex answer.
    /// </summary>
    public IReadOnlyList<SummaryItem> AnswerContent { get; init; } = [];

    /// <summary>
    /// Right answers.
    /// </summary>
    public string Answer { get; init; } = "";

    /// <summary>
    /// The question must have an answer, but it does not.
    /// </summary>
    public bool IsAnswerMissing { get; init; }

    /// <summary>
    /// Right and wrong answers, answer options.
    /// </summary>
    public string AnswerDetails { get; init; } = "";

    /// <summary>
    /// Time for the answer in seconds.
    /// </summary>
    public int? AnswerDuration { get; init; }

    /// <summary>
    /// Authors, sources and comments.
    /// </summary>
    public string Info { get; init; } = "";

    public bool Equals(QuestionSummary? other) =>
        other != null
        && (TypeName, TypeDetails, IsContentMissing) == (other.TypeName, other.TypeDetails, other.IsContentMissing)
        && (Answer, IsAnswerMissing, AnswerDetails, AnswerDuration, Info) == (other.Answer, other.IsAnswerMissing, other.AnswerDetails, other.AnswerDuration, other.Info)
        && Content.SequenceEqual(other.Content)
        && AnswerContent.SequenceEqual(other.AnswerContent);

    public override int GetHashCode() => HashCode.Combine(TypeName, Answer, Content.Count);

    /// <summary>
    /// Describes the question.
    /// </summary>
    public static QuestionSummary Create(QuestionViewModel question)
    {
        var isNormallyEmpty = question.Model.IsNormallyEmpty();
        var answer = GetAnswer(question);

        return new QuestionSummary
        {
            TypeName = question.TypeName == QuestionTypes.Default ? "" : OptionLists.GetName(OptionLists.QuestionTypes, question.TypeName),
            TypeBrush = OptionLists.GetQuestionTypeBrush(question.TypeName),
            TypeDetails = GetTypeDetails(question),
            Content = GetContent(question, QuestionParameterNames.Question),
            IsContentMissing = !isNormallyEmpty && !question.Model.HasContent(),
            AnswerContent = GetContent(question, QuestionParameterNames.Answer),
            Answer = answer,
            IsAnswerMissing = !isNormallyEmpty && !question.Model.HasAnswer(),
            AnswerDetails = GetAnswerDetails(question, answer),
            AnswerDuration = question.AnswerDuration,
            Info = GetInfo(question)
        };
    }

    private static IReadOnlyList<SummaryItem> GetContent(QuestionViewModel question, string parameterName)
    {
        if (!question.Parameters.TryGetValue(parameterName, out var parameter) || parameter.ContentValue == null)
        {
            return [];
        }

        var document = PackageItemMover.GetDocument(question);
        var items = parameter.ContentValue.Where(item => !string.IsNullOrWhiteSpace(item.Model.Value)).ToArray();

        return [.. items.Select((item, index) => CreateItem(document, item, index == items.Length - 1))];
    }

    private static SummaryItem CreateItem(QDocument? document, ContentItemViewModel item, bool isLast)
    {
        var model = item.Model;
        var storage = model.IsRef ? document?.TryGetCollectionByMediaType(model.Type) : null;

        return new SummaryItem(
            item,
            model.Type,
            model.Type == ContentTypes.Text ? GetShortText(model.Value) : model.Value,
            model.Placement == ContentPlacements.Replic,
            model.Duration,
            !model.WaitForFinish && !isLast,
            storage?.GetLength(model.Value) < 0);
    }

    /// <summary>
    /// Makes a single line from the beginning of the text.
    /// </summary>
    private static string GetShortText(string text)
    {
        var line = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return line.Length > MaxTextLength ? string.Concat(line.AsSpan(0, MaxTextLength), "…") : line;
    }

    private static string GetTypeDetails(QuestionViewModel question)
    {
        var lines = new List<string> { QuestionTypeEditor.GetHint(question.TypeName) };

        if (question.Parameters.TryGetValue(QuestionParameterNames.Theme, out var theme) && theme.Model.SimpleValue.Length > 0)
        {
            lines.Add($"{Resources.Theme}: {theme.Model.SimpleValue}");
        }

        if (question.Parameters.TryGetValue(QuestionParameterNames.Price, out var price) && price.NumberSetValue is { } numbers)
        {
            lines.Add($"{Resources.Price}: {GetNumbers(numbers)}");
        }

        if (question.Parameters.TryGetValue(QuestionParameterNames.SelectionMode, out var mode))
        {
            lines.Add($"{Resources.SelectionMode}: {OptionLists.GetName(OptionLists.SelectionModes, mode.Model.SimpleValue)}");
        }

        return string.Join(Environment.NewLine, lines);
    }

    private static string GetNumbers(NumberSetEditorNewViewModel numbers) => numbers.Mode switch
    {
        NumberSetMode.FixedValue => numbers.Minimum.ToString(CultureInfo.InvariantCulture),
        NumberSetMode.Range => $"{numbers.Minimum} {Resources.Or} {numbers.Maximum}",
        NumberSetMode.RangeWithStep => $"{Resources.From} {numbers.Minimum} {Resources.To} {numbers.Maximum} {Resources.WithStep} {numbers.Step}",
        _ => Resources.NumberSetModeMinimumOrMaximumInRound
    };

    private static string GetAnswer(QuestionViewModel question)
    {
        var right = question.Right.FirstOrDefault() ?? "";

        switch (question.Parameters.AnswerType)
        {
            case StepParameterValues.SetAnswerTypeType_Select:
                return right.Length > 0 && question.AnswerOptions?.GroupValue?.FirstOrDefault(option => option.Key == right).Value is { } rightOption
                    ? GetOption(right, rightOption)
                    : right;

            case StepParameterValues.SetAnswerTypeType_Number:
                return right.Length > 0 && GetDeviation(question) is { Length: > 0 } deviation ? $"{right} ± {deviation}" : right;

            case StepParameterValues.SetAnswerTypeType_Point:
                return PointGeometry.TryParse(right, out var point, out _)
                    ? $"{Loc.T("Точка", "Point")} ({PointGeometry.FormatNumber(point.X)}; {PointGeometry.FormatNumber(point.Y)})"
                    : "";

            case StepParameterValues.SetAnswerTypeType_ManagedByClient:
                return Resources.SetAnswerTypeType_ManagedByClient;

            default:
                return Join(question.Right);
        }
    }

    private static string? GetDeviation(QuestionViewModel question) =>
        question.Parameters.TryGetValue(QuestionParameterNames.AnswerDeviation, out var deviation) && deviation.Model.SimpleValue != "0"
            ? deviation.Model.SimpleValue
            : null;

    private static string GetOption(string label, StepParameterViewModel option)
    {
        var item = option.ContentValue?.FirstOrDefault()?.Model;

        return item == null
            ? label
            : $"{label}. {(item.Type == ContentTypes.Text ? GetShortText(item.Value) : $"{OptionLists.GetName(OptionLists.MediaTypes, item.Type)}: {item.Value}")}";
    }

    private static string Join(IEnumerable<string> items) => string.Join(", ", items.Where(item => !string.IsNullOrWhiteSpace(item)));

    private static string GetAnswerDetails(QuestionViewModel question, string answer)
    {
        var lines = new List<string>();

        if (question.AnswerOptions?.GroupValue is { } options)
        {
            lines.AddRange(options.Select(option => (option.Key == question.Right.FirstOrDefault() ? "✓ " : "     ") + GetOption(option.Key, option.Value)));
        }
        else if (answer.Length > 0)
        {
            lines.Add(answer);
        }

        if (Join(question.Wrong) is { Length: > 0 } wrong)
        {
            lines.Add($"{Resources.WrongAnswers}: {wrong}");
        }

        return string.Join(Environment.NewLine, lines);
    }

    private static string GetInfo(QuestionViewModel question)
    {
        var info = question.Info;

        if (!InfoHost.HasInfo(info) || PackageItemMover.GetDocument(question)?.Document is not { } document)
        {
            return "";
        }

        return string.Join(Environment.NewLine, new[]
        {
            (Title: Resources.AuthorsHeader, Text: Join(document.ResolveAuthors(info.Authors.Model))),
            (Title: Resources.SourcesHeader, Text: Join(document.ResolveSources(info.Sources.Model))),
            (Title: Resources.CommentsHeader, Text: GetShortText(info.Comments.Text)),
            (Title: Resources.ShowmanCommentsHeader, Text: GetShortText(info.ShowmanComments.Text))
        }.Where(line => line.Text.Length > 0).Select(line => $"{line.Title} {line.Text}"));
    }
}
