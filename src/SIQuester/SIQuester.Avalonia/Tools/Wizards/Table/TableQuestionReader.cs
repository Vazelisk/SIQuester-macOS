using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Helpers;

namespace SIQuester.Mac.Tools.Wizards.Table;

/// <summary>
/// Creates a question from a table row: type, content and parameters. Answers are read by <see cref="TableAnswerReader" />.
/// </summary>
/// <param name="media">Media files.</param>
/// <param name="answers">Reader of answers.</param>
/// <param name="imageDuration">Duration of pictures which have no duration in the table.</param>
internal sealed class TableQuestionReader(TableMedia media, TableAnswerReader answers, TimeSpan imageDuration)
{
    /// <summary>
    /// Columns which describe a question. A row without them and without a price describes a theme, a round or the package.
    /// </summary>
    private static readonly TableColumnKind[] ContentKinds =
    [
        TableColumnKind.Question,
        TableColumnKind.Files,
        TableColumnKind.Image,
        TableColumnKind.Audio,
        TableColumnKind.Video,
        TableColumnKind.Option,
        TableColumnKind.Answer,
        TableColumnKind.WrongAnswers,
        TableColumnKind.AnswerContent,
    ];

    /// <summary>
    /// Does the row contain a question.
    /// </summary>
    public static bool IsQuestion(TableRow row) => row.Has(TableColumnKind.Price) || ContentKinds.Any(row.Has);

    /// <summary>
    /// Creates a question. Its information (authors, comments) is not read.
    /// </summary>
    /// <param name="row">Row with the question.</param>
    /// <param name="hasPrice">Is the price written in the table.</param>
    public Question Read(TableRow row, out bool hasPrice)
    {
        var model = new Question();
        hasPrice = ReadPrice(row, model);

        if (model.Price == Question.InvalidPrice && !ContentKinds.Any(row.Has))
        {
            return model; // Empty cell of the game table
        }

        ReadType(row, model);
        ReadContent(row, model);
        answers.Read(row, model);
        ReadParameters(row, model);
        return model;
    }

    private static bool ReadPrice(TableRow row, Question model)
    {
        var text = row.Get(TableColumnKind.Price);

        if (text.Length == 0)
        {
            return false;
        }

        if (!CellFormats.TryParsePrice(text, out var price))
        {
            row.AddError(Loc.T($"неверная цена «{text}»", $"wrong price \"{text}\""));
            return false;
        }

        model.Price = price;
        return true;
    }

    #region Type

    private static void ReadType(TableRow row, Question model)
    {
        if (row.Has(TableColumnKind.QuestionType))
        {
            // An unknown type is kept: the package check reports it until it is corrected
            var type = ReadName(row, TableColumnKind.QuestionType, NamedValues.QuestionTypes, Loc.T("неизвестный тип вопроса", "unknown question type"));
            QuestionFactory.SetType(model, type ?? row.Get(TableColumnKind.QuestionType));
        }

        if (row.Has(TableColumnKind.SecretTheme))
        {
            model.Parameters[QuestionParameterNames.Theme] = QuestionFactory.CreateSimple(CellFormats.NormalizeName(row.Get(TableColumnKind.SecretTheme)));
        }

        if (row.Has(TableColumnKind.SecretPrice))
        {
            ReadSecretPrice(row, model);
        }

        if (row.Has(TableColumnKind.SelectionMode)
            && ReadName(row, TableColumnKind.SelectionMode, NamedValues.SelectionModes, Loc.T("неизвестный режим передачи", "unknown selection mode")) is { } mode)
        {
            model.Parameters[QuestionParameterNames.SelectionMode] = QuestionFactory.CreateSimple(mode);
        }
    }

    private static void ReadSecretPrice(TableRow row, Question model)
    {
        var text = row.Get(TableColumnKind.SecretPrice);

        if (CellFormats.IsOwnPrice(text))
        {
            model.Parameters.Remove(QuestionParameterNames.Price);
        }
        else if (CellFormats.TryParseNumberSet(text, out var numberSet))
        {
            model.Parameters[QuestionParameterNames.Price] = QuestionFactory.CreateNumberSet(numberSet);
        }
        else
        {
            row.AddError(Loc.T($"неверная стоимость секрета «{text}»", $"wrong secret price \"{text}\""));
        }
    }

    /// <summary>
    /// Reads a value which is stored in packages as a key.
    /// </summary>
    /// <returns>Key or null if the text is a misprint.</returns>
    internal static string? ReadName(TableRow row, TableColumnKind kind, NamedValues values, string error)
    {
        var text = row.Get(kind);

        if (values.TryGetKey(text) is { } key)
        {
            return key;
        }

        var message = Loc.T($"{error} «{text}»", $"{error} \"{text}\"");

        // Packages can contain values unknown to the editor. They look like identifiers, anything else is a misprint
        if (text.All(char.IsAsciiLetterOrDigit))
        {
            row.AddWarning(message);
            return text;
        }

        row.AddError(message);
        return null;
    }

    #endregion

    #region Content

    private void ReadContent(TableRow row, Question model)
    {
        var content = row.GetAll(TableColumnKind.Question).SelectMany(text => media.Read(row, text, false)).ToList();
        var files = new List<ContentItem>();

        foreach (var (index, kind) in row.Kinds.Index())
        {
            if (row.GetCell(index) is { Length: > 0 } cell && IsFileColumn(kind, out var contentType))
            {
                files.AddRange(media.ReadFiles(row, cell, contentType));
            }
        }

        SetDurations(row, files);
        content.AddRange(files);

        if (content.Count == 0 && model.TypeName != QuestionTypes.SecretNoQuestion)
        {
            row.AddWarning(Loc.T("нет текста вопроса", "no question text"));
            content.Add(QuestionFactory.CreateText(""));
        }

        if (content.Count > 0)
        {
            model.Parameters[QuestionParameterNames.Question] = QuestionFactory.CreateContent(content);
        }

        if (row.Get(TableColumnKind.AnswerContent) is { Length: > 0 } answer)
        {
            model.Parameters[QuestionParameterNames.Answer] = QuestionFactory.CreateContent(media.Read(row, answer, true));
        }
    }

    /// <param name="kind">Column kind.</param>
    /// <param name="contentType">Content type of files or null if any file can be written in the column.</param>
    private static bool IsFileColumn(TableColumnKind kind, out string? contentType)
    {
        contentType = kind switch
        {
            TableColumnKind.Image => ContentTypes.Image,
            TableColumnKind.Audio => ContentTypes.Audio,
            TableColumnKind.Video => ContentTypes.Video,
            _ => null
        };

        return contentType != null || kind == TableColumnKind.Files;
    }

    private void SetDurations(TableRow row, List<ContentItem> files)
    {
        var text = row.Get(TableColumnKind.Duration);

        if (!CellFormats.TryParseDurations(text, out var durations))
        {
            row.AddError(Loc.T($"неверная длительность «{text}»", $"wrong duration \"{text}\""));
            return;
        }

        if (durations.Count > 1)
        {
            foreach (var (index, file) in files.Index())
            {
                file.Duration = durations[Math.Min(index, durations.Count - 1)];
            }

            return;
        }

        // One value belongs to pictures. Sound and video are played completely if there are pictures too
        var images = files.Where(file => file.Type == ContentTypes.Image).ToArray();
        var value = durations.Count == 1 ? durations[0] : imageDuration;

        foreach (var file in images.Length > 0 || durations.Count == 0 ? images : [.. files])
        {
            // The duration can be already set by a tag
            file.Duration = file.Duration > TimeSpan.Zero ? file.Duration : value;
        }
    }

    #endregion

    /// <summary>
    /// Reads parameters which have no columns: "completionMode=firstCorrect".
    /// </summary>
    private static void ReadParameters(TableRow row, Question model)
    {
        foreach (var (name, value) in ReadPairs(row))
        {
            model.Parameters[name] = QuestionFactory.CreateSimple(value);
        }
    }

    /// <summary>
    /// Reads lines "name=value".
    /// </summary>
    internal static List<(string Name, string Value)> ReadPairs(TableRow row)
    {
        var result = new List<(string, string)>();

        foreach (var line in row.GetAll(TableColumnKind.Parameters).SelectMany(cell => cell.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)))
        {
            var index = line.IndexOf('=');

            if (index > 0)
            {
                result.Add((line[..index].Trim(), line[(index + 1)..].Trim()));
            }
            else
            {
                row.AddWarning(Loc.T($"параметр «{line}» должен иметь вид «имя=значение»", $"parameter \"{line}\" must look like \"name=value\""));
            }
        }

        return result;
    }
}
