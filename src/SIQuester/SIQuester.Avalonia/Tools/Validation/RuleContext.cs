using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tools.Bulk;
using Resources = SIQuester.Properties.Resources;

namespace SIQuester.Mac.Tools.Validation;

/// <summary>
/// Element which is being checked and its place in the package.
/// </summary>
/// <param name="Snapshot">Checked package.</param>
/// <param name="Path">Position of the element or null for the package.</param>
/// <param name="Owner">Package, round, theme or question.</param>
/// <param name="Group">Title of the round and the theme.</param>
/// <param name="Element">Title inside the group.</param>
internal record ElementContext(PackageSnapshot Snapshot, ItemPath? Path, InfoOwner Owner, string Group, string Element = "")
{
    /// <summary>
    /// Creates a finding for the element.
    /// </summary>
    public Finding Find(string ruleId, Severity severity, string message, string? details = null) => new(ruleId, severity, message)
    {
        Details = details,
        Path = Path,
        Group = Group,
        Element = Element,
        Target = Owner
    };

    /// <summary>
    /// Enumerates the package and all its rounds, themes and questions.
    /// </summary>
    public static IEnumerable<ElementContext> Enumerate(PackageSnapshot snapshot)
    {
        yield return new ElementContext(snapshot, null, snapshot.Package, Loc.T("Пакет", "Package"));

        foreach (var (roundIndex, round) in snapshot.Package.Rounds.Index())
        {
            var roundTitle = GetTitle(round.Name, Resources.Round, roundIndex);
            yield return new RoundContext(snapshot, new ItemPath(roundIndex), round, roundTitle);

            foreach (var (themeIndex, theme) in round.Themes.Index())
            {
                var themeTitle = $"{roundTitle} › {GetTitle(theme.Name, Resources.Theme, themeIndex)}";
                yield return new ThemeContext(snapshot, new ItemPath(roundIndex, themeIndex), round, theme, themeTitle);

                foreach (var (questionIndex, question) in theme.Questions.Index())
                {
                    yield return new QuestionContext(snapshot, new ItemPath(roundIndex, themeIndex, questionIndex), round, theme, question, themeTitle);
                }
            }
        }
    }

    /// <summary>
    /// Gets the name of the item. An item without a name is described by its number.
    /// </summary>
    private static string GetTitle(string name, string type, int index) =>
        string.IsNullOrWhiteSpace(name) ? $"{type} {index + 1}" : QuestionSummary.ToSingleLine(name);
}

/// <summary>
/// Round which is being checked.
/// </summary>
internal sealed record RoundContext(PackageSnapshot Snapshot, ItemPath? Path, Round Round, string Group)
    : ElementContext(Snapshot, Path, Round, Group);

/// <summary>
/// Theme which is being checked.
/// </summary>
internal sealed record ThemeContext(PackageSnapshot Snapshot, ItemPath? Path, Round Round, Theme Theme, string Group)
    : ElementContext(Snapshot, Path, Theme, Group);

/// <summary>
/// Question which is being checked.
/// </summary>
internal sealed record QuestionContext(PackageSnapshot Snapshot, ItemPath? Path, Round Round, Theme Theme, Question Question, string Group)
    : ElementContext(Snapshot, Path, Question, Group, Question.Price == Question.InvalidPrice ? Resources.EmptyQuestion : Question.Price.ToString())
{
    /// <summary>
    /// Is it a question without content which is never played.
    /// </summary>
    public bool IsEmpty => Question.Price == Question.InvalidPrice;

    public string AnswerType { get; } = QuestionSummary.GetAnswerType(Question);

    /// <summary>
    /// Gets a value of a simple parameter or null if the question does not have it.
    /// </summary>
    public string? GetParameter(string name) => Question.Parameters.TryGetValue(name, out var parameter) ? parameter.SimpleValue : null;

    /// <summary>
    /// Creates a finding for a content item of the question.
    /// </summary>
    public Finding Find(ContentItem item, string ruleId, Severity severity, string message, string? details = null) =>
        Find(ruleId, severity, message, details) with { Target = item };

    /// <summary>
    /// Enumerates content items: the question body, the complex answer and answer options.
    /// </summary>
    public IEnumerable<ContentItem> Content => Question.GetContent();

    /// <summary>
    /// Gets answer options.
    /// </summary>
    public StepParameters? Options =>
        Question.Parameters.TryGetValue(QuestionParameterNames.AnswerOptions, out var options) ? options.GroupValue : null;
}
