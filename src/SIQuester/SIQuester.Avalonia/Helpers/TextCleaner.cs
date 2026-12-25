using System.Text.RegularExpressions;

namespace SIQuester.Mac.Helpers;

/// <summary>
/// Makes texts copied from different programs similar.
/// </summary>
internal static partial class TextCleaner
{
    /// <summary>
    /// Line breaks of all systems and word processors.
    /// </summary>
    [GeneratedRegex(@"\r\n|[\r\v\f\u0085\u2028\u2029]")]
    private static partial Regex LineBreakPattern { get; }

    /// <summary>
    /// Invisible characters of web pages and word processors.
    /// </summary>
    [GeneratedRegex(@"[\uFEFF\u200B\u2060\u00AD]")]
    private static partial Regex InvisiblePattern { get; }

    /// <summary>
    /// Replaces all line breaks with "\n" and removes invisible characters.
    /// </summary>
    public static string Clean(string text) => InvisiblePattern.Replace(LineBreakPattern.Replace(text, "\n"), "");
}
