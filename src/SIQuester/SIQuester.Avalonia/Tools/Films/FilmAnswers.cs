using SIQuester.Mac.Tools.Bulk;
using SIQuester.Mac.Tools.Frames;
using System.Text.RegularExpressions;

namespace SIQuester.Mac.Tools.Films;

/// <summary>
/// Right answer offered to the user.
/// </summary>
/// <param name="Text">Answer.</param>
/// <param name="IsNew">The question does not have this answer yet.</param>
/// <param name="IsUseful">Will players answer in this way. Otherwise, the answer is only offered.</param>
internal sealed record FilmAnswer(string Text, bool IsNew, bool IsUseful = true);

/// <summary>
/// Makes right answers of film titles.
/// </summary>
/// <remarks>
/// Answers of the author are never lost and never change their order. The game shows the first answer, so only it can get a year: "Муха (1986)".
/// </remarks>
internal static partial class FilmAnswers
{
    /// <summary>
    /// Adds titles of the film to existing answers.
    /// </summary>
    /// <param name="current">Answers of the question.</param>
    /// <param name="film">Selected film.</param>
    /// <param name="hasYear">The first answer must contain the year of the film.</param>
    public static IReadOnlyList<FilmAnswer> Create(IReadOnlyList<string> current, Film film, bool hasYear)
    {
        var own = Split(current);
        var known = new HashSet<string>(own, StringComparer.CurrentCultureIgnoreCase);
        var result = new List<FilmAnswer>();
        var title = own.Count == 0 ? film.Title : GetTitle(own, film);
        var first = !hasYear ? title : own.Count > 0 && GetYear(own[0]) != null ? own[0] : film.Year is { } year ? $"{title} ({year})" : title;

        Add(first);

        if (first != title)
        {
            Add(title); // Players do not name the year
        }

        foreach (var answer in own.Skip(1).Where(answer => answer != title || first == title))
        {
            Add(answer);
        }

        // Players do not name the year, so a title written only with it is offered without it too
        var keys = result.Where(answer => GetYear(answer.Text) == null).Select(answer => FilmTitle.GetKey(answer.Text)).ToHashSet();

        foreach (var name in film.AllTitles.Where(name => keys.Add(FilmTitle.GetKey(name))))
        {
            Add(name, name == film.LocalTitle || name == film.OriginalTitle || name == film.EnglishTitle && !film.IsNative);
        }

        return result;

        void Add(string text, bool isUseful = true) => result.Add(new FilmAnswer(text, !known.Contains(text), isUseful));
    }

    /// <summary>
    /// Divides answers with two titles: "Рио / RIO". Empty answers and repeats are skipped.
    /// </summary>
    public static IReadOnlyList<string> Split(IEnumerable<string> answers) =>
        [.. new AnswerVariantsOperation(AnswerVariants.Separated).Expand([.. answers.Select(answer => answer.Trim()).Where(answer => answer.Length > 0)]).Distinct()];

    /// <summary>
    /// Gets a text to search for and the year which distinguishes films with the same title.
    /// </summary>
    public static (string Title, int? Year) GetQuery(IEnumerable<string> answers) =>
        Split(answers) is [var first, ..] ? (RemoveYear(first), GetYear(first)) : ("", null);

    private static string RemoveYear(string answer) => YearRegex().Replace(answer, "") is { Length: > 0 } title ? title : answer;

    private static int? GetYear(string answer) => YearRegex().Match(answer) is { Success: true, Index: > 0 } match ? int.Parse(match.Groups[1].Value) : null;

    /// <summary>
    /// Gets the first answer without the year. The author can type it in lower case: then it is written like in other answers or in the directory.
    /// </summary>
    private static string GetTitle(IReadOnlyList<string> answers, Film film)
    {
        var title = RemoveYear(answers[0]);
        var names = title.Any(char.IsUpper) ? answers.Skip(1) : answers.Skip(1).Concat(film.AllTitles);
        return names.FirstOrDefault(name => string.Equals(name, title, StringComparison.CurrentCultureIgnoreCase)) ?? title;
    }

    [GeneratedRegex(@"\s*\(((?:1[89]|20)\d\d)\)$")]
    private static partial Regex YearRegex();
}
