using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Helpers;
using System.Globalization;

namespace SIQuester.Mac.Services.Export;

/// <summary>
/// Prints a package as tables: one table for a round, one row for a theme, one cell for a question.
/// </summary>
/// <remarks>
/// Every cell contains the theme and the price, because printed tables are often cut into cards. Answers are not printed, as in the original.
/// Called in a background thread, so controls must not be used here.
/// </remarks>
internal static class TableExporter
{
    /// <summary>
    /// Wider tables are split: too narrow columns are impossible to read.
    /// </summary>
    internal const int MaximumColumnCount = 8;

    public static void Export(SIDocument document, string fileName)
    {
        using var layout = CreateLayout(document);
        PdfTextWriter.Save(fileName, document.Package.Name, TableLayout.PageWidth, TableLayout.PageHeight, TableLayout.Margin, layout.PageCount, layout.DrawPage);
    }

    /// <summary>
    /// Places all package tables on pages.
    /// </summary>
    internal static TableLayout CreateLayout(SIDocument document)
    {
        var layout = new TableLayout();
        layout.AddTitle(document.Package.Name);

        foreach (var round in document.Package.Rounds)
        {
            AddRound(layout, round);
        }

        return layout;
    }

    private static void AddRound(TableLayout layout, Round round)
    {
        if (round.Themes.Count == 0)
        {
            return;
        }

        // Themes without questions are represented by their names
        var questionCount = Math.Max(1, round.Themes.Max(theme => theme.Questions.Count));
        var tableCount = (questionCount + MaximumColumnCount - 1) / MaximumColumnCount;
        var columnCount = (questionCount + tableCount - 1) / tableCount;

        for (var table = 0; table < tableCount; table++)
        {
            var start = table * columnCount;

            var title = tableCount > 1
                ? $"{round.Name} ({string.Format(CultureInfo.CurrentUICulture, Loc.T("вопросы {0}–{1}", "questions {0}–{1}"), start + 1, Math.Min(start + columnCount, questionCount))})"
                : round.Name;

            layout.StartTable(title, columnCount);

            foreach (var theme in round.Themes)
            {
                var cells = theme.Questions.Skip(start).Take(columnCount).Select(question => GetCellText(round, theme, question)).ToList();

                if (theme.Questions.Count == 0 && table == 0)
                {
                    cells.Add(new TableCell(theme.Name, ""));
                }

                if (cells.Count > 0)
                {
                    layout.AddRow(cells);
                }
            }
        }
    }

    /// <summary>
    /// Creates the text of a table cell.
    /// </summary>
    internal static TableCell GetCellText(Round round, Theme theme, Question question)
    {
        if (question.Price == Question.InvalidPrice)
        {
            return new TableCell(theme.Name, "—");
        }

        var title = round.Type == RoundTypes.Standart ? $"{theme.Name}, {question.Price}" : theme.Name;
        var details = new List<string>();

        if (QuestionDetails.GetTypeName(question.TypeName) is { Length: > 0 } typeName)
        {
            details.Add(typeName.ToUpper(CultureInfo.CurrentUICulture));
            details.AddRange(QuestionDetails.GetSettings(question));
        }

        var body = new List<string>();

        if (question.GetText() is { Length: > 0 } questionText)
        {
            body.Add(questionText);
        }

        body.AddRange(QuestionDetails.GetFileCounts(question)); // Pictures, sound and video cannot be printed
        body.AddRange(QuestionDetails.GetOptions(question));

        if (body.Count > 0)
        {
            details.Add("");
        }

        return new TableCell(title, string.Join('\n', details.Concat(body)));
    }
}
