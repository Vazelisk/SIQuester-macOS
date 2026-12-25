using System.Globalization;
using System.Text.RegularExpressions;

namespace SIQuester.Mac.Tools.Wizards;

/// <summary>
/// Removes numbers of list items: "1. Титаник", "02 - Аватар", "3) Она". An item can be empty: "4."
/// </summary>
internal static partial class OrdinalPrefix
{
    /// <summary>
    /// Part of lines that must be numbered.
    /// </summary>
    private const double RequiredPart = 0.8;

    [GeneratedRegex(@"^\s*(?:№\s*)?(?<number>\d{1,4})(?:\s*[.):_\-–—]+\s*(?<text>.*)|\s+(?<text>\S.*))$", RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex Pattern { get; }

    /// <summary>
    /// Divides lines into numbers and texts if the lines are really numbered.
    /// </summary>
    /// <remarks>
    /// The whole list is checked, so titles that start with a number ("12 обезьян", "300 спартанцев", "2001: A Space Odyssey") are kept.
    /// </remarks>
    /// <returns>Numbers and texts, or null when the list is not numbered.</returns>
    public static IReadOnlyList<(int? Number, string Text)>? TrySplit(IReadOnlyList<string> lines)
    {
        var result = lines
            .Select(line =>
            {
                var match = Pattern.Match(line);

                return match.Success
                    ? ((int?)int.Parse(match.Groups["number"].Value, CultureInfo.InvariantCulture), match.Groups["text"].Value.Trim())
                    : (null, line);
            })
            .ToArray();

        var numbers = result.Select(line => line.Item1).OfType<int>().ToArray();
        var filledCount = lines.Count(line => line.Trim().Length > 0);

        var isNumbered = numbers.Length >= 2
            && numbers.Length >= filledCount * RequiredPart
            && numbers.Distinct().Count() == numbers.Length
            && numbers.Min() <= 1
            && numbers.Max() <= numbers.Length * 2 + 5;

        return isNumbered ? result : null;
    }
}
