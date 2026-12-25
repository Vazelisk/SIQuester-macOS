using System.Globalization;

namespace SIQuester.Mac.Tools.Wizards;

/// <summary>
/// Calculates how questions and themes are distributed.
/// </summary>
internal static class QuestionDistribution
{
    private const int DefaultQuestionsPerTheme = 5;
    private const int MaxThemesPerRound = 6;

    /// <summary>
    /// Suggested numbers of questions in a theme from the most usual one.
    /// </summary>
    private static readonly int[] UsualQuestionCounts = [5, 4, 6, 3];

    /// <summary>
    /// Divides items into parts which are as equal as possible. Bigger parts go first: 22 themes in 4 rounds are 6, 6, 5, 5.
    /// </summary>
    public static int[] Split(int total, int partCount)
    {
        partCount = Math.Clamp(partCount, 1, Math.Max(1, total));
        return [.. Enumerable.Range(0, partCount).Select(index => total / partCount + (index < total % partCount ? 1 : 0))];
    }

    /// <summary>
    /// Adjusts sizes set by the user to the real number of items: the last size is repeated, extra parts are removed.
    /// </summary>
    public static int[] Fit(IReadOnlyList<int> sizes, int total)
    {
        var result = new List<int>();
        var rest = total;

        while (rest > 0)
        {
            var size = sizes.Count == 0 ? rest : Math.Clamp(sizes[Math.Min(result.Count, sizes.Count - 1)], 1, rest);
            result.Add(size);
            rest -= size;
        }

        return [.. result];
    }

    /// <summary>
    /// Reads sizes separated by commas, spaces or semicolons: "6, 6, 5, 5".
    /// </summary>
    /// <returns>Sizes or null if the text is empty or incorrect.</returns>
    public static int[]? TryParseSizes(string text)
    {
        var parts = text.Split([',', ';', ' ', '+', '/'], StringSplitOptions.RemoveEmptyEntries);
        var sizes = new int[parts.Length];

        for (var i = 0; i < parts.Length; i++)
        {
            if (!int.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out sizes[i]) || sizes[i] <= 0)
            {
                return null;
            }
        }

        return sizes.Length == 0 ? null : sizes;
    }

    public static string FormatSizes(IEnumerable<int> sizes) => string.Join(", ", sizes);

    /// <summary>
    /// Suggests a number of questions in a theme so that all themes are complete.
    /// </summary>
    public static int SuggestQuestionsPerTheme(int questionCount) =>
        questionCount is > 0 and < 8
            ? questionCount
            : UsualQuestionCounts.FirstOrDefault(count => questionCount % count == 0, DefaultQuestionsPerTheme);

    /// <summary>
    /// Suggests a number of rounds for themes.
    /// </summary>
    public static int SuggestRoundCount(int themeCount) => Math.Max(1, (themeCount + MaxThemesPerRound - 1) / MaxThemesPerRound);

    /// <summary>
    /// Shuffles items. The same seed always gives the same order.
    /// </summary>
    /// <remarks>
    /// The generator (SplitMix64) is implemented here because the order must not depend on the .NET version.
    /// </remarks>
    public static void Shuffle<T>(IList<T> items, int seed)
    {
        var state = unchecked((ulong)seed * 0xD1342543DE82EF95UL);

        for (var i = items.Count - 1; i > 0; i--)
        {
            var j = (int)(GetNext() % (ulong)(i + 1));
            (items[i], items[j]) = (items[j], items[i]);
        }

        ulong GetNext()
        {
            unchecked
            {
                state += 0x9E3779B97F4A7C15UL;
                var value = state;
                value = (value ^ (value >> 30)) * 0xBF58476D1CE4E5B9UL;
                value = (value ^ (value >> 27)) * 0x94D049BB133111EBUL;
                return value ^ (value >> 31);
            }
        }
    }
}
