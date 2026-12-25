using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services;

namespace SIQuester.Mac.Tools.Wizards.Table;

/// <summary>
/// Finds data that is lost when a package is written to a table.
/// </summary>
/// <remarks>
/// The table is read back and compared with the package, so nothing can be lost silently. Things which have no meaning are ignored:
/// spaces at the ends of texts, empty and repeated answers, default values of parameters.
/// </remarks>
internal static class TableVerifier
{
    private const int MaxPlaceCount = 3;

    /// <summary>
    /// Compares the table with the package.
    /// </summary>
    /// <param name="document">Package.</param>
    /// <param name="rows">Rows including the header.</param>
    /// <returns>Descriptions of data that is absent or changed in the table.</returns>
    public static IReadOnlyList<string> FindLosses(SIDocument document, IReadOnlyList<IReadOnlyList<string>> rows)
    {
        var package = document.Package;
        var result = Read(package, rows);

        // Parts which differ and places where it happens
        var losses = new Dictionary<string, List<string>>();

        Compare("", DescribePackage(document, package), DescribePackage(document, result));

        for (var i = 0; i < package.Rounds.Count; i++)
        {
            var (round, newRound) = (package.Rounds[i], result.Rounds.ElementAtOrDefault(i));
            var roundTitle = GetTitle(round.Name, Loc.T("раунд", "round"), i);
            Compare(roundTitle, DescribeRound(document, round), newRound == null ? null : DescribeRound(document, newRound));

            for (var j = 0; j < round.Themes.Count; j++)
            {
                var (theme, newTheme) = (round.Themes[j], newRound?.Themes.ElementAtOrDefault(j));
                var themeTitle = $"{roundTitle} › {GetTitle(theme.Name, Loc.T("тема", "theme"), j)}";
                Compare(themeTitle, DescribeTheme(document, theme), newTheme == null ? null : DescribeTheme(document, newTheme));

                for (var k = 0; k < theme.Questions.Count; k++)
                {
                    var (question, newQuestion) = (theme.Questions[k], newTheme?.Questions.ElementAtOrDefault(k));

                    Compare(
                        $"{themeTitle} › {CellFormats.FormatPrice(question.Price)}",
                        DescribeQuestion(document, question),
                        newQuestion == null ? null : DescribeQuestion(document, newQuestion));
                }
            }
        }

        if (package.Global.Authors.Count > 0 || package.Global.Sources.Count > 0)
        {
            losses[Loc.T("Карточки авторов и источников: записаны только их подписи", "Cards of authors and sources: only their names are written")] = [];
        }

        return [.. losses.Select(loss => FormatLoss(loss.Key, loss.Value))];

        void Compare(string place, Dictionary<string, string> source, Dictionary<string, string>? target)
        {
            foreach (var (part, value) in source.Where(item => item.Value != (target?.GetValueOrDefault(item.Key) ?? "")))
            {
                if (!losses.TryGetValue(part, out var places))
                {
                    losses[part] = places = [];
                }

                places.Add(place);
            }

            foreach (var part in target?.Where(item => item.Value.Length > 0 && !source.ContainsKey(item.Key)).Select(item => item.Key) ?? [])
            {
                losses.TryAdd(part, []);
                losses[part].Add(place);
            }
        }
    }

    private static string GetTitle(string name, string kind, int index) => string.IsNullOrWhiteSpace(name) ? $"{kind} {index + 1}" : CellFormats.NormalizeName(name);

    private static string FormatLoss(string part, List<string> places)
    {
        var knownPlaces = places.Where(place => place.Length > 0).ToArray();
        return knownPlaces.Length == 0 ? part : $"{part}: {WizardText.Join(knownPlaces, MaxPlaceCount)}";
    }

    /// <summary>
    /// Reads the written table. The text is really created and parsed, all media files are considered to be found.
    /// </summary>
    private static Package Read(Package package, IReadOnlyList<IReadOnlyList<string>> rows)
    {
        var files = package.Rounds
            .SelectMany(round => round.Themes)
            .SelectMany(theme => theme.Questions)
            .SelectMany(question => question.GetContent())
            .Append(package.LogoItem)
            .OfType<ContentItem>()
            .Where(item => item.IsRef)
            .Select(item => (item.Type, item.Value))
            .Distinct()
            .Select(item => new MediaFile(item.Value, item.Type, 0, name: item.Value));

        var cells = DelimitedText.Parse(DelimitedText.Write(rows, TableFile.Delimiter), TableFile.Delimiter);
        var draft = TableImporter.Import(cells, ColumnRecognizer.RecognizeHeader(cells[0]), new TableImportOptions(), new MediaLibrary([.. files]));

        var result = draft.Info ?? new Package();
        result.Rounds.AddRange(draft.Rounds.Select(round => round.Model));
        return result;
    }

    #region Descriptions

    private static Dictionary<string, string> DescribePackage(SIDocument document, Package package)
    {
        var result = DescribeInfo(document, package);
        result[Loc.T("Свойства пакета", "Package properties")] = PackageProperties.Write(package);
        return result;
    }

    private static Dictionary<string, string> DescribeRound(SIDocument document, Round round)
    {
        var result = DescribeInfo(document, round);
        result[Loc.T("Имена раундов", "Names of rounds")] = CellFormats.NormalizeName(round.Name);
        result[Loc.T("Типы раундов", "Types of rounds")] = round.Type;
        return result;
    }

    private static Dictionary<string, string> DescribeTheme(SIDocument document, Theme theme)
    {
        var result = DescribeInfo(document, theme);
        result[Loc.T("Имена тем", "Names of themes")] = CellFormats.NormalizeName(theme.Name);
        return result;
    }

    private static Dictionary<string, string> DescribeInfo(SIDocument document, InfoOwner owner) => new()
    {
        [Properties.Resources.Authors] = Join(document.ResolveAuthors(owner.Info.Authors)),
        [Properties.Resources.Sources] = Join(document.ResolveSources(owner.Info.Sources)),
        [Loc.T("Комментарии", "Comments")] = CellFormats.NormalizeText(owner.Info.Comments.Text),
        [Loc.T("Комментарии ведущему", "Showman comments")] = CellFormats.NormalizeText(owner.Info.ShowmanComments?.Text ?? ""),
    };

    private static Dictionary<string, string> DescribeQuestion(SIDocument document, Question question)
    {
        var result = DescribeInfo(document, question);
        var labels = question.Parameters.TryGetValue(QuestionParameterNames.AnswerOptions, out var options) && options.GroupValue != null ? TableWriter.GetOptionLabels(options.GroupValue) : [];
        var answerType = GetValue(question, QuestionParameterNames.AnswerType);

        // Options are compared by their positions
        var right = question.Right.Select((answer, index) =>
            index == 0 && answerType == StepParameterValues.SetAnswerTypeType_Select && Array.IndexOf(labels, answer) is >= 0 and var position ? $"№ {position}" : answer);

        result[Loc.T("Цены", "Prices")] = CellFormats.FormatPrice(question.Price);
        result[Loc.T("Типы вопросов", "Types of questions")] = question.TypeName;
        result[Loc.T("Сценарии вопросов", "Question scripts")] = question.Script == null ? "" : $"[{question.Script}]";
        result[Loc.T("Верные ответы", "Right answers")] = Join(right);
        result[Loc.T("Неверные ответы", "Wrong answers")] = Join(question.Wrong);
        result[GetParameterTitle(QuestionParameterNames.Question)] = "";

        foreach (var (name, parameter) in question.Parameters)
        {
            result[GetParameterTitle(name)] = IsDefault(name, parameter)
                ? ""
                : name == QuestionParameterNames.AnswerOptions
                    ? string.Join('\n', labels.Select(label => DescribeOption(parameter.GroupValue![label])))
                    : Describe(parameter);
        }

        return result;
    }

    private static string GetParameterTitle(string name) => name == QuestionParameterNames.Answer
        ? Loc.T("Картинки и звук ответа", "Pictures and sounds of answers")
        : OptionLists.ParameterNames.GetValueOrDefault(name, Loc.T($"Параметр «{name}»", $"Parameter \"{name}\""));

    private static string GetValue(Question question, string name) => question.Parameters.GetValueOrDefault(name)?.SimpleValue ?? "";

    /// <summary>
    /// Does the parameter mean the same as its absence.
    /// </summary>
    private static bool IsDefault(string name, StepParameter parameter) => name switch
    {
        QuestionParameterNames.Theme => string.IsNullOrWhiteSpace(parameter.SimpleValue),
        QuestionParameterNames.SelectionMode => parameter.SimpleValue is "" or StepParameterValues.SetAnswererSelect_ExceptCurrent,
        QuestionParameterNames.AnswerType => parameter.SimpleValue is "" or StepParameterValues.SetAnswerTypeType_Text,
        QuestionParameterNames.AnswerDuration => parameter.SimpleValue.Trim() is "" or "0",
        QuestionParameterNames.AnswerDeviation => parameter.SimpleValue.Trim() is "" or "0",
        QuestionParameterNames.Answer => parameter.ContentValue is not { Count: > 0 },
        QuestionParameterNames.Question => parameter.ContentValue?.TrueForAll(item => ContentCell.IsPlainText(item) && string.IsNullOrWhiteSpace(item.Value)) == true,
        _ => false
    };

    private static string Describe(StepParameter parameter) => parameter.Type switch
    {
        _ when parameter.IsRef => $"@{parameter.SimpleValue}",
        StepParameterTypes.Content => string.Join('\n', (parameter.ContentValue ?? []).Select(Describe)),
        StepParameterTypes.NumberSet when parameter.NumberSetValue is { } price => $"{price.Minimum}-{price.Maximum}/{price.Step}",
        StepParameterTypes.Simple => CellFormats.NormalizeText(parameter.SimpleValue),
        _ => parameter.ToString() ?? ""
    };

    private static string DescribeOption(StepParameter option) =>
        option.ContentValue is { Count: > 0 } content ? string.Join(" + ", content.Select(Describe)) : Describe(QuestionFactory.CreateText(""));

    private static string Describe(ContentItem item) =>
        $"{item.Type} {item.IsRef} {item.Placement} {item.Duration} {item.WaitForFinish}: {(item.IsRef ? item.Value : CellFormats.NormalizeText(item.Value))}";

    private static string Join(IEnumerable<string> items) => string.Join('\n', CellFormats.NormalizeList(items));

    #endregion
}
