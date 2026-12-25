using System.Text.RegularExpressions;

namespace SIQuester.Mac.Views.Workspaces.TextImport;

/// <summary>
/// Part of the source text: a header, a question or an answer.
/// </summary>
/// <param name="Group">Index of the group. Zero is the header of the text.</param>
/// <param name="Index">Index inside the group.</param>
/// <param name="Price">Number which the fragment begins with.</param>
/// <param name="Text">Fragment text.</param>
internal sealed record TextFragment(int Group, int Index, int Price, string Text);

/// <summary>
/// Number which breaks the order of prices.
/// </summary>
/// <param name="Position">Position of the number in the text.</param>
/// <param name="Length">Number length.</param>
/// <param name="Found">Number value.</param>
/// <param name="Expected">Value expected instead of it. Null when a new theme should begin here.</param>
internal sealed record NumberingProblem(int Position, int Length, int Found, int? Expected);

/// <summary>
/// Decision of the user about a number at the beginning of a line.
/// </summary>
internal enum NumberDecision
{
    /// <summary>
    /// The number is a question price even though it breaks the order.
    /// </summary>
    Price,

    /// <summary>
    /// The number is a part of a text.
    /// </summary>
    Text
}

/// <summary>
/// Text divided into fragments, or the first problem met.
/// </summary>
internal sealed record SplitResult
{
    /// <summary>
    /// The first group contains the header of the text, other groups are series of questions.
    /// </summary>
    public IReadOnlyList<IReadOnlyList<TextFragment>> Groups { get; init; } = [];

    public NumberingProblem? Problem { get; init; }

    /// <summary>
    /// Questions are numbered 1, 2, 3 instead of having prices.
    /// </summary>
    public bool IsOrdinal { get; init; }

    public bool HasQuestions => Groups.Count > 1;
}

/// <summary>
/// Divides a text into themes and questions by prices at the beginning of lines.
/// </summary>
/// <remarks>
/// As in the original editor, a theme is a series of prices n, 2n, 3n… Unlike the original, themes can be shorter than three questions,
/// numbers inside texts ("1980 год") are recognized by their look, and a problem is reported exactly where it is.
/// </remarks>
internal static partial class TextSplitter
{
    /// <summary>
    /// Number of following numbers checked to understand if the series goes on.
    /// </summary>
    private const int LookAhead = 3;

    private const int PriceUnit = 10;

    private sealed record Number(int LineStart, int Position, int Length, int Value, string Style);

    /// <summary>
    /// Divides the text.
    /// </summary>
    /// <param name="text">Text with "\n" line breaks.</param>
    /// <param name="decisions">Decisions of the user by positions of numbers.</param>
    public static SplitResult Split(string text, IReadOnlyDictionary<int, NumberDecision> decisions)
    {
        var numbers = FindNumbers(text).Where(number => !decisions.TryGetValue(number.Position, out var decision) || decision != NumberDecision.Text).ToArray();
        var prices = numbers.Where(number => number.Value % PriceUnit == 0).ToArray();

        if (HasSeries(prices) || prices.Any(number => decisions.ContainsKey(number.Position)))
        {
            return Split(text, prices, decisions, false);
        }

        return HasSeries([.. numbers.Where(number => number.Value <= LookAhead)])
            ? Split(text, numbers, decisions, true)
            : new SplitResult { Groups = [[new TextFragment(0, 0, 0, text)]] };
    }

    private static SplitResult Split(string text, Number[] numbers, IReadOnlyDictionary<int, NumberDecision> decisions, bool isOrdinal)
    {
        var style = GetMainStyle(numbers);
        var groups = new List<List<Number>>();
        var step = 0;

        for (var i = 0; i < numbers.Length; i++)
        {
            var number = numbers[i];
            var last = groups.Count > 0 ? groups[^1][^1].Value : 0;
            var expected = last + step;

            if (decisions.ContainsKey(number.Position))
            {
                if (groups.Count > 0 && number.Value > last)
                {
                    groups[^1].Add(number);
                }
                else
                {
                    groups.Add([number]);
                    step = number.Value;
                }

                continue;
            }

            var isForeign = number.Style != style;

            if (groups.Count > 0 && number.Value == expected)
            {
                // "20 человек" inside a question must not replace the next question "20."
                if (!isForeign || !Next(numbers, i).Any(next => next.Value == expected && next.Style == style))
                {
                    groups[^1].Add(number);
                }

                continue;
            }

            if ((!isOrdinal || number.Value == 1) && StartsSeries(numbers, i))
            {
                groups.Add([number]);
                step = number.Value;
                continue;
            }

            if (!isForeign)
            {
                return new SplitResult
                {
                    Problem = new NumberingProblem(number.Position, number.Length, number.Value, groups.Count > 0 ? expected : null),
                    IsOrdinal = isOrdinal,
                };
            }
        }

        return new SplitResult { Groups = CreateFragments(text, groups), IsOrdinal = isOrdinal };
    }

    private static List<IReadOnlyList<TextFragment>> CreateFragments(string text, List<List<Number>> groups)
    {
        var starts = groups.SelectMany(group => group).Select(number => number.LineStart).Append(text.Length).ToArray();
        var result = new List<IReadOnlyList<TextFragment>> { new[] { new TextFragment(0, 0, 0, text[..starts[0]]) } };
        var index = 0;

        for (var i = 0; i < groups.Count; i++)
        {
            var fragments = new List<TextFragment>();

            for (var j = 0; j < groups[i].Count; j++, index++)
            {
                fragments.Add(new TextFragment(i + 1, j, groups[i][j].Value, text[starts[index]..starts[index + 1]]));
            }

            result.Add(fragments);
        }

        return result;
    }

    private static IEnumerable<Number> Next(Number[] numbers, int index) => numbers.Skip(index + 1).Take(LookAhead);

    /// <summary>
    /// Is the number followed by the doubled one. Numbers written in another way can be between them.
    /// </summary>
    private static bool StartsSeries(Number[] numbers, int index)
    {
        var (value, style) = (numbers[index].Value, numbers[index].Style);
        var next = Next(numbers, index).ToArray();

        return next.Length > 0 && (next[0].Value == 2 * value || next.FirstOrDefault(number => number.Style == style)?.Value == 2 * value);
    }

    private static bool HasSeries(Number[] numbers) => Enumerable.Range(0, numbers.Length).Any(index => StartsSeries(numbers, index));

    /// <summary>
    /// Finds how numbers of questions are usually written: "10.", "10)", "10" on a separate line etc.
    /// </summary>
    private static string GetMainStyle(Number[] numbers) => Enumerable.Range(0, numbers.Length)
        .Where(index => StartsSeries(numbers, index))
        .SelectMany(index => Next(numbers, index).Where(next => next.Value == 2 * numbers[index].Value).Take(1).Prepend(numbers[index]))
        .GroupBy(number => number.Style)
        .OrderByDescending(group => group.Count())
        .Select(group => group.Key)
        .FirstOrDefault("");

    private static IEnumerable<Number> FindNumbers(string text)
    {
        foreach (Match match in NumberPattern().Matches(text))
        {
            var position = match.Index;

            while (!char.IsAsciiDigit(text[position]))
            {
                position++;
            }

            var end = match.Index + match.Length;

            if (int.TryParse(text.AsSpan(position, end - position), out var value) && value > 0)
            {
                // The line break before the number belongs to the question
                var lineStart = match.Index > 0 ? match.Index - 1 : 0;
                yield return new Number(lineStart, position, end - position, value, GetStyle(text, end));
            }
        }
    }

    private static string GetStyle(string text, int position)
    {
        while (position < text.Length && text[position] != '\n' && char.IsWhiteSpace(text[position]))
        {
            position++;
        }

        if (position == text.Length || text[position] == '\n')
        {
            return "\n";
        }

        return text[position] switch
        {
            '.' or ')' or ':' or ';' => text[position].ToString(),
            '-' or '–' or '—' => "-",
            _ when PointsPattern().IsMatch(text.AsSpan(position)) => "points",
            _ => ""
        };
    }

    [GeneratedRegex(@"^[^\S\n]*[0-9]{1,6}(?![0-9])", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex NumberPattern();

    /// <summary>
    /// "10 баллов" is a usual form of a price.
    /// </summary>
    [GeneratedRegex(@"^(?:балл|очк|point)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PointsPattern();
}
