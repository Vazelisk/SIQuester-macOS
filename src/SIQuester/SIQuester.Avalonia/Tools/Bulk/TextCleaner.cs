using Notions;
using SIQuester.Mac.Tools.Replace;
using System.Text.RegularExpressions;

namespace SIQuester.Mac.Tools.Bulk;

/// <summary>
/// Defines corrections of texts.
/// </summary>
[Flags]
internal enum TextCorrections
{
    None = 0,

    /// <summary>
    /// Remove spaces around the text.
    /// </summary>
    Trim = 1,

    /// <summary>
    /// Leave one space between words.
    /// </summary>
    CollapseSpaces = 2,

    /// <summary>
    /// Remove the dot in the end.
    /// </summary>
    RemoveFinalDot = 4,

    /// <summary>
    /// Start the text with a capital letter.
    /// </summary>
    CapitalLetter = 8,

    /// <summary>
    /// Use typographic quotes, dashes and ellipsis.
    /// </summary>
    Typography = 16
}

/// <summary>
/// Corrects texts of the package.
/// </summary>
internal static partial class TextCleaner
{
    /// <summary>
    /// Abbreviations which must keep their dot. Initials and other single letters are recognized without the list.
    /// </summary>
    private static readonly HashSet<string> Abbreviations = new(StringComparer.OrdinalIgnoreCase)
    {
        "гг", "вв", "др", "пр", "им", "ул", "руб", "коп", "тыс", "стр", "сек", "мин", "изд", "ред", "англ", "лат", "греч", "фр", "нем",
        "etc", "jr", "sr", "inc", "ltd", "co", "vol", "no"
    };

    /// <summary>
    /// Applies corrections to the text.
    /// </summary>
    /// <param name="text">Text.</param>
    /// <param name="corrections">Corrections.</param>
    /// <param name="kind">Text kind. Names occupy a single line, so line breaks in them are replaced by spaces.</param>
    public static string Clean(string text, TextCorrections corrections, PackageTextKinds kind)
    {
        if (corrections.HasFlag(TextCorrections.Typography))
        {
            text = text.Wikify();
        }

        if (corrections.HasFlag(TextCorrections.CollapseSpaces))
        {
            text = kind == PackageTextKinds.Names
                ? AnySpacesRegex().Replace(text, " ")
                : LineEndRegex().Replace(SpacesRegex().Replace(text, " "), "\n");
        }

        if (corrections.HasFlag(TextCorrections.Trim))
        {
            text = text.Trim();
        }

        if (corrections.HasFlag(TextCorrections.RemoveFinalDot))
        {
            text = RemoveFinalDot(text);
        }

        if (corrections.HasFlag(TextCorrections.CapitalLetter) && !text.StartsWith('@')) // A nickname
        {
            text = text.GrowFirstLetter();
        }

        return text;
    }

    private static string RemoveFinalDot(string text)
    {
        var trimmed = text.TrimEnd();

        // Three dots are an ellipsis
        if (!trimmed.EndsWith('.') || trimmed.EndsWith("..", StringComparison.Ordinal))
        {
            return text;
        }

        var lastWord = LastWordRegex().Match(trimmed).Groups[1].Value;

        return lastWord.Length == 1 && char.IsLetter(lastWord[0]) || Abbreviations.Contains(lastWord) ? text : trimmed[..^1];
    }

    [GeneratedRegex(@"\s*[\r\n]\s*|\s{2,}")]
    private static partial Regex AnySpacesRegex();

    [GeneratedRegex(@"[^\S\r\n]{2,}")]
    private static partial Regex SpacesRegex();

    [GeneratedRegex(@"[^\S\r\n]+(?=\n)\n")]
    private static partial Regex LineEndRegex();

    [GeneratedRegex(@"(\w+)\.$")]
    private static partial Regex LastWordRegex();
}

/// <summary>
/// Corrects names, texts and answers of selected items.
/// </summary>
internal sealed record TextCleanupOperation(TextCorrections Corrections, PackageTextKinds Kinds) : BulkOperation
{
    public override BulkStage Stage => BulkStage.TextCleanup;

    public override void Apply(BulkSelection selection, BulkNotes notes)
    {
        foreach (var text in selection.Items.SelectMany(item => PackageTexts.EnumerateOwn(item, Kinds)))
        {
            text.Value = TextCleaner.Clean(text.Value, Corrections, text.Kind);
        }
    }
}
