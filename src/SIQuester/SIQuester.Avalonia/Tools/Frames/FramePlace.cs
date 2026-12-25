using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Tools.Wizards;
using SIQuester.Mac.Views.Editors;
using SIQuester.Mac.Views.Tree;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Tools.Frames;

/// <summary>
/// Place in the package where frames of a film are added.
/// </summary>
/// <param name="Theme">Theme of the question. Null if a new theme must be created.</param>
/// <param name="Question">Question which gets the frames. Null if a new question must be created.</param>
/// <param name="NewTheme">Number of the new theme among all new themes.</param>
internal sealed record FramePlace(ThemeViewModel? Theme, QuestionViewModel? Question = null, int NewTheme = 0);

/// <summary>
/// Finds places for questions in an existing package.
/// </summary>
internal static class FramePlaces
{
    /// <summary>
    /// Number of questions in a theme when the package does not suggest another one.
    /// </summary>
    private const int DefaultQuestionsPerTheme = 5;

    /// <summary>
    /// The question has been created in advance and waits for a content.
    /// </summary>
    public static bool IsBlank(QuestionViewModel question) =>
        question.Model.Price != Question.InvalidPrice
        && question.Right.All(string.IsNullOrWhiteSpace)
        && NodeCommands.GetBody(question) is { } body
        && body.All(ContentOperations.IsBlank);

    /// <summary>
    /// The question has an answer but no pictures, for example its answer has been taken from a list.
    /// </summary>
    private static bool IsWaitingForPictures(QuestionViewModel question) =>
        question.Model.Price != Question.InvalidPrice
        && !question.Right.All(string.IsNullOrWhiteSpace)
        && NodeCommands.GetBody(question) is { } body
        && body.All(item => item.Model.Type == ContentTypes.Text);

    /// <summary>
    /// Gets themes of all rounds except the final one: it has one question in every theme.
    /// </summary>
    private static ThemeViewModel[] GetThemes(PackageViewModel package) =>
        [.. package.Rounds.Where(round => round.Model.Type != RoundTypes.Final).SelectMany(round => round.Themes)];

    /// <summary>
    /// Gets the usual number of questions in a theme of the package.
    /// </summary>
    public static int GetUsualQuestionCount(PackageViewModel package) => GetThemes(package)
        .Select(theme => theme.Questions.Count)
        .Where(count => count > 1)
        .GroupBy(count => count)
        .OrderByDescending(group => group.Count())
        .ThenByDescending(group => group.Key)
        .Select(group => group.Key)
        .FirstOrDefault(DefaultQuestionsPerTheme);

    /// <summary>
    /// Finds the first theme which has a blank question.
    /// </summary>
    public static ThemeViewModel? FindBlankTheme(PackageViewModel package) => Array.Find(GetThemes(package), theme => theme.Questions.Any(IsBlank));

    /// <summary>
    /// Selects places one after another: blank questions are filled at first, then new questions are added.
    /// When the theme is full, the next one is used. After the last theme new themes are created.
    /// </summary>
    /// <param name="package">Package.</param>
    /// <param name="start">The first theme.</param>
    /// <param name="questionsPerTheme">Maximum number of questions in a theme. Zero means no limit.</param>
    /// <param name="count">Number of places.</param>
    public static IReadOnlyList<FramePlace> Select(PackageViewModel package, ThemeViewModel start, int questionsPerTheme, int count)
    {
        var result = new List<FramePlace>();
        var themes = GetThemes(package);
        var index = Array.IndexOf(themes, start);

        // Other themes of the final round are not filled automatically
        var hasLimit = questionsPerTheme > 0 && index >= 0;

        foreach (var theme in hasLimit ? themes[index..] : [start])
        {
            var blank = theme.Questions.Where(IsBlank).Select(question => new FramePlace(theme, question));
            var added = Enumerable.Repeat(new FramePlace(theme), hasLimit ? Math.Max(0, questionsPerTheme - theme.Questions.Count) : count);

            result.AddRange(blank.Concat(added).Take(count - result.Count));

            if (result.Count == count)
            {
                return result;
            }
        }

        var restCount = count - result.Count;
        return [.. result, .. Enumerable.Range(0, restCount).Select(rest => new FramePlace(null, null, rest / questionsPerTheme))];
    }

    /// <summary>
    /// Finds a question whose answer is the title of the film for every film.
    /// </summary>
    /// <param name="package">Package.</param>
    /// <param name="films">Titles of films.</param>
    /// <returns>Places or null for films without a question.</returns>
    public static IReadOnlyList<FramePlace?> Match(PackageViewModel package, IReadOnlyList<IReadOnlyList<string>> films)
    {
        var questions = package.Rounds.SelectMany(round => round.Themes).SelectMany(theme => theme.Questions).Where(IsWaitingForPictures).ToArray();

        return
        [
            .. FilmTitle.Match(films, [.. questions.Select(question => question.Right.ToArray())])
                .Select(index => index < 0 ? null : new FramePlace(questions[index].OwnerTheme, questions[index]))
        ];
    }

    /// <summary>
    /// Continues numbering of rounds and themes of the package.
    /// </summary>
    public static StructureOptions AdjustNumbers(StructureOptions options, PackageViewModel package, RoundViewModel? round, DraftPlacement placement) => placement == DraftPlacement.Replace
        ? options
        : options with
        {
            FirstRoundNumber = (round == null ? DraftInstaller.GetNewRoundIndex(package) : package.Rounds.IndexOf(round)) + 1,
            FirstThemeNumber = package.Rounds.Sum(item => item.Themes.Count) + 1,
        };
}
