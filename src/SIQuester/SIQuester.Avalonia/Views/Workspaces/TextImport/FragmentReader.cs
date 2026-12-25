namespace SIQuester.Mac.Views.Workspaces.TextImport;

/// <summary>
/// Reads fragments of a text by templates.
/// </summary>
/// <remarks>
/// The last question of a theme is followed by the header of the next theme, so it is read by several templates.
/// </remarks>
internal sealed class FragmentReader
{
    /// <summary>
    /// Added to the beginning of the text: templates of headers usually begin with line breaks.
    /// </summary>
    private const string HeaderPrefix = "\n\n\n";

    private readonly bool _isStandardLogic;
    private readonly int _groupCount;

    private readonly FragmentPattern _header;
    private readonly FragmentPattern _question;
    private readonly FragmentPattern _lastQuestion;
    private readonly FragmentPattern _answer;
    private readonly FragmentPattern _lastAnswer;
    private readonly FragmentPattern _names;

    /// <param name="templates">Templates.</param>
    /// <param name="groupCount">Number of groups in the text including the header.</param>
    /// <exception cref="TemplateFormatException">A template contains an error.</exception>
    public FragmentReader(TemplateSet templates, int groupCount)
    {
        _isStandardLogic = templates.IsStandardLogic;
        _groupCount = groupCount;

        PatternPart create(TemplateKind kind, bool isOptional = false, bool isAvoided = false) =>
            new([.. templates.Get(kind).Select(template => TemplateNotation.Parse(template, TextObjects.Get(kind)))], isOptional, isAvoided);

        var question = create(TemplateKind.Question);
        var answer = create(TemplateKind.Answer);
        var round = create(TemplateKind.Round, true);
        var theme = create(TemplateKind.Theme);

        // The template of the package usually suits any text, but the name of the first round must not be taken for it
        _header = new FragmentPattern(create(TemplateKind.Package, true, true), round, theme);
        _question = new FragmentPattern(question);
        _lastQuestion = _isStandardLogic ? new FragmentPattern(question, round, theme) : new FragmentPattern(question, create(TemplateKind.Separator));
        _answer = new FragmentPattern(answer);
        _lastAnswer = new FragmentPattern(answer, round, theme);
        _names = new FragmentPattern(new PatternPart([[new ObjectElement(TextObjects.Trash, 0, 0)]]), round, theme);
    }

    /// <summary>
    /// Reads the fragment.
    /// </summary>
    /// <param name="group">Group index.</param>
    /// <param name="isLast">Is the fragment the last one in its group.</param>
    /// <param name="text">Fragment text.</param>
    public FragmentMatch Read(int group, bool isLast, string text)
    {
        if (group == 0)
        {
            return ReadHeader(text);
        }

        var isAnswer = IsAnswerGroup(_isStandardLogic, group);

        if (!isLast || group == _groupCount - 1)
        {
            return (isAnswer ? _answer : _question).Match(text);
        }

        var match = (isAnswer ? _lastAnswer : _lastQuestion).Match(text);
        var hasNames = _isStandardLogic || isAnswer;

        return match.IsSuccess || !hasNames ? match : match with { Names = _names.Match(text) is { IsSuccess: true } names ? names : null };
    }

    /// <summary>
    /// Does the group contain answers to questions of the previous group.
    /// </summary>
    public static bool IsAnswerGroup(bool isStandardLogic, int group) => !isStandardLogic && group > 0 && group % 2 == 0;

    private FragmentMatch ReadHeader(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return new FragmentMatch { IsSuccess = true, Position = text.Length }; // The first theme does not have a name
        }

        var match = _header.Match(HeaderPrefix + text);

        return match with
        {
            Position = Math.Max(0, match.Position - HeaderPrefix.Length),
            Objects = [.. match.Objects.Select(found => found with { Start = found.Start - HeaderPrefix.Length })],
        };
    }
}
