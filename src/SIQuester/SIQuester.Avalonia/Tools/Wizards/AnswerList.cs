using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tools.Wizards.Table;
using System.Text.RegularExpressions;

namespace SIQuester.Mac.Tools.Wizards;

/// <summary>
/// Information about one question from the list of answers.
/// </summary>
internal sealed class AnswerLine
{
    /// <summary>
    /// Line of the text starting from 1.
    /// </summary>
    public int Line { get; init; }

    /// <summary>
    /// Number written in the list.
    /// </summary>
    public int? Number { get; init; }

    public IReadOnlyList<string> Answers { get; init; } = [];

    public IReadOnlyList<string> WrongAnswers { get; init; } = [];

    public string? Question { get; init; }

    public string? Round { get; init; }

    public string? Theme { get; init; }

    public int? Price { get; init; }

    public string? Comment { get; init; }

    public string? Author { get; init; }

    public string? Source { get; init; }
}

/// <summary>
/// Describes a column of the list of answers.
/// </summary>
/// <param name="Header">Column header. Empty if the list has no header.</param>
/// <param name="Sample">First value.</param>
/// <param name="Kind">Meaning of the column.</param>
internal sealed record AnswerColumn(string Header, string Sample, TableColumnKind Kind);

/// <summary>
/// List of answers typed or pasted by the user.
/// </summary>
/// <param name="Lines">Lines with answers.</param>
/// <param name="Columns">Columns if the list is a table.</param>
/// <param name="HasHeader">Does the list have a line with headers.</param>
internal sealed partial record AnswerList(IReadOnlyList<AnswerLine> Lines, IReadOnlyList<AnswerColumn> Columns, bool HasHeader)
{
    public static AnswerList Empty { get; } = new([], [], false);

    /// <summary>
    /// Lines without a number found in a numbered list: "Ответы:". They are not answers.
    /// </summary>
    public IReadOnlyList<string> SkippedLines { get; init; } = [];

    /// <summary>
    /// Part of empty lines which means that all answers are separated by empty lines.
    /// </summary>
    private const double SparseListPart = 0.4;

    /// <summary>
    /// Part of lines that must have a bullet to consider it a mark of a list.
    /// </summary>
    private const double BulletedPart = 0.8;

    /// <summary>
    /// Marks of a bulleted list. Word, Pages and TextEdit put a tab after them, so the list looks like a table.
    /// </summary>
    [GeneratedRegex(@"^[^\S\n]*[•·▪◦‣⁃○●■–—*\-\uF0A7\uF0B7][^\S\n]+", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex BulletPattern { get; }

    /// <summary>
    /// "Раунд 1", "2-й раунд:", "Round 3".
    /// </summary>
    [GeneratedRegex(@"^(?:(?:раунд|тур|round)\s*№?\s*\d+|\d+(?:\s*-?\s*[а-я]{1,2})?\s+(?:раунд|тур|round))\s*[:.]?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RoundPattern { get; }

    /// <summary>
    /// Reads the text: one line per question, or cells copied from a spreadsheet.
    /// </summary>
    /// <param name="text">Text.</param>
    /// <param name="kinds">Meaning of columns set by the user.</param>
    public static AnswerList Parse(string text, IReadOnlyList<TableColumnKind>? kinds = null)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return Empty;
        }

        text = RemoveBullets(TextCleaner.Clean(text));
        return IsTable(text) ? ParseTable(text, kinds) : ParseLines(text);
    }

    /// <summary>
    /// Converts a table file to the text which can be shown in the list of answers.
    /// </summary>
    public static string FromTable(IEnumerable<IReadOnlyList<string>> rows) => string.Join('\n', rows.Select(row => string.Join('\t', row.Select(Flatten))));

    private static string RemoveBullets(string text)
    {
        var lines = text.Split('\n').Where(line => !string.IsNullOrWhiteSpace(line)).ToArray();
        return lines.Count(line => BulletPattern.IsMatch(line)) >= lines.Length * BulletedPart ? BulletPattern.Replace(text, "") : text;
    }

    private static string Flatten(string cell) => cell.Replace("\r", "").Replace("\n", "; ").Replace('\t', ' ').Trim();

    private static bool IsTable(string text)
    {
        var lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return lines.Count(line => line.Contains('\t')) * 2 >= lines.Length;
    }

    #region Lines

    private static AnswerList ParseLines(string text)
    {
        var lines = SplitRounds(text.Split('\n').Select((line, index) => (line.Trim(), index + 1)));

        if (lines.Count(line => line.Text.Length == 0) >= lines.Count * SparseListPart)
        {
            lines.RemoveAll(line => line.Text.Length == 0);
        }

        var numbered = OrdinalPrefix.TrySplit([.. lines.Select(line => line.Text)]);
        var result = new List<AnswerLine>();
        var skippedLines = new List<string>();

        foreach (var (index, line) in lines.Index())
        {
            var number = numbered == null ? null : numbered[index].Number ?? GetForgottenNumber(numbered, index);

            if (numbered != null && number == null)
            {
                // Numbers of other lines show that it is not an answer
                skippedLines.Add(line.Text);
                continue;
            }

            result.Add(new AnswerLine
            {
                Line = line.Number,
                Number = number,
                Answers = AnswerSplitter.Split(numbered?[index].Text ?? line.Text),
                Round = line.Round
            });
        }

        return new AnswerList(result, [], false) { SkippedLines = [.. skippedLines.Where(line => line.Length > 0)] };
    }

    /// <summary>
    /// Takes away names of rounds and empty lines around them.
    /// </summary>
    /// <remarks>
    /// Any other empty line in the middle means a question without an answer: removing it would shift all next answers.
    /// </remarks>
    private static List<(string Text, int Number, string? Round)> SplitRounds(IEnumerable<(string Text, int Number)> lines)
    {
        var result = new List<(string Text, int Number, string? Round)>();
        string? round = null;
        var isBeginning = true;

        foreach (var (text, number) in lines)
        {
            if (RoundPattern.IsMatch(text))
            {
                round = text.TrimEnd(':', '.', ' ');
                isBeginning = true;
                RemoveEmptyEnd();
            }
            else if (text.Length > 0 || !isBeginning)
            {
                result.Add((text, number, round));
                isBeginning = false;
            }
        }

        RemoveEmptyEnd();
        return result;

        void RemoveEmptyEnd()
        {
            while (result.Count > 0 && result[^1].Text.Length == 0)
            {
                result.RemoveAt(result.Count - 1);
            }
        }
    }

    /// <summary>
    /// Gets the number of a line which stands between the lines 4 and 6, or after the last one.
    /// </summary>
    private static int? GetForgottenNumber(IReadOnlyList<(int? Number, string Text)> lines, int index)
    {
        var previous = index == 0 ? 0 : lines[index - 1].Number;
        return previous != null && (index == lines.Count - 1 || lines[index + 1].Number == previous + 2) ? previous + 1 : null;
    }

    #endregion

    #region Table

    private static AnswerList ParseTable(string text, IReadOnlyList<TableColumnKind>? kinds)
    {
        var rows = DelimitedText.Parse(text, '\t');
        var count = rows.Max(row => row.Length);
        var headerRow = ColumnRecognizer.FindHeader(rows);
        var header = headerRow < 0 ? [] : rows[headerRow];
        var body = rows.Skip(headerRow + 1).ToList();

        var actualKinds = kinds?.Count == count ? kinds : headerRow >= 0 ? RecognizeKinds(header) : GuessKinds(body, count);

        var columns = Enumerable.Range(0, count)
            .Select(index => new AnswerColumn(
                index < header.Length ? header[index].Trim() : "",
                body.Select(row => index < row.Length ? row[index].Trim() : "").FirstOrDefault(value => value.Length > 0, ""),
                index < actualKinds.Count ? actualKinds[index] : TableColumnKind.Ignore))
            .ToArray();

        var lines = new List<AnswerLine>();
        var (round, theme) = ("", "");

        for (var i = 0; i < body.Count; i++)
        {
            var row = body[i];

            // Names of rounds and themes are often written only once for a group of rows
            round = GetCells(row, columns, TableColumnKind.Round).Select(CellFormats.NormalizeName).FirstOrDefault() ?? round;
            theme = GetCells(row, columns, TableColumnKind.Theme).Select(CellFormats.NormalizeName).FirstOrDefault() ?? theme;

            lines.Add(new AnswerLine
            {
                Line = headerRow + i + 2,
                Number = GetCells(row, columns, TableColumnKind.Number).Select(ParseNumber).FirstOrDefault(),
                Answers = GetAnswers(row, columns, TableColumnKind.Answer),
                WrongAnswers = GetAnswers(row, columns, TableColumnKind.WrongAnswers),
                Question = Join(row, columns, TableColumnKind.Question),
                Round = round.Length > 0 ? round : null,
                Theme = theme.Length > 0 ? theme : null,
                Price = GetCells(row, columns, TableColumnKind.Price).Select(cell => CellFormats.TryParsePrice(cell, out var price) ? price : (int?)null).FirstOrDefault(),
                Comment = Join(row, columns, TableColumnKind.Comment),
                Author = Join(row, columns, TableColumnKind.Author),
                Source = Join(row, columns, TableColumnKind.Source),
            });
        }

        return new AnswerList(lines, columns, headerRow >= 0);
    }

    /// <summary>
    /// Columns of a list without headers are answers in different languages, except the number of the question.
    /// </summary>
    private static TableColumnKind[] GuessKinds(IReadOnlyList<string[]> rows, int count)
    {
        var guessed = ColumnRecognizer.Guess(rows);

        // A column of numbers near titles is a year or a rating, but titles themselves can be numbers too
        var hasTexts = guessed.Any(kind => kind is not (TableColumnKind.Number or TableColumnKind.Price or TableColumnKind.Ignore));

        return
        [
            .. Enumerable.Range(0, count).Select(index => guessed.ElementAtOrDefault(index) switch
            {
                TableColumnKind.Number => TableColumnKind.Number,
                TableColumnKind.Price when hasTexts => TableColumnKind.Ignore,
                _ => TableColumnKind.Answer
            })
        ];
    }

    /// <summary>
    /// Recognizes columns by their headers. When no column with answers is found ("Оригинал"), the first unknown one is used.
    /// </summary>
    private static TableColumnKind[] RecognizeKinds(string[] header)
    {
        var result = Array.ConvertAll(ColumnRecognizer.RecognizeHeader(header), LimitKind);
        var unknownColumn = Array.FindIndex(result, kind => kind == TableColumnKind.Ignore);

        if (!result.Contains(TableColumnKind.Answer) && unknownColumn >= 0)
        {
            result[unknownColumn] = TableColumnKind.Answer;
        }

        return result;
    }

    private static TableColumnKind LimitKind(TableColumnKind kind) => TableColumn.AnswerListKinds.Contains(kind) ? kind : TableColumnKind.Ignore;

    private static IEnumerable<string> GetCells(string[] row, AnswerColumn[] columns, TableColumnKind kind) =>
        Enumerable.Range(0, Math.Min(row.Length, columns.Length))
            .Where(index => columns[index].Kind == kind && !string.IsNullOrWhiteSpace(row[index]))
            .Select(index => row[index].Trim());

    private static List<string> GetAnswers(string[] row, AnswerColumn[] columns, TableColumnKind kind) =>
        [.. GetCells(row, columns, kind).SelectMany(cell => AnswerSplitter.Split(cell)).Distinct()];

    private static string? Join(string[] row, AnswerColumn[] columns, TableColumnKind kind)
    {
        var text = string.Join('\n', GetCells(row, columns, kind));
        return text.Length > 0 ? text : null;
    }

    private static int? ParseNumber(string text) => ColumnRecognizer.TryParseNumber(text);

    #endregion
}
