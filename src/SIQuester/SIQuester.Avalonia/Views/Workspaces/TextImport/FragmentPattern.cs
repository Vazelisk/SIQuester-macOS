using System.Text;
using System.Text.RegularExpressions;

namespace SIQuester.Mac.Views.Workspaces.TextImport;

/// <summary>
/// Object found in a fragment.
/// </summary>
/// <param name="Object">Object.</param>
/// <param name="Start">Position in the fragment.</param>
/// <param name="Length">Length in the fragment.</param>
/// <param name="Value">Text of the object.</param>
internal sealed record FoundObject(TextObject Object, int Start, int Length, string Value);

/// <summary>
/// Result of comparing a fragment with templates.
/// </summary>
internal sealed record FragmentMatch
{
    public bool IsSuccess { get; init; }

    /// <summary>
    /// The higher the value, the fewer assumptions were made during the reading.
    /// </summary>
    public int Confidence { get; init; }

    /// <summary>
    /// Found objects in the order of their positions.
    /// </summary>
    public IReadOnlyList<FoundObject> Objects { get; init; } = [];

    /// <summary>
    /// Position where the reading has stopped.
    /// </summary>
    public int Position { get; init; }

    /// <summary>
    /// Part of the template that has not been used. The first element is the one that has not been found.
    /// It is empty when all elements are found but some text remains.
    /// </summary>
    public IReadOnlyList<TemplateElement> Unused { get; init; } = [];

    /// <summary>
    /// Names of the next theme and round found at the end of a fragment which has not been read.
    /// They are used when the fragment is skipped.
    /// </summary>
    public FragmentMatch? Names { get; init; }

    /// <summary>
    /// Gets the first value of the object.
    /// </summary>
    public string? Get(TextObject item) => Objects.FirstOrDefault(found => found.Object == item)?.Value;

    /// <summary>
    /// Gets all values of the object.
    /// </summary>
    public IEnumerable<string> GetAll(TextObject item) => Objects.Where(found => found.Object == item).Select(found => found.Value);
}

/// <summary>
/// Part of a pattern described by a template.
/// </summary>
/// <param name="Variants">Variants of the template. Any of them can be used.</param>
/// <param name="IsOptional">Can the part be absent.</param>
/// <param name="IsAvoided">Must the optional part be used only when other parts do not match the text without it.</param>
internal sealed record PatternPart(IReadOnlyList<IReadOnlyList<TemplateElement>> Variants, bool IsOptional = false, bool IsAvoided = false);

/// <summary>
/// Reads fragments by a sequence of templates. Templates are turned into regular expressions.
/// </summary>
internal sealed class FragmentPattern
{
    /// <summary>
    /// Defines how strictly texts are read.
    /// </summary>
    private enum ReadingMode
    {
        /// <summary>
        /// Names and answers take one line. Round names contain words like "round" or "final".
        /// </summary>
        Strict,

        /// <summary>
        /// Answers can have several lines.
        /// </summary>
        LongAnswers,

        /// <summary>
        /// Any text can have several lines, any text can be a round name.
        /// </summary>
        Free
    }

    private const int MaximumCombinationCount = 16;

    private static readonly TimeSpan MatchTimeout = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Words which distinguish a round name from a usual paragraph.
    /// </summary>
    private const string RoundWords = @"(?=[^\n]*(?:раунд|(?<!\p{L})тур(?!\p{L})|финал|этап|round|final|stage))";

    private readonly IReadOnlyList<PatternPart> _parts;
    private readonly Dictionary<string, TextObject> _objects;
    private readonly Lazy<Regex>[] _expressions;

    public FragmentPattern(params IReadOnlyList<PatternPart> parts)
    {
        _parts = [.. parts.Where(part => part.Variants.Count > 0)];

        _objects = _parts
            .SelectMany(part => part.Variants)
            .SelectMany(TemplateNotation.GetObjects)
            .Select(element => element.Object)
            .Distinct()
            .ToDictionary(item => item.Key);

        _expressions = [.. Enum.GetValues<ReadingMode>().Select(mode => new Lazy<Regex>(() => CreateExpression(mode)))];
    }

    /// <summary>
    /// Reads the fragment.
    /// </summary>
    public FragmentMatch Match(string text)
    {
        for (var i = 0; i < _expressions.Length; i++)
        {
            if (TryMatch(_expressions[i].Value, text) is { } match)
            {
                return new FragmentMatch { IsSuccess = true, Confidence = _expressions.Length - i, Objects = GetObjects(match, text), Position = text.Length };
            }
        }

        return Explain(text);
    }

    private static Match? TryMatch(Regex expression, string text)
    {
        try
        {
            var match = expression.Match(text);
            return match.Success ? match : null;
        }
        catch (RegexMatchTimeoutException)
        {
            return null; // The template is too ambiguous for this text
        }
    }

    private List<FoundObject> GetObjects(Match match, string text)
    {
        var result = new List<FoundObject>();

        foreach (var (key, item) in _objects)
        {
            foreach (var capture in match.Groups[key].Captures.Cast<Capture>())
            {
                if (Trim(text, capture.Index, capture.Index + capture.Length) is var (start, length) && length > 0)
                {
                    result.Add(new FoundObject(item, start, length, text.Substring(start, length)));
                }
            }
        }

        return [.. result.OrderBy(found => found.Start)];
    }

    private static (int start, int length) Trim(string text, int start, int end)
    {
        while (start < end && char.IsWhiteSpace(text[start]))
        {
            start++;
        }

        while (end > start && char.IsWhiteSpace(text[end - 1]))
        {
            end--;
        }

        return (start, end - start);
    }

    #region Explanation

    /// <summary>
    /// Finds the longest part of the templates which corresponds to the beginning of the fragment.
    /// </summary>
    private FragmentMatch Explain(string text)
    {
        FragmentMatch? best = null;

        foreach (var elements in GetCombinations().Take(MaximumCombinationCount))
        {
            var match = Explain(text, elements);

            if (best == null || match.Position > best.Position)
            {
                best = match;
            }
        }

        return best ?? new FragmentMatch();
    }

    /// <summary>
    /// Gets sequences of elements for all combinations of template variants.
    /// </summary>
    private IEnumerable<IReadOnlyList<TemplateElement>> GetCombinations()
    {
        IEnumerable<IEnumerable<TemplateElement>> result = [[]];

        foreach (var part in _parts)
        {
            result = result.SelectMany(
                _ => part.Variants,
                (sequence, variant) => part.IsOptional ? sequence.Append(new OptionalElement(variant, false, 0, 0)) : sequence.Concat(variant));
        }

        return result.Select(sequence => sequence.ToArray());
    }

    private FragmentMatch Explain(string text, IReadOnlyList<TemplateElement> elements)
    {
        // The more elements are taken, the fewer texts correspond to them, so the border is found by bisection
        var found = 0;
        var absent = elements.Count + 1;
        Match? best = null;

        while (absent - found > 1)
        {
            var middle = (found + absent) / 2;
            var builder = new StringBuilder("^");
            Append(builder, [.. elements.Take(middle)], ReadingMode.LongAnswers);

            if (TryMatch(CreateRegex(builder), text) is { } match)
            {
                found = middle;
                best = match;
            }
            else
            {
                absent = middle;
            }
        }

        var objects = best == null ? [] : GetObjects(best, text);
        var position = best?.Length ?? 0;

        // Nothing limits the last object, so it takes the rest of the text
        if (objects.Count > 0 && objects[^1].Start + objects[^1].Length == position)
        {
            var last = objects[^1];
            var (start, length) = Trim(text, last.Start, text.Length);
            objects[^1] = last with { Length = length, Value = text.Substring(start, length) };
            position = start + length;
        }

        return new FragmentMatch
        {
            Objects = objects,
            Position = position,
            Unused = [.. elements.Skip(found)],
        };
    }

    #endregion

    #region Expressions

    private static Regex CreateRegex(StringBuilder builder) =>
        new(builder.ToString(), RegexOptions.Singleline | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, MatchTimeout);

    private Regex CreateExpression(ReadingMode mode)
    {
        var builder = new StringBuilder("^");

        foreach (var part in _parts)
        {
            builder.Append("(?:");

            for (var i = 0; i < part.Variants.Count; i++)
            {
                if (i > 0)
                {
                    builder.Append('|');
                }

                Append(builder, part.Variants[i], mode);
            }

            builder.Append(')');

            if (part.IsOptional)
            {
                // In the free mode a name can take the whole text, so there is nothing to avoid
                builder.Append(part.IsAvoided && mode != ReadingMode.Free ? "??" : "?");
            }
        }

        return CreateRegex(builder.Append(@"\s*$"));
    }

    private static void Append(StringBuilder builder, IReadOnlyList<TemplateElement> elements, ReadingMode mode)
    {
        // A round template with its own text ("Часть {Раунд}") does not need the check of words
        var isRoundChecked = mode != ReadingMode.Free && !elements.OfType<LiteralElement>().Any(literal => literal.Text.Any(char.IsLetterOrDigit));

        for (var i = 0; i < elements.Count; i++)
        {
            switch (elements[i])
            {
                case LiteralElement literal:
                    AppendLiteral(builder, literal.Text, IsSeparator(elements, i));
                    break;

                case LineElement:
                    var count = 1;

                    while (i + 1 < elements.Count && elements[i + 1] is LineElement)
                    {
                        count++;
                        i++;
                    }

                    builder.Append(@"[^\S\n]*(?:\n[^\S\n]*){").Append(count).Append(",}");
                    break;

                case ObjectElement item:
                    // "Кто снял «Дюну» (2021)? (Вильнёв)": the same punctuation is met in questions, so the answer is after the last one
                    AppendObject(builder, item.Object, mode, isRoundChecked, IsSeparator(elements, i + 1) ? ".*" : ".*?");
                    break;

                case OptionalElement { IsRepeatable: false } part:
                    builder.Append("(?:");
                    Append(builder, part.Elements, mode);
                    builder.Append(")?");
                    break;

                case OptionalElement fragment:
                    // "[Комментарий: …][Источник: …]": neighbour fragments can have any order
                    builder.Append("(?:(?:");
                    Append(builder, fragment.Elements, mode);

                    while (i + 1 < elements.Count && elements[i + 1] is OptionalElement { IsRepeatable: true } next)
                    {
                        builder.Append(")|(?:");
                        Append(builder, next.Elements, mode);
                        i++;
                    }

                    builder.Append("))*");
                    break;
            }
        }
    }

    /// <summary>
    /// Is the element a punctuation between a question and its answer: "{Вопрос} - {Ответ}", "{Вопрос} ({Ответ})".
    /// </summary>
    private static bool IsSeparator(IReadOnlyList<TemplateElement> elements, int index) =>
        index > 0
        && index + 1 < elements.Count
        && elements[index] is LiteralElement literal
        && !literal.Text.Any(char.IsLetterOrDigit)
        && (elements[index - 1] as ObjectElement)?.Object == TextObjects.Question
        && (elements[index + 1] as ObjectElement)?.Object == TextObjects.Answer;

    private static void AppendObject(StringBuilder builder, TextObject item, ReadingMode mode, bool isRoundChecked, string anyText)
    {
        var isSingleLine =
            mode != ReadingMode.Free && (item == TextObjects.Round || item == TextObjects.Theme || item == TextObjects.ThemeAuthor)
            || mode == ReadingMode.Strict && item == TextObjects.Answer;

        builder.Append("(?<").Append(item.Key).Append('>');

        if (item == TextObjects.Round && isRoundChecked)
        {
            builder.Append(RoundWords);
        }

        // An object cannot be empty, except the text which is not needed
        builder.Append(
            item == TextObjects.Price ? "[0-9]+"
            : item == TextObjects.Trash ? ".*?"
            : isSingleLine ? @"[^\S\n]*\S[^\n]*?"
            : @"\s*\S" + anyText);

        builder.Append(')');
    }

    /// <summary>
    /// Appends a text. Differences that are not important for the reader are ignored: spaces near punctuation, kinds of dashes, "е" and "ё".
    /// </summary>
    /// <param name="builder">Expression.</param>
    /// <param name="text">Text.</param>
    /// <param name="isSeparator">Does the text separate a question from its answer. Spaces distinguish a dash from a hyphen: "Санкт-Петербург".</param>
    private static void AppendLiteral(StringBuilder builder, string text, bool isSeparator)
    {
        const string Spaces = @"[^\S\n]*";
        var areSpacesRequired = isSeparator && text.AsSpan().ContainsAny("-–—");
        var previous = ' ';

        foreach (var character in text)
        {
            var isWord = char.IsLetterOrDigit(character);

            if (!isWord || !char.IsLetterOrDigit(previous))
            {
                builder.Append(Spaces);
            }

            if (char.IsWhiteSpace(character))
            {
                if (areSpacesRequired)
                {
                    builder.Append(@"[^\S\n]+");
                }
            }
            else
            {
                builder.Append(char.ToLowerInvariant(character) switch
                {
                    'е' or 'ё' => "[её]",
                    '-' or '–' or '—' => "[-–—]",
                    _ => Regex.Escape(character.ToString())
                });
            }

            previous = character;
        }
    }

    #endregion
}
