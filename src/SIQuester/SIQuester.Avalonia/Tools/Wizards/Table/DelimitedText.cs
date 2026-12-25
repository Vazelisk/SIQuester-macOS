using System.Text;

namespace SIQuester.Mac.Tools.Wizards.Table;

/// <summary>
/// Reads and writes tables in text formats: CSV, TSV, cells copied from a spreadsheet.
/// </summary>
internal static class DelimitedText
{
    private const string SeparatorDirective = "sep=";
    private const char Quote = '"';
    private const int SampleRowCount = 50;

    /// <summary>
    /// Supported delimiters in the order of preference.
    /// </summary>
    public static IReadOnlyList<char> Delimiters { get; } = ['\t', ';', ',', '|'];

    /// <summary>
    /// Divides the text into rows and cells. Quoted cells can contain delimiters and line breaks.
    /// </summary>
    /// <remarks>
    /// Empty rows are kept: row numbers in messages must be the same as in a spreadsheet.
    /// </remarks>
    public static List<string[]> Parse(string text, char delimiter, int maxRowCount = int.MaxValue)
    {
        var rows = new List<string[]>();
        var cells = new List<string>();
        var position = 0;

        while (position < text.Length && rows.Count < maxRowCount)
        {
            cells.Add(ReadCell(text, ref position, delimiter));

            if (position < text.Length && text[position] == delimiter)
            {
                position++;

                if (position == text.Length)
                {
                    cells.Add("");
                }
                else
                {
                    continue;
                }
            }

            rows.Add([.. cells]);
            cells.Clear();
            SkipLineBreak(text, ref position);
        }

        while (rows.Count > 0 && rows[^1].All(string.IsNullOrWhiteSpace))
        {
            rows.RemoveAt(rows.Count - 1);
        }

        return rows;
    }

    private static string ReadCell(string text, ref int position, char delimiter)
    {
        if (position < text.Length && text[position] == Quote && TryReadQuotedCell(text, ref position, delimiter) is { } quoted)
        {
            return quoted;
        }

        var start = position;

        while (position < text.Length && text[position] != delimiter && text[position] is not ('\r' or '\n'))
        {
            position++;
        }

        return text[start..position];
    }

    /// <summary>
    /// Reads a cell in quotes. Returns null when quotes are a part of the text: spreadsheets do not always escape them.
    /// </summary>
    private static string? TryReadQuotedCell(string text, ref int position, char delimiter)
    {
        var value = new StringBuilder();
        var index = position + 1;

        while (index < text.Length)
        {
            var c = text[index++];

            if (c == '\r')
            {
                value.Append('\n');

                if (index < text.Length && text[index] == '\n')
                {
                    index++;
                }

                continue;
            }

            if (c != Quote)
            {
                value.Append(c);
                continue;
            }

            if (index < text.Length && text[index] == Quote)
            {
                value.Append(Quote);
                index++;
                continue;
            }

            if (index < text.Length && text[index] != delimiter && text[index] is not ('\r' or '\n'))
            {
                return null;
            }

            position = index;
            return value.ToString();
        }

        return null;
    }

    private static void SkipLineBreak(string text, ref int position)
    {
        if (position < text.Length && text[position] == '\r')
        {
            position++;
        }

        if (position < text.Length && text[position] == '\n')
        {
            position++;
        }
    }

    /// <summary>
    /// Takes the delimiter from the first line "sep=;" which is added for Excel.
    /// </summary>
    /// <returns>Text without this line and the delimiter, or null if there is no such line.</returns>
    public static (string Text, char Delimiter)? TryReadDirective(string text)
    {
        if (!text.StartsWith(SeparatorDirective, StringComparison.OrdinalIgnoreCase) || text.Length <= SeparatorDirective.Length)
        {
            return null;
        }

        var position = SeparatorDirective.Length + 1;

        if (position < text.Length && text[position] is not ('\r' or '\n'))
        {
            return null;
        }

        SkipLineBreak(text, ref position);
        return (text[position..], text[SeparatorDirective.Length]);
    }

    /// <summary>
    /// Finds the delimiter which gives the most regular table.
    /// </summary>
    public static char DetectDelimiter(string text)
    {
        var (result, bestScore) = (';', 0.0);

        foreach (var delimiter in Delimiters)
        {
            var counts = Parse(text, delimiter, SampleRowCount).Where(row => row.Any(cell => cell.Length > 0)).Select(row => row.Length).ToArray();

            if (counts.Length == 0)
            {
                continue;
            }

            var usual = counts.GroupBy(count => count).OrderByDescending(group => group.Count()).ThenByDescending(group => group.Key).First();

            if (usual.Key == 1)
            {
                continue;
            }

            // Regularity is the most important, the number of columns helps to choose between equally regular tables
            var score = (double)usual.Count() / counts.Length + Math.Min(usual.Key, 20) / 100.0;

            if (score > bestScore)
            {
                (result, bestScore) = (delimiter, score);
            }
        }

        return result;
    }

    /// <summary>
    /// Writes a table.
    /// </summary>
    public static string Write(IEnumerable<IReadOnlyList<string>> rows, char delimiter)
    {
        var result = new StringBuilder();

        foreach (var row in rows)
        {
            for (var i = 0; i < row.Count; i++)
            {
                if (i > 0)
                {
                    result.Append(delimiter);
                }

                AppendCell(result, row[i], delimiter);
            }

            result.Append("\r\n");
        }

        return result.ToString();
    }

    private static void AppendCell(StringBuilder result, string value, char delimiter)
    {
        var mustBeQuoted = value.Contains(delimiter)
            || value.AsSpan().IndexOfAny("\"\r\n") >= 0
            || value.Length > 0 && (char.IsWhiteSpace(value[0]) || char.IsWhiteSpace(value[^1]));

        if (!mustBeQuoted)
        {
            result.Append(value);
            return;
        }

        result.Append(Quote).Append(value.Replace("\"", "\"\"")).Append(Quote);
    }
}
