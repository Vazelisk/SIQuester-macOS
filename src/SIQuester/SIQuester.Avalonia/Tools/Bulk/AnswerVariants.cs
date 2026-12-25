using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tools.Replace;
using SIQuester.ViewModel;
using System.Text.RegularExpressions;

namespace SIQuester.Mac.Tools.Bulk;

/// <summary>
/// Kinds of answers which can be made of an existing one.
/// </summary>
[Flags]
internal enum AnswerVariants
{
    None = 0,

    /// <summary>
    /// Two titles are written in one answer: "Рио / RIO".
    /// </summary>
    Separated = 1,

    /// <summary>
    /// The year distinguishes films with the same title: "Муха (1986)". Players do not name it.
    /// </summary>
    WithoutYear = 2,

    /// <summary>
    /// "Терминатор: Генезис".
    /// </summary>
    WithoutSubtitle = 4,

    /// <summary>
    /// "Самолёты".
    /// </summary>
    WithoutYo = 8
}

/// <summary>
/// Adds right answers which players give instead of the full one. The first answer stays the first: the game shows it.
/// </summary>
internal sealed partial record AnswerVariantsOperation(AnswerVariants Variants) : BulkOperation
{
    private const string TitleSeparator = " / ";

    /// <summary>
    /// Ways to make a new answer. A text without the required part is returned as is.
    /// </summary>
    private static readonly (AnswerVariants Variant, Func<string, string> Create)[] Rules =
    [
        (AnswerVariants.WithoutYear, answer => Year().Replace(answer, "").TrimEnd()),
        (AnswerVariants.WithoutSubtitle, RemoveSubtitle),
        (AnswerVariants.WithoutYo, answer => answer.Replace('ё', 'е').Replace('Ё', 'Е'))
    ];

    public override BulkStage Stage => BulkStage.AnswerVariants;

    public override void Apply(BulkSelection selection, BulkNotes notes)
    {
        foreach (var question in GetFilledQuestions(selection, notes))
        {
            if (!PackageTexts.HasTextAnswers(question.Parameters.AnswerType))
            {
                notes.Skip(question, Loc.T("Вопросы без текстовых ответов пропущены", "Questions without text answers are skipped"));
                continue;
            }

            Write(question.Right, Expand([.. question.Right]));
        }
    }

    /// <summary>
    /// Replaces answers. Those which stay are not touched, so the undo history contains only real changes.
    /// </summary>
    public static void Write(AnswersViewModel target, IReadOnlyList<string> answers)
    {
        for (var i = 0; i < answers.Count; i++)
        {
            if (i == target.Count)
            {
                target.Add(answers[i]);
            }
            else if (target[i] != answers[i])
            {
                if (answers.Contains(target[i]))
                {
                    target.Insert(i, answers[i]);
                }
                else
                {
                    target[i] = answers[i]; // The first of two titles
                }
            }
        }

        while (target.Count > answers.Count)
        {
            target.RemoveAt(answers.Count);
        }
    }

    /// <summary>
    /// Adds new variants after every answer. Repeats are not added.
    /// </summary>
    internal IReadOnlyList<string> Expand(IReadOnlyList<string> answers)
    {
        var known = new HashSet<string>(StringComparer.CurrentCultureIgnoreCase);
        var source = Separate(answers, known);
        var result = new List<string>();

        foreach (var answer in source)
        {
            result.Add(answer);
            var variants = new List<string> { answer.Trim() };

            // Every rule is applied to results of previous ones: a title without the year can have a subtitle too
            foreach (var (_, create) in Rules.Where(rule => Variants.HasFlag(rule.Variant)))
            {
                variants.AddRange(variants.ConvertAll(variant => create(variant)));
            }

            result.AddRange(variants.Where(variant => variant.Length > 0 && known.Add(variant)));
        }

        return result;
    }

    /// <summary>
    /// Divides answers which consist of two titles. If one of the titles is written separately too, it stays only in the first place.
    /// </summary>
    /// <param name="answers">Answers of the question.</param>
    /// <param name="known">Gets all answers without repeats.</param>
    private List<string> Separate(IReadOnlyList<string> answers, HashSet<string> known)
    {
        var spellings = answers.Where(answer => GetTitles(answer).Length < 2).Select(answer => answer.Trim()).ToLookup(answer => answer, StringComparer.CurrentCultureIgnoreCase);
        var titles = new HashSet<string>(StringComparer.CurrentCultureIgnoreCase);
        var result = new List<string>();

        foreach (var answer in answers)
        {
            if (GetTitles(answer) is { Length: > 1 } parts)
            {
                foreach (var title in parts.Where(known.Add))
                {
                    titles.Add(title);
                    result.Add(spellings[title].FirstOrDefault() ?? title);
                }
            }
            else if (known.Add(answer.Trim()) || !titles.Contains(answer.Trim()))
            {
                result.Add(answer); // Repeats written by the author are not touched
            }
        }

        return result;
    }

    private string[] GetTitles(string answer) =>
        Variants.HasFlag(AnswerVariants.Separated) ? answer.Split(TitleSeparator, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries) : [answer];

    /// <summary>
    /// Leaves the main title. It must contain a letter: "2001: A Space Odyssey" is never called just "2001".
    /// </summary>
    private static string RemoveSubtitle(string answer) =>
        Subtitle().Match(answer) is { Success: true } match && answer[..match.Index].Any(char.IsLetter) ? answer[..match.Index] : answer;

    [GeneratedRegex(@"[(\[](1[89]|20)\d\d[)\]]$")]
    private static partial Regex Year();

    [GeneratedRegex(@"(:|\s[—–-])\s")]
    private static partial Regex Subtitle();
}
