using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Helpers;
using SIQuester.ViewModel.Helpers;
using System.Globalization;

namespace SIQuester.Mac.Tools.Wizards.Table;

/// <summary>
/// Reads answers of a question: their type, right and wrong answers, options, deviation and time.
/// </summary>
/// <param name="media">Media files: options can be pictures.</param>
/// <param name="optionLabels">Letters from headers of columns with options: "Вариант A".</param>
internal sealed class TableAnswerReader(TableMedia media, string[] optionLabels)
{
    public void Read(TableRow row, Question model)
    {
        var answers = CellFormats.NormalizeList(row.GetAll(TableColumnKind.Answer).SelectMany(CellFormats.ParseList));
        var options = ReadOptions(row);
        var type = ReadType(row, options);

        if (type != StepParameterValues.SetAnswerTypeType_Text)
        {
            model.Parameters[QuestionParameterNames.AnswerType] = QuestionFactory.CreateSimple(type);
        }

        if (options.Count > 0 || type == StepParameterValues.SetAnswerTypeType_Select)
        {
            SetOptions(row, model, options, answers, type == StepParameterValues.SetAnswerTypeType_Select);
        }

        if (type == StepParameterValues.SetAnswerTypeType_Number)
        {
            CheckNumber(row, answers);
        }

        ReadDeviation(row, model, type is StepParameterValues.SetAnswerTypeType_Number or StepParameterValues.SetAnswerTypeType_Point);

        if (answers.Count == 0 && type != StepParameterValues.SetAnswerTypeType_ManagedByClient)
        {
            answers.Add("");

            if (DraftQuestion.NeedsAnswer(model))
            {
                row.AddWarning(Loc.T("нет ответа", "no answer"));
            }
        }

        model.Right.AddRange(answers);
        model.Wrong.AddRange(CellFormats.NormalizeList(row.GetAll(TableColumnKind.WrongAnswers).SelectMany(CellFormats.ParseList)));
        ReadTime(row, model);
    }

    private static string ReadType(TableRow row, List<List<ContentItem>> options)
    {
        var defaultType = options.Count > 1 ? StepParameterValues.SetAnswerTypeType_Select : StepParameterValues.SetAnswerTypeType_Text;

        return row.Has(TableColumnKind.AnswerType)
            ? TableQuestionReader.ReadName(row, TableColumnKind.AnswerType, NamedValues.AnswerTypes, Loc.T("неизвестный тип ответа", "unknown answer type")) ?? defaultType
            : defaultType;
    }

    private static void ReadTime(TableRow row, Question model)
    {
        var text = row.Get(TableColumnKind.AnswerTime);

        if (text.Length == 0)
        {
            return;
        }

        if (!CellFormats.TryParseDuration(text, out var duration))
        {
            row.AddError(Loc.T($"неверное время на ответ «{text}»", $"wrong answer time \"{text}\""));
        }
        else if (Math.Round(duration.TotalSeconds) is >= 1 and var seconds) // Zero means the time set in the game
        {
            model.Parameters[QuestionParameterNames.AnswerDuration] = QuestionFactory.CreateSimple((int)seconds);
        }
    }

    #region Numbers and points

    private static void CheckNumber(TableRow row, List<string> answers)
    {
        if (answers.Count == 0)
        {
            return;
        }

        var number = answers[0].Replace(" ", "").Replace("\u00A0", "");

        if (int.TryParse(number, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out _))
        {
            answers[0] = number;
        }
        else
        {
            row.AddError(Loc.T($"ответ «{answers[0]}» должен быть целым числом", $"answer \"{answers[0]}\" must be an integer"));
        }
    }

    private static void ReadDeviation(TableRow row, Question model, bool isRequired)
    {
        var text = row.Get(TableColumnKind.Deviation);

        if (text.Length == 0 && !isRequired)
        {
            return;
        }

        var deviation = "0";

        if (text.Length > 0 && !CellFormats.TryParseDeviation(text, out deviation))
        {
            row.AddError(Loc.T($"неверное отклонение «{text}»", $"wrong deviation \"{text}\""));
            deviation = "0";
        }

        model.Parameters[QuestionParameterNames.AnswerDeviation] = QuestionFactory.CreateSimple(deviation);
    }

    #endregion

    #region Options

    private List<List<ContentItem>> ReadOptions(TableRow row)
    {
        var cells = row.GetAll(TableColumnKind.Option).ToList();

        // All options can be written in one column
        if (row.Kinds.Count(kind => kind == TableColumnKind.Option) == 1 && cells.Count == 1)
        {
            cells = CellFormats.ParseList(cells[0]);
        }

        return [.. cells.Select(cell => media.Read(row, cell, true)).Where(option => option.Count > 0)];
    }

    private void SetOptions(TableRow row, Question model, List<List<ContentItem>> options, List<string> answers, bool isSelection)
    {
        var group = new StepParameters();

        foreach (var (index, option) in options.Index())
        {
            group[IndexLabelHelper.GetIndexLabel(index)] = QuestionFactory.CreateContent(option);
        }

        model.Parameters[QuestionParameterNames.AnswerOptions] = new StepParameter { Type = StepParameterTypes.Group, GroupValue = group };

        if (!isSelection)
        {
            return;
        }

        if (options.Count < 2)
        {
            row.AddError(Loc.T("нужно не менее двух вариантов ответа", "at least two answer options are required"));
        }

        if (answers.Count == 0)
        {
            return;
        }

        var rightIndex = FindOption(options, answers[0]);

        if (rightIndex < 0)
        {
            row.AddError(Loc.T($"ответа «{answers[0]}» нет среди вариантов", $"answer \"{answers[0]}\" is not found among options"));
            return;
        }

        answers[0] = IndexLabelHelper.GetIndexLabel(rightIndex);
    }

    /// <summary>
    /// Finds the right option by its letter, text or number.
    /// </summary>
    private int FindOption(List<List<ContentItem>> options, string answer)
    {
        var index = Array.FindIndex(optionLabels, label => label.Equals(answer, StringComparison.OrdinalIgnoreCase));

        if (index >= 0 && index < options.Count)
        {
            return index;
        }

        index = options.FindIndex(option => option.Any(item => item.Value.Equals(answer, StringComparison.OrdinalIgnoreCase)));

        if (index >= 0)
        {
            return index;
        }

        var label = GetLatinLabel(answer);
        index = Enumerable.Range(0, options.Count).Select(IndexLabelHelper.GetIndexLabel).ToList().IndexOf(label);

        return index >= 0
            ? index
            : int.TryParse(answer, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number > 0 && number <= options.Count ? number - 1 : -1;
    }

    /// <summary>
    /// Replaces Russian letters which look like Latin ones: "А", "В", "С" are easily typed instead of "A", "B", "C".
    /// </summary>
    private static string GetLatinLabel(string answer) => answer.ToUpperInvariant() switch
    {
        "А" => "A",
        "В" => "B",
        "С" => "C",
        "Е" => "E",
        "Н" => "H",
        var label => label
    };

    #endregion
}
