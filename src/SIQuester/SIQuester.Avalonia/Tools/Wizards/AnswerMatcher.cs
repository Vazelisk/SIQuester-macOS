using SIQuester.Mac.Tools.Frames;

namespace SIQuester.Mac.Tools.Wizards;

/// <summary>
/// Defines how answers are assigned to questions.
/// </summary>
internal enum AnswerMatching
{
    /// <summary>
    /// By titles or by numbers if names of files contain them, otherwise by order.
    /// </summary>
    Auto,

    /// <summary>
    /// The first answer belongs to the first question and so on.
    /// </summary>
    ByOrder,

    /// <summary>
    /// The answer in the line 5 (or with the number 5) belongs to the files with the number 5.
    /// </summary>
    ByNumber,

    /// <summary>
    /// The answer "Рио / RIO" belongs to the files "Рио_1", "Рио_2" or to the folder "Рио".
    /// </summary>
    ByTitle,
}

/// <summary>
/// Files and an answer of one question.
/// </summary>
/// <param name="Number">Number of the question.</param>
/// <param name="Group">Files. Null if there are no files for the answer.</param>
/// <param name="Answer">Answer. Null if there is no answer for files.</param>
internal sealed record MatchedQuestion(int Number, MediaGroup? Group, AnswerLine? Answer);

/// <summary>
/// Assigns answers to groups of files.
/// </summary>
internal static class AnswerMatcher
{
    /// <summary>
    /// Assigns answers to questions.
    /// </summary>
    /// <returns>Questions and the way that has been used.</returns>
    public static (IReadOnlyList<MatchedQuestion> Questions, AnswerMatching Matching) Match(
        IReadOnlyList<MediaGroup> groups,
        IReadOnlyList<AnswerLine> answers,
        AnswerMatching matching = AnswerMatching.Auto)
    {
        // Titles are more reliable: a list can have another order than files
        if (answers.Count > 0 && matching is AnswerMatching.Auto or AnswerMatching.ByTitle && TryMatchByTitle(groups, answers) is { } questions)
        {
            return (questions, AnswerMatching.ByTitle);
        }

        if (answers.Count > 0 && matching is AnswerMatching.Auto or AnswerMatching.ByNumber && TryMatchByNumber(groups, answers, matching == AnswerMatching.ByNumber) is { } result)
        {
            return (result, AnswerMatching.ByNumber);
        }

        return (
            [
                .. Enumerable.Range(0, Math.Max(groups.Count, answers.Count)).Select(index => new MatchedQuestion(
                    index + 1,
                    index < groups.Count ? groups[index] : null,
                    index < answers.Count ? answers[index] : null))
            ],
            AnswerMatching.ByOrder);
    }

    /// <summary>
    /// Finds answers which are equal to names of files or folders. Questions get the order of the list.
    /// </summary>
    /// <returns>Questions or null if names are not titles.</returns>
    private static List<MatchedQuestion>? TryMatchByTitle(IReadOnlyList<MediaGroup> groups, IReadOnlyList<AnswerLine> answers)
    {
        IReadOnlyList<string>[] titles = [.. MediaPackagePlanner.GetAnswersFromNames(groups).Select(name => (IReadOnlyList<string>)[.. name.Answers.SelectMany(title => FilmTitle.Parse($"{title}.jpg"))])];
        var keys = answers.SelectMany(answer => answer.Answers).Select(FilmTitle.GetKey).ToHashSet();

        // Numbers can coincide by accident
        if (titles.Count(names => names.Any(name => name.Any(char.IsLetter) && keys.Contains(FilmTitle.GetKey(name)))) * 2 <= groups.Count)
        {
            return null;
        }

        var indexes = FilmTitle.Match(titles, [.. answers.Select(answer => answer.Answers)]);
        var groupsByAnswer = indexes.Index().Where(item => item.Item >= 0).ToDictionary(item => item.Item, item => groups[item.Index]);

        return
        [
            .. answers.Select((answer, index) => new MatchedQuestion(index + 1, groupsByAnswer.GetValueOrDefault(index), answer)),
            .. groups.Where((_, index) => indexes[index] < 0).Select((group, index) => new MatchedQuestion(answers.Count + index + 1, group, null))
        ];
    }

    private static List<MatchedQuestion>? TryMatchByNumber(IReadOnlyList<MediaGroup> groups, IReadOnlyList<AnswerLine> answers, bool isForced)
    {
        // Lines without numbers are numbered by their order
        var hasNumbers = answers.All(answer => answer.Number.HasValue) && answers.Select(answer => answer.Number).Distinct().Count() == answers.Count;

        var answersByNumber = answers
            .Select((answer, index) => (Number: hasNumbers ? answer.Number!.Value : index + 1, Answer: answer))
            .ToDictionary(item => item.Number, item => item.Answer);

        var numbers = groups.Select(group => group.Number).ToArray();

        if (numbers.Contains(null) || numbers.Distinct().Count() != numbers.Length)
        {
            return null; // Several questions have the same number: files are divided into themes
        }

        if (!isForced && !numbers.All(number => answersByNumber.ContainsKey(number!.Value)))
        {
            return null;
        }

        var groupsByNumber = groups.ToDictionary(group => group.Number!.Value);

        return
        [
            .. groupsByNumber.Keys
                .Union(answersByNumber.Keys)
                .Order()
                .Select(number => new MatchedQuestion(number, groupsByNumber.GetValueOrDefault(number), answersByNumber.GetValueOrDefault(number)))
        ];
    }
}
