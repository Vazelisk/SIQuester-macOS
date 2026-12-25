using System.Globalization;
using System.Text.RegularExpressions;

namespace SIQuester.Mac.Tools.Wizards.Table;

/// <summary>
/// Finds out what table columns contain.
/// </summary>
internal static partial class ColumnRecognizer
{
    private const int SampleRowCount = 200;

    /// <summary>
    /// Number of first rows where headers are looked for.
    /// </summary>
    private const int MaxHeaderRowCount = 10;

    /// <summary>
    /// Maximum number of filled cells in rows above the header: a title, the name of the table, a date.
    /// </summary>
    private const int MaxTitleCellCount = 2;

    [GeneratedRegex(@"[^\p{L}\p{N}№#]+")]
    private static partial Regex Punctuation { get; }

    [GeneratedRegex(@"\s*\d{1,2}$")]
    private static partial Regex TrailingNumber { get; }

    [GeneratedRegex(@"^(?:вариант(?: ответа)?|option|choice|answer option)\s*(?:[a-zа-я]\d{0,2}|\d{1,2})$")]
    private static partial Regex OptionHeader { get; }

    /// <summary>
    /// "5", "5.", "film05". A number after a space can be a part of a title: "Шрек 2".
    /// </summary>
    [GeneratedRegex(@"^(?<prefix>[^\d\s]*)(?<number>\d{1,6})[.)]?$")]
    private static partial Regex NumberPattern { get; }

    private static readonly Dictionary<string, TableColumnKind> Names = TableColumn.All
        .SelectMany(column => column.Synonyms.Append(column.Ru).Append(column.En).Select(name => (Name: Normalize(name), column.Kind)))
        .Where(item => item.Name.Length > 0)
        .GroupBy(item => item.Name)
        .ToDictionary(group => group.Key, group => group.First().Kind);

    /// <summary>
    /// Recognizes a column header.
    /// </summary>
    public static TableColumnKind Recognize(string header)
    {
        var name = Normalize(header);

        if (name.Length == 0)
        {
            return TableColumnKind.Ignore;
        }

        if (Names.TryGetValue(name, out var kind))
        {
            return kind;
        }

        if (OptionHeader.IsMatch(name))
        {
            return TableColumnKind.Option;
        }

        // "Ответ 2", "Кадр 5"
        return Names.GetValueOrDefault(TrailingNumber.Replace(name, ""), TableColumnKind.Ignore);
    }

    private static string Normalize(string header) =>
        Punctuation.Replace(header.ToLowerInvariant().Replace('ё', 'е').Replace('#', '№'), " ").Trim();

    /// <summary>
    /// Finds the row with headers.
    /// </summary>
    /// <remarks>
    /// A title and empty rows can stand above it: Numbers, for example, writes the name of the table there.
    /// </remarks>
    /// <returns>Row index or -1 if the table has no headers.</returns>
    public static int FindHeader(IReadOnlyList<string[]> rows)
    {
        var (result, bestCount) = (-1, 0);

        for (var i = 0; i < rows.Count && i < MaxHeaderRowCount; i++)
        {
            var filledCount = rows[i].Count(cell => !string.IsNullOrWhiteSpace(cell));
            var recognizedCount = RecognizeHeader(rows[i]).Index().Count(column => column.Item != TableColumnKind.Ignore && !IsSeries(rows, i, column.Index));

            // A title can be a known word too ("Вопросы"), so the most complete row is selected
            if (recognizedCount > bestCount && recognizedCount * 2 >= filledCount)
            {
                (result, bestCount) = (i, recognizedCount);
            }

            if (filledCount > MaxTitleCellCount)
            {
                break;
            }
        }

        return result;
    }

    /// <summary>
    /// "film01" near "film02" is a name of files, although "film" can be a header.
    /// </summary>
    private static bool IsSeries(IReadOnlyList<string[]> rows, int row, int column)
    {
        var prefix = GetPrefix(row);
        return prefix != null && (prefix.Equals(GetPrefix(row - 1), StringComparison.OrdinalIgnoreCase) || prefix.Equals(GetPrefix(row + 1), StringComparison.OrdinalIgnoreCase));

        string? GetPrefix(int index) =>
            rows.ElementAtOrDefault(index)?.ElementAtOrDefault(column) is { } cell && NumberPattern.Match(cell.Trim()) is { Success: true } match ? match.Groups["prefix"].Value : null;
    }

    /// <summary>
    /// Recognizes all headers.
    /// </summary>
    public static TableColumnKind[] RecognizeHeader(IReadOnlyList<string> header)
    {
        var kinds = header.Select(Recognize).ToArray();
        var letters = header.Select(cell => cell.Trim().Length == 1 && char.IsLetter(cell.Trim()[0])).ToArray();

        // Options are often called just "A", "B", "C", "D"
        if (letters.Count(isLetter => isLetter) > 1)
        {
            for (var i = 0; i < kinds.Length; i++)
            {
                if (letters[i])
                {
                    kinds[i] = TableColumnKind.Option;
                }
            }
        }

        return kinds;
    }

    /// <summary>
    /// Guesses what columns contain by their values. Used for tables without a header.
    /// </summary>
    public static TableColumnKind[] Guess(IReadOnlyList<string[]> rows)
    {
        var count = rows.Count == 0 ? 0 : rows.Max(row => row.Length);
        var result = new TableColumnKind[count];
        var texts = new List<int>();

        for (var i = 0; i < count; i++)
        {
            var values = rows.Take(SampleRowCount).Select(row => i < row.Length ? row[i].Trim() : "").Where(value => value.Length > 0).ToArray();

            if (values.Length == 0)
            {
                continue;
            }

            if (IsNumbered(values, count > 1) && !result.Contains(TableColumnKind.Number))
            {
                result[i] = TableColumnKind.Number;
            }
            else if (values.All(IsPrice) && !result.Contains(TableColumnKind.Price))
            {
                result[i] = TableColumnKind.Price;
            }
            else if (values.All(ContainsFileNames))
            {
                result[i] = TableColumnKind.Files;
            }
            else
            {
                texts.Add(i);
            }
        }

        // Names of rounds and themes are repeated or stand only in the first row of a group
        var groups = texts.Where(index => IsGroupName(rows, index)).ToArray();

        if (groups.Length > 0 && groups.Length < texts.Count)
        {
            result[groups[^1]] = TableColumnKind.Theme;

            if (groups.Length > 1)
            {
                result[groups[^2]] = TableColumnKind.Round;
            }

            texts.RemoveAll(index => result[index] != TableColumnKind.Ignore);
        }

        var hasFiles = result.Contains(TableColumnKind.Files);
        TableColumnKind[] order = texts.Count > 1 && !hasFiles ? [TableColumnKind.Question, TableColumnKind.Answer, TableColumnKind.Comment] : [TableColumnKind.Answer, TableColumnKind.Comment];

        for (var i = 0; i < texts.Count && i < order.Length; i++)
        {
            result[texts[i]] = order[i];
        }

        return result;
    }

    /// <summary>
    /// Do values follow each other: 1, 2, 3 or film01, film02, film03.
    /// </summary>
    private static bool IsNumbered(string[] values, bool arePrefixesAllowed)
    {
        var prefix = arePrefixesAllowed ? NumberPattern.Match(values[0]).Groups["prefix"].Value : "";
        return values.Length > 1 && values.Index().All(value => value.Item.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && TryParseNumber(value.Item) == value.Index + 1);
    }

    /// <summary>
    /// Reads the number of a question: "5", "5.", "film05".
    /// </summary>
    public static int? TryParseNumber(string text) =>
        NumberPattern.Match(text.Trim()) is { Success: true } match ? int.Parse(match.Groups["number"].Value, CultureInfo.InvariantCulture) : null;

    private static bool IsPrice(string value) => CellFormats.TryParsePrice(value, out _);

    private static bool ContainsFileNames(string value) =>
        value.Split([';', '\n'], StringSplitOptions.RemoveEmptyEntries).All(name => MediaFormats.IsMediaName(name.Trim()));

    private static bool IsGroupName(IReadOnlyList<string[]> rows, int index)
    {
        var values = rows.Take(SampleRowCount).Select(row => index < row.Length ? row[index].Trim() : "").ToArray();
        var distinctCount = values.Where(value => value.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        return values.Length > 3 && distinctCount * 2 <= values.Length;
    }
}
