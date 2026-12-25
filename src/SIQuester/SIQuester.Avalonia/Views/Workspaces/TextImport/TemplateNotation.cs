using SIQuester.Mac.Helpers;
using System.Text;
using System.Text.RegularExpressions;

namespace SIQuester.Mac.Views.Workspaces.TextImport;

/// <summary>
/// Element of a template.
/// </summary>
/// <param name="Start">Position in the template.</param>
/// <param name="Length">Length in the template.</param>
internal abstract record TemplateElement(int Start, int Length);

/// <summary>
/// Text which must be present in the source. Spaces, letter case and kinds of dashes are ignored.
/// </summary>
internal sealed record LiteralElement(string Text, int Start, int Length) : TemplateElement(Start, Length);

/// <summary>
/// One or several line breaks.
/// </summary>
internal sealed record LineElement(int Start, int Length) : TemplateElement(Start, Length);

/// <summary>
/// Text which goes to the package.
/// </summary>
internal sealed record ObjectElement(TextObject Object, int Start, int Length) : TemplateElement(Start, Length);

/// <summary>
/// Fragment which can be absent.
/// </summary>
/// <param name="Elements">Fragment content.</param>
/// <param name="IsRepeatable">Can the fragment be repeated. Neighbour fragments of this kind can also have any order.</param>
/// <param name="Start">Position in the template.</param>
/// <param name="Length">Length in the template.</param>
internal sealed record OptionalElement(IReadOnlyList<TemplateElement> Elements, bool IsRepeatable, int Start, int Length) : TemplateElement(Start, Length);

/// <summary>
/// Error in a template.
/// </summary>
internal sealed class TemplateFormatException(string message, int position) : FormatException(message)
{
    /// <summary>
    /// Position in the template.
    /// </summary>
    public int Position { get; } = position;
}

/// <summary>
/// Reads templates written as a usual text.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>{Ответ} is an object;</item>
/// <item>a line break means one or several line breaks;</item>
/// <item>[ … ] is an optional fragment;</item>
/// <item>\{ \} \[ \] \\ are the characters themselves;</item>
/// <item>everything else must be present in the source text.</item>
/// </list>
/// The original editor uses the SPARD language and a rich text editor, which is not available in Avalonia.
/// </remarks>
internal static partial class TemplateNotation
{
    private const string SpecialCharacters = "{}[]\\";

    /// <summary>
    /// Reads the template.
    /// </summary>
    /// <exception cref="TemplateFormatException">The template contains an error.</exception>
    public static IReadOnlyList<TemplateElement> Parse(string template, IReadOnlyCollection<TextObject> objects)
    {
        var position = 0;
        return ParseSequence(template, objects, ref position, null);
    }

    private static List<TemplateElement> ParseSequence(string template, IReadOnlyCollection<TextObject> objects, ref int position, int? bracket)
    {
        var elements = new List<TemplateElement>();
        var literal = new StringBuilder();
        var literalStart = position;

        void addLiteral(int end)
        {
            if (literal.Length > 0)
            {
                elements.Add(new LiteralElement(literal.ToString(), literalStart, end - literalStart));
                literal.Clear();
            }
        }

        while (position < template.Length)
        {
            var start = position;
            var character = template[position++];

            if (literal.Length == 0)
            {
                literalStart = start;
            }

            switch (character)
            {
                case '\\' when position < template.Length && SpecialCharacters.Contains(template[position]):
                    literal.Append(template[position++]);
                    break;

                case '\r' or '\n':
                    addLiteral(start);

                    if (character == '\r' && position < template.Length && template[position] == '\n')
                    {
                        position++;
                    }

                    elements.Add(new LineElement(start, position - start));
                    break;

                case '{':
                    addLiteral(start);
                    elements.Add(ParseObject(template, objects, start, ref position));
                    break;

                case '}':
                    throw new TemplateFormatException(Loc.T("Лишняя скобка }", "Unexpected bracket }"), start);

                case '[':
                    addLiteral(start);
                    var content = ParseSequence(template, objects, ref position, start);

                    if (content.Count > 0)
                    {
                        elements.Add(new OptionalElement(content, true, start, position - start));
                    }

                    break;

                case ']':
                    if (bracket == null)
                    {
                        throw new TemplateFormatException(Loc.T("Лишняя скобка ]", "Unexpected bracket ]"), start);
                    }

                    addLiteral(start);
                    return elements;

                default:
                    literal.Append(character);
                    break;
            }
        }

        if (bracket != null)
        {
            throw new TemplateFormatException(Loc.T("Не закрыта скобка [", "The bracket [ is not closed"), bracket.Value);
        }

        addLiteral(template.Length);
        return elements;
    }

    private static ObjectElement ParseObject(string template, IReadOnlyCollection<TextObject> objects, int start, ref int position)
    {
        var end = template.IndexOf('}', position);

        if (end == -1)
        {
            throw new TemplateFormatException(Loc.T("Не закрыта скобка {", "The bracket { is not closed"), start);
        }

        var name = template[position..end].Trim();
        position = end + 1;

        var item = objects.FirstOrDefault(item => item.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase))
            ?? throw new TemplateFormatException(
                $"{Loc.T("Неизвестный объект", "Unknown object")} {{{name}}}. {Loc.T("Здесь можно использовать", "Available objects")}: {string.Join(", ", objects.Select(item => item.Name))}",
                start);

        return new ObjectElement(item, start, position - start);
    }

    /// <summary>
    /// Writes elements as a template.
    /// </summary>
    public static string Format(IEnumerable<TemplateElement> elements) => string.Concat(elements.Select(element => element switch
    {
        LiteralElement literal => Escape(literal.Text),
        ObjectElement item => $"{{{item.Object.Name}}}",
        OptionalElement optional => $"[{Format(optional.Elements)}]",
        _ => "\n"
    }));

    /// <summary>
    /// Writes a text so that it does not contain special characters of templates.
    /// </summary>
    public static string Escape(string text) => string.Concat(text.Select(character => SpecialCharacters.Contains(character) ? $"\\{character}" : character.ToString()));

    /// <summary>
    /// Gets colours of objects. Works for templates with errors too: they are corrected with the colours shown.
    /// </summary>
    public static IReadOnlyList<TextHighlight> GetHighlights(string template, IReadOnlyCollection<TextObject> objects) =>
    [
        .. from match in ObjectPattern().Matches(template)
           let item = objects.FirstOrDefault(item => item.Name.Equals(match.Groups["name"].Value.Trim(), StringComparison.CurrentCultureIgnoreCase))
           where item != null
           select new TextHighlight(match.Index, match.Length, item.Color)
    ];

    [GeneratedRegex(@"(?<!\\)\{(?<name>[^{}\n]+)\}", RegexOptions.CultureInvariant)]
    private static partial Regex ObjectPattern();

    /// <summary>
    /// Gets all objects of the template including those in optional fragments.
    /// </summary>
    public static IEnumerable<ObjectElement> GetObjects(IEnumerable<TemplateElement> elements) => elements.SelectMany(element => element switch
    {
        ObjectElement item => [item],
        OptionalElement optional => GetObjects(optional.Elements),
        _ => Enumerable.Empty<ObjectElement>()
    });
}
