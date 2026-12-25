using System.Text;

namespace SIQuester.Mac.Tools.Wizards.Table;

/// <summary>
/// Divides a cell into texts and tags in double square brackets.
/// </summary>
/// <remarks>
/// A backslash removes the special meaning of the next characters: "\[[" in a text, "\|" and "\]" inside a tag.
/// </remarks>
internal static class CellMarkup
{
    private const string TagStart = "[[";
    private const string TagEnd = "]]";
    private const string EscapedTagStart = "\\[[";
    private const char PartSeparator = '|';
    private const char Bracket = ']';
    private const char Escape = '\\';

    /// <summary>
    /// Tag and the text after it.
    /// </summary>
    /// <param name="Tag">Parts of the tag. Null for the text which stands before the first tag.</param>
    /// <param name="Text">Text up to the next tag.</param>
    public readonly record struct Segment(IReadOnlyList<string>? Tag, string Text);

    /// <summary>
    /// Does the cell contain tags.
    /// </summary>
    public static bool HasTags(string text) => text.Contains(TagStart) && Split(text).Count > 1;

    /// <summary>
    /// Divides the cell. The first segment always has no tag.
    /// </summary>
    public static List<Segment> Split(string text)
    {
        var result = new List<Segment>();
        var content = new StringBuilder();
        IReadOnlyList<string>? tag = null;
        var position = 0;

        while (position < text.Length)
        {
            if (IsAt(text, position, EscapedTagStart))
            {
                content.Append(TagStart);
                position += EscapedTagStart.Length;
            }
            else if (IsAt(text, position, TagStart) && TryReadTag(text, position) is { } next)
            {
                result.Add(new Segment(tag, content.ToString()));
                content.Clear();
                (tag, position) = next;
            }
            else
            {
                content.Append(text[position++]);
            }
        }

        result.Add(new Segment(tag, content.ToString()));
        return result;
    }

    private static (List<string> Parts, int End)? TryReadTag(string text, int start)
    {
        var parts = new List<string>();
        var part = new StringBuilder();

        for (var i = start + TagStart.Length; i < text.Length; i++)
        {
            if (text[i] == Escape && i + 1 < text.Length && text[i + 1] is PartSeparator or Bracket)
            {
                part.Append(text[++i]);
            }
            else if (text[i] == PartSeparator)
            {
                parts.Add(part.ToString());
                part.Clear();
            }
            else if (IsAt(text, i, TagEnd) && !IsAt(text, i + 1, TagEnd)) // In "[[photo [1]]]" the tag is finished by the last brackets
            {
                parts.Add(part.ToString());
                return (parts, i + TagEnd.Length);
            }
            else
            {
                part.Append(text[i]);
            }
        }

        return null;
    }

    private static bool IsAt(string text, int position, string value) => string.CompareOrdinal(text, position, value, 0, value.Length) == 0;

    /// <summary>
    /// Writes a text so that <see cref="Split" /> does not find tags in it.
    /// </summary>
    public static string EscapeText(string text) => text.Replace(TagStart, EscapedTagStart);

    /// <summary>
    /// Creates a tag.
    /// </summary>
    public static string CreateTag(params IEnumerable<string> parts) => $"{TagStart}{string.Join(PartSeparator, parts.Select(EscapePart))}{TagEnd}";

    private static string EscapePart(string part)
    {
        var result = part.Replace($"{PartSeparator}", $"{Escape}{PartSeparator}");
        return result.Contains(TagEnd) || result.EndsWith(Bracket) ? result.Replace($"{Bracket}", $"{Escape}{Bracket}") : result;
    }
}
