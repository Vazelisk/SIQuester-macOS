using SIPackages;
using SIPackages.Core;

namespace SIQuester.Mac.Tools.Wizards;

/// <summary>
/// Defines importance of a problem.
/// </summary>
internal enum ProblemSeverity
{
    Information,
    Warning,
    Error,
}

/// <summary>
/// Describes something in the source data that the user should know before the package is created.
/// </summary>
/// <param name="Severity">Importance.</param>
/// <param name="Message">Description.</param>
/// <param name="Question">Question with the problem.</param>
internal sealed record WizardProblem(ProblemSeverity Severity, string Message, DraftQuestion? Question = null)
{
    public bool IsError => Severity == ProblemSeverity.Error;

    public bool IsInformation => Severity == ProblemSeverity.Information;

    /// <summary>
    /// The package cannot be created until the problem is solved.
    /// </summary>
    public bool IsBlocking { get; init; }
}

/// <summary>
/// Question of a package which is being prepared.
/// </summary>
internal sealed class DraftQuestion(Question model)
{
    /// <summary>
    /// Package question.
    /// </summary>
    public Question Model { get; } = model;

    /// <summary>
    /// Number of the question in the source: in the folder or in the table.
    /// </summary>
    public int Number { get; init; }

    /// <summary>
    /// <see cref="Number" /> is a row of a table.
    /// </summary>
    public bool IsTableRow { get; init; }

    /// <summary>
    /// Round given by the source: its name or a key in <see cref="StructureSource.Rounds" />.
    /// </summary>
    public string? RoundKey { get; init; }

    /// <summary>
    /// Theme given by the source: its name or a key in <see cref="StructureSource.Themes" />.
    /// </summary>
    public string? ThemeKey { get; init; }

    /// <summary>
    /// The price has been set by the source and must not be calculated.
    /// </summary>
    public bool HasOwnPrice { get; init; }

    /// <summary>
    /// Media files of the question.
    /// </summary>
    public MediaGroup? Source { get; init; }

    /// <summary>
    /// Line of the list of answers which describes the question, or the line where its answer must be added. Zero if there is no list.
    /// </summary>
    public int AnswerLine { get; init; }

    /// <summary>
    /// The question has a right answer or does not need it.
    /// </summary>
    public bool HasAnswer => Model.Right.Exists(answer => answer.Length > 0) || !NeedsAnswer(Model);

    /// <summary>
    /// The question has an answer only, its content must be added later.
    /// </summary>
    public bool IsPlaceholder { get; init; }

    /// <summary>
    /// Problems of this question.
    /// </summary>
    public List<WizardProblem> Problems { get; } = [];

    /// <summary>
    /// Must the question have a right answer. Empty questions, minigames and secrets without a question do not need it.
    /// </summary>
    public static bool NeedsAnswer(Question question) =>
        question.Price != Question.InvalidPrice
        && question.TypeName != QuestionTypes.SecretNoQuestion
        && question.Parameters.GetValueOrDefault(QuestionParameterNames.AnswerType)?.SimpleValue != StepParameterValues.SetAnswerTypeType_ManagedByClient;
}

/// <summary>
/// Theme of a package which is being prepared.
/// </summary>
internal sealed class DraftTheme(Theme model)
{
    public Theme Model { get; } = model;

    public List<DraftQuestion> Questions { get; } = [];
}

/// <summary>
/// Round of a package which is being prepared.
/// </summary>
internal sealed class DraftRound(Round model)
{
    public Round Model { get; } = model;

    public List<DraftTheme> Themes { get; } = [];
}

/// <summary>
/// Package which is being prepared: structure, media files and problems. Does not depend on opened documents.
/// </summary>
internal sealed class PackageDraft
{
    public static PackageDraft Empty { get; } = new([], new DraftMedia([]), []);

    public IReadOnlyList<DraftRound> Rounds { get; }

    /// <summary>
    /// Files that are used by questions.
    /// </summary>
    public DraftMedia Media { get; }

    /// <summary>
    /// All problems including problems of questions.
    /// </summary>
    public IReadOnlyList<WizardProblem> Problems { get; }

    /// <summary>
    /// Description of the package given by the source.
    /// </summary>
    public Package? Info { get; init; }

    /// <summary>
    /// Number of files which are mentioned in the source but have not been found.
    /// </summary>
    public int MissingFileCount { get; init; }

    public IEnumerable<DraftTheme> Themes => Rounds.SelectMany(round => round.Themes);

    public IEnumerable<DraftQuestion> Questions => Themes.SelectMany(theme => theme.Questions);

    public PackageDraft(IReadOnlyList<DraftRound> rounds, DraftMedia media, IReadOnlyList<WizardProblem> problems)
    {
        Rounds = rounds;
        Media = media;
        Problems = problems;

        // Package models are filled here, so all other code works with the draft only
        foreach (var round in rounds)
        {
            foreach (var theme in round.Themes)
            {
                theme.Model.Questions.AddRange(theme.Questions.Select(question => question.Model));
                round.Model.Themes.Add(theme.Model);
            }
        }
    }
}
