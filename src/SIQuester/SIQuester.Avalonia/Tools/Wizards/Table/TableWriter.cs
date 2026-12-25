using SIPackages;
using SIPackages.Core;
using SIQuester.ViewModel.Helpers;
using System.Globalization;

namespace SIQuester.Mac.Tools.Wizards.Table;

/// <summary>
/// Writes a package as a table which can be edited in a spreadsheet and read by <see cref="TableImporter" />.
/// </summary>
/// <remarks>
/// Data that cannot be written is found by <see cref="TableVerifier" />.
/// </remarks>
internal sealed class TableWriter
{
    /// <summary>
    /// Columns that are always written: they show how to fill the table.
    /// </summary>
    private static readonly TableColumnKind[] RequiredColumns =
    [
        TableColumnKind.Round,
        TableColumnKind.Theme,
        TableColumnKind.Price,
        TableColumnKind.QuestionType,
        TableColumnKind.Question,
        TableColumnKind.Files,
        TableColumnKind.Duration,
        TableColumnKind.Answer,
        TableColumnKind.WrongAnswers,
        TableColumnKind.Author,
        TableColumnKind.Source,
        TableColumnKind.Comment,
    ];

    /// <summary>
    /// Parameters that have their own columns.
    /// </summary>
    private static readonly string[] KnownParameters =
    [
        QuestionParameterNames.Question,
        QuestionParameterNames.Answer,
        QuestionParameterNames.Theme,
        QuestionParameterNames.Price,
        QuestionParameterNames.SelectionMode,
        QuestionParameterNames.AnswerType,
        QuestionParameterNames.AnswerOptions,
        QuestionParameterNames.AnswerDeviation,
        QuestionParameterNames.AnswerDuration,
    ];

    private readonly SIDocument _document;
    private readonly List<Dictionary<string, string>> _rows = [];
    private readonly bool _hasRoundTypes;

    private TableWriter(SIDocument document)
    {
        _document = document;

        // Without this column the type is guessed by the name
        _hasRoundTypes = document.Package.Rounds.Exists(round => round.Type != RoundTypes.Standart || NamedValues.RoundTypes.TryGetKey(round.Name) == RoundTypes.Final);
    }

    /// <summary>
    /// Writes the package.
    /// </summary>
    /// <param name="document">Package.</param>
    /// <param name="writeProperties">Write name, tags and other properties of the package.</param>
    /// <returns>Rows including the header.</returns>
    public static IReadOnlyList<IReadOnlyList<string>> Write(SIDocument document, bool writeProperties = true)
    {
        var writer = new TableWriter(document);
        writer.WritePackage(document.Package, writeProperties);
        return writer.CreateTable();
    }

    private IReadOnlyList<IReadOnlyList<string>> CreateTable()
    {
        var columns = new List<string>();

        foreach (var kind in TableColumn.All.Select(column => column.Kind))
        {
            if (kind == TableColumnKind.Option)
            {
                var count = _rows.Count == 0 ? 0 : _rows.Max(row => row.Keys.Count(IsOption));
                columns.AddRange(Enumerable.Range(0, count).Select(GetOptionColumn));
            }
            else if (RequiredColumns.Contains(kind) || _rows.Exists(row => row.ContainsKey(TableColumn.GetTitle(kind))))
            {
                columns.Add(TableColumn.GetTitle(kind));
            }
        }

        return [columns, .. _rows.Select(row => columns.Select(column => row.GetValueOrDefault(column, "")).ToArray())];
    }

    private static string GetOptionColumn(int index) => $"{TableColumn.GetTitle(TableColumnKind.Option)} {IndexLabelHelper.GetIndexLabel(index)}";

    private static bool IsOption(string column) => column.StartsWith(TableColumn.GetTitle(TableColumnKind.Option) + " ", StringComparison.Ordinal);

    private static void Set(Dictionary<string, string> row, TableColumnKind kind, string value)
    {
        if (value.Length > 0)
        {
            row[TableColumn.GetTitle(kind)] = value;
        }
    }

    #region Structure

    private void WritePackage(Package package, bool writeProperties)
    {
        var properties = writeProperties ? PackageProperties.Write(package) : "";

        if (properties.Length > 0 || HasInfo(package.Info))
        {
            var row = AddRow(null, null);
            WriteInfo(row, package);
            Set(row, TableColumnKind.Parameters, properties);
        }

        // Rounds and themes with empty or repeated names can be distinguished only by numbers
        var needRoundNumbers = !AreDifferent(package.Rounds.Select(round => round.Name));
        var needThemeNumbers = !package.Rounds.TrueForAll(round => AreDifferent(round.Themes.Select(theme => theme.Name)));

        foreach (var (roundIndex, round) in package.Rounds.Index())
        {
            var roundRows = new List<Dictionary<string, string>>();

            if (HasInfo(round.Info) || round.Themes.Count == 0)
            {
                var row = AddRow(round, null);
                WriteInfo(row, round);
                roundRows.Add(row);
            }

            foreach (var (themeIndex, theme) in round.Themes.Index())
            {
                var themeRows = WriteTheme(round, theme);

                if (needThemeNumbers)
                {
                    themeRows.ForEach(row => Set(row, TableColumnKind.ThemeNumber, Format(themeIndex + 1)));
                }

                roundRows.AddRange(themeRows);
            }

            if (needRoundNumbers)
            {
                roundRows.ForEach(row => Set(row, TableColumnKind.RoundNumber, Format(roundIndex + 1)));
            }
        }
    }

    private static bool AreDifferent(IEnumerable<string> names)
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        return names.Select(CellFormats.NormalizeName).All(name => name.Length > 0 && used.Add(name));
    }

    private Dictionary<string, string> AddRow(Round? round, Theme? theme)
    {
        var row = new Dictionary<string, string>();

        if (round != null)
        {
            Set(row, TableColumnKind.Round, CellFormats.NormalizeName(round.Name));

            if (_hasRoundTypes)
            {
                Set(row, TableColumnKind.RoundType, NamedValues.RoundTypes.GetName(round.Type));
            }
        }

        if (theme != null)
        {
            Set(row, TableColumnKind.Theme, CellFormats.NormalizeName(theme.Name));
        }

        _rows.Add(row);
        return row;
    }

    private List<Dictionary<string, string>> WriteTheme(Round round, Theme theme)
    {
        var result = new List<Dictionary<string, string>>();

        if (HasInfo(theme.Info) || theme.Questions.Count == 0)
        {
            var row = AddRow(round, theme);
            WriteInfo(row, theme);
            result.Add(row);
        }

        foreach (var question in theme.Questions)
        {
            var row = AddRow(round, theme);
            WriteInfo(row, question);
            WriteQuestion(row, question);
            result.Add(row);
        }

        return result;
    }

    private static bool HasInfo(Info info) =>
        info.Authors.Count > 0 || info.Sources.Count > 0 || info.Comments.Text.Length > 0 || info.ShowmanComments is { Text.Length: > 0 };

    private void WriteInfo(Dictionary<string, string> row, InfoOwner owner)
    {
        Set(row, TableColumnKind.Author, CellFormats.FormatList(_document.ResolveAuthors(owner.Info.Authors)));
        Set(row, TableColumnKind.Source, CellFormats.FormatList(_document.ResolveSources(owner.Info.Sources)));
        Set(row, TableColumnKind.Comment, CellFormats.NormalizeText(owner.Info.Comments.Text));
        Set(row, TableColumnKind.ShowmanComment, CellFormats.NormalizeText(owner.Info.ShowmanComments?.Text ?? ""));
    }

    private static string Format(int value) => value.ToString(CultureInfo.InvariantCulture);

    #endregion

    #region Question

    private static void WriteQuestion(Dictionary<string, string> row, Question question)
    {
        Set(row, TableColumnKind.Price, CellFormats.FormatPrice(question.Price));

        if (question.Price == Question.InvalidPrice && question.Parameters.Count == 0 && CellFormats.NormalizeList(question.Right).Count == 0)
        {
            return;
        }

        if (question.TypeName != QuestionTypes.Default)
        {
            Set(row, TableColumnKind.QuestionType, NamedValues.QuestionTypes.GetName(question.TypeName));
        }

        WriteContent(row, question.Parameters.GetValueOrDefault(QuestionParameterNames.Question)?.ContentValue ?? []);

        if (question.Parameters.GetValueOrDefault(QuestionParameterNames.Answer)?.ContentValue is { Count: > 0 } answer)
        {
            Set(row, TableColumnKind.AnswerContent, FormatNotEmpty(answer));
        }

        WriteSecret(row, question);
        WriteAnswers(row, question);

        var otherParameters = question.Parameters
            .Where(parameter => !KnownParameters.Contains(parameter.Key) && parameter.Value is { Type: StepParameterTypes.Simple, IsRef: false })
            .Select(parameter => $"{parameter.Key}={parameter.Value.SimpleValue}");

        Set(row, TableColumnKind.Parameters, string.Join('\n', otherParameters));
    }

    /// <summary>
    /// Writes content whose absence would have another meaning.
    /// </summary>
    private static string FormatNotEmpty(IReadOnlyList<ContentItem>? content) => ContentCell.Format(content ?? [], true) is { Length: > 0 } text ? text : ContentCell.EmptyText;

    private static string GetSimpleValue(Question question, string name) =>
        question.Parameters.TryGetValue(name, out var parameter) && parameter.Type == StepParameterTypes.Simple ? parameter.SimpleValue : "";

    /// <summary>
    /// Writes the question body. The most usual content (a text and files after it) takes separate columns, anything else is written with tags.
    /// </summary>
    private static void WriteContent(Dictionary<string, string> row, List<ContentItem> content)
    {
        var hasText = content.Count > 0 && ContentCell.IsPlainText(content[0]);
        var files = hasText ? content[1..] : content;

        if (files.Count == 0 || !files.TrueForAll(ContentCell.IsPlainFile) || hasText && string.IsNullOrWhiteSpace(content[0].Value))
        {
            Set(row, TableColumnKind.Question, ContentCell.Format(content));
            return;
        }

        if (hasText)
        {
            Set(row, TableColumnKind.Question, ContentCell.Format([content[0]]));
        }

        Set(row, TableColumnKind.Files, string.Join("; ", files.Select(file => file.Value)));

        if (files.TrueForAll(file => file.Duration == TimeSpan.Zero))
        {
            return;
        }

        var hasOneDuration = files.TrueForAll(file => file.Duration == files[0].Duration)
            && files.TrueForAll(file => (file.Type == ContentTypes.Image) == (files[0].Type == ContentTypes.Image));

        Set(row, TableColumnKind.Duration, CellFormats.FormatDurations(hasOneDuration ? [files[0].Duration] : files.Select(file => file.Duration)));
    }

    private static void WriteSecret(Dictionary<string, string> row, Question question)
    {
        Set(row, TableColumnKind.SecretTheme, CellFormats.NormalizeName(GetSimpleValue(question, QuestionParameterNames.Theme)));
        Set(row, TableColumnKind.SelectionMode, NamedValues.SelectionModes.GetName(GetSimpleValue(question, QuestionParameterNames.SelectionMode)));

        if (question.Parameters.GetValueOrDefault(QuestionParameterNames.Price)?.NumberSetValue is { } price)
        {
            Set(row, TableColumnKind.SecretPrice, CellFormats.FormatNumberSet(price));
        }
        else if (question.TypeName is QuestionTypes.Secret or QuestionTypes.SecretPublicPrice or QuestionTypes.SecretNoQuestion)
        {
            Set(row, TableColumnKind.SecretPrice, CellFormats.FormatOwnPrice());
        }
    }

    private static void WriteAnswers(Dictionary<string, string> row, Question question)
    {
        var type = GetSimpleValue(question, QuestionParameterNames.AnswerType);
        var options = question.Parameters.GetValueOrDefault(QuestionParameterNames.AnswerOptions)?.GroupValue;
        var right = question.Right.ToList();

        if (options is { Count: > 0 })
        {
            var labels = GetOptionLabels(options);

            foreach (var (index, label) in labels.Index())
            {
                // An option without content is written too, otherwise letters of other options would change
                row[GetOptionColumn(index)] = FormatNotEmpty(options[label].ContentValue);
            }

            // Options get new letters when they are read
            if (type == StepParameterValues.SetAnswerTypeType_Select && right.Count > 0 && Array.IndexOf(labels, right[0]) is >= 0 and var rightIndex)
            {
                right[0] = IndexLabelHelper.GetIndexLabel(rightIndex);
            }

            // Without the type such a question would become a question with a choice
            type = type.Length > 0 ? type : StepParameterValues.SetAnswerTypeType_Text;
        }

        var deviation = GetSimpleValue(question, QuestionParameterNames.AnswerDeviation);
        Set(row, TableColumnKind.AnswerType, NamedValues.AnswerTypes.GetName(type));
        Set(row, TableColumnKind.Deviation, CellFormats.FormatDeviation(deviation));
        Set(row, TableColumnKind.AnswerTime, GetSimpleValue(question, QuestionParameterNames.AnswerDuration));
        Set(row, TableColumnKind.Answer, CellFormats.FormatList(right));
        Set(row, TableColumnKind.WrongAnswers, CellFormats.FormatList(question.Wrong));
    }

    /// <summary>
    /// Gets letters of options in the order in which they are shown: A...Z, A1, A2...
    /// </summary>
    internal static string[] GetOptionLabels(StepParameters options) => [.. options.Keys.OrderBy(label => label.Length).ThenBy(label => label, StringComparer.Ordinal)];

    #endregion
}
