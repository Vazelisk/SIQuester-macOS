using SIQuester.ViewModel;
using System.Text;
using System.Text.RegularExpressions;

namespace SIQuester.Mac.Tools.Replace;

/// <summary>
/// Defines what has to be found and how it has to be replaced.
/// </summary>
internal sealed record ReplaceOptions
{
    public string Query { get; init; } = "";

    public string Replacement { get; init; } = "";

    public bool MatchCase { get; init; }

    public bool WholeWords { get; init; }

    /// <summary>
    /// <see cref="Query" /> is a regular expression. <see cref="Replacement" /> can contain group references: $1, ${name}, $0.
    /// </summary>
    public bool IsRegex { get; init; }

    public PackageTextKinds Kinds { get; init; } = PackageTextKinds.All;
}

/// <summary>
/// Describes a found fragment.
/// </summary>
/// <param name="Text">Package text which contains the fragment.</param>
/// <param name="Source">Whole text at the moment of the search.</param>
/// <param name="Start">Start of the fragment.</param>
/// <param name="Length">Length of the fragment.</param>
/// <param name="Replacement">New value of the fragment.</param>
internal sealed record TextMatch(PackageText Text, string Source, int Start, int Length, string Replacement);

/// <summary>
/// Finds and replaces texts of the package.
/// </summary>
internal static class TextReplacer
{
    /// <summary>
    /// Limits the time of a single regular expression: a badly written one can work for hours.
    /// </summary>
    private static readonly TimeSpan RegexTimeout = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Creates an expression for the search.
    /// </summary>
    /// <exception cref="RegexParseException">The user has typed an invalid regular expression.</exception>
    public static Regex CreateRegex(ReplaceOptions options)
    {
        var pattern = options.IsRegex ? options.Query : Regex.Escape(options.Query);

        if (options.WholeWords)
        {
            pattern = $@"(?<!\w)(?:{pattern})(?!\w)";
        }

        var regexOptions = RegexOptions.CultureInvariant | (options.MatchCase ? RegexOptions.None : RegexOptions.IgnoreCase);
        return new Regex(pattern, regexOptions, RegexTimeout);
    }

    /// <summary>
    /// Copies texts of the document. The search itself works with the copy and can be performed in background.
    /// </summary>
    public static IReadOnlyList<(PackageText Text, string Value)> Capture(QDocument document, PackageTextKinds kinds) =>
        [.. PackageTexts.Enumerate(document.Package, kinds).Select(text => (text, text.Value))];

    /// <summary>
    /// Finds all fragments.
    /// </summary>
    /// <exception cref="RegexParseException">The user has typed an invalid regular expression.</exception>
    /// <exception cref="RegexMatchTimeoutException">The regular expression is too complex.</exception>
    public static IReadOnlyList<TextMatch> Find(
        IReadOnlyList<(PackageText Text, string Value)> texts,
        ReplaceOptions options,
        CancellationToken cancellationToken = default)
    {
        if (options.Query.Length == 0)
        {
            return [];
        }

        var regex = CreateRegex(options);
        var result = new List<TextMatch>();

        foreach (var (text, value) in texts)
        {
            cancellationToken.ThrowIfCancellationRequested();

            foreach (Match match in regex.Matches(value))
            {
                // Expressions like "a*" match between any two characters: such fragments cannot be shown
                if (match.Length > 0)
                {
                    result.Add(new TextMatch(text, value, match.Index, match.Length, options.IsRegex ? match.Result(options.Replacement) : options.Replacement));
                }
            }
        }

        return result;
    }

    /// <summary>
    /// Replaces found fragments. The whole operation is a single undo step.
    /// </summary>
    /// <returns>Number of replaced fragments. Fragments of texts which have been changed after the search are skipped.</returns>
    public static int Replace(QDocument document, IEnumerable<TextMatch> matches)
    {
        var count = 0;
        using var change = document.OperationsManager.BeginComplexChange();

        foreach (var group in matches.GroupBy(match => match.Text))
        {
            var fragments = group.OrderBy(match => match.Start).ToArray();
            var source = fragments[0].Source;

            if (group.Key.Value != source)
            {
                continue;
            }

            var result = new StringBuilder();
            var position = 0;

            foreach (var fragment in fragments)
            {
                result.Append(source, position, fragment.Start - position).Append(fragment.Replacement);
                position = fragment.Start + fragment.Length;
            }

            result.Append(source, position, source.Length - position);
            group.Key.Value = result.ToString();
            count += fragments.Length;
        }

        change.Commit();
        return count;
    }
}
