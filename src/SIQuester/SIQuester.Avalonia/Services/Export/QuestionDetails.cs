using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Views.Player;
using SIQuester.Properties;

namespace SIQuester.Mac.Services.Export;

/// <summary>
/// Describes parts of a question which are not a text: its type, settings, files and answer options.
/// </summary>
internal static class QuestionDetails
{
    /// <summary>
    /// Gets the name of a special question type or an empty string.
    /// </summary>
    public static string GetTypeName(string type) => type switch
    {
        QuestionTypes.Default or QuestionTypes.Simple => "",
        QuestionTypes.SecretPublicPrice => OptionLists.GetName(OptionLists.QuestionTypes, QuestionTypes.Secret),
        QuestionTypes.SecretNoQuestion => Resources.SecretNoQuestion,
        _ => OptionLists.GetName(OptionLists.QuestionTypes, type)
    };

    /// <summary>
    /// Gets the type and settings of the question in one line: "[С секретом. Тема: Кино. Стоимость: 500]". Usual questions have an empty description.
    /// </summary>
    public static string GetDescription(Question question)
    {
        var text = string.Join(". ", new[] { GetTypeName(question.TypeName) }.Concat(GetSettings(question)).Where(part => part.Length > 0));
        return text.Length > 0 ? $"[{text}]" : "";
    }

    /// <summary>
    /// Gets settings of the question: "Стоимость: 500".
    /// </summary>
    public static IEnumerable<string> GetSettings(Question question) => question.Parameters.Select(item => GetSetting(item.Key, item.Value)).Where(text => text.Length > 0);

    private static string GetSetting(string name, StepParameter parameter)
    {
        if (name is QuestionParameterNames.Question or QuestionParameterNames.Answer or QuestionParameterNames.AnswerOptions)
        {
            return "";
        }

        var value = name switch
        {
            QuestionParameterNames.SelectionMode => OptionLists.GetName(OptionLists.SelectionModes, parameter.SimpleValue),
            QuestionParameterNames.AnswerType => OptionLists.GetName(OptionLists.AnswerTypes, parameter.SimpleValue),
            QuestionParameterNames.CompletionMode when parameter.SimpleValue == StepParameterValues.AskAnswerCompletionMode_FirstCorrect =>
                Loc.T("до первого правильного ответа", "till the first right answer"),
            _ when parameter.NumberSetValue != null => PlayTimeline.GetPriceText(parameter.NumberSetValue),
            _ => parameter.SimpleValue
        };

        return string.IsNullOrEmpty(value) ? "" : $"{OptionLists.GetName(OptionLists.ParameterNames, name)}: {value}";
    }

    /// <summary>
    /// Gets answer options: "A. Москва".
    /// </summary>
    public static IEnumerable<string> GetOptions(Question question) =>
        question.Parameters.TryGetValue(QuestionParameterNames.AnswerOptions, out var options) && options.GroupValue != null
            ? options.GroupValue.Select(option => $"{option.Key}. {GetOptionText(option.Value)}")
            : [];

    private static string GetOptionText(StepParameter option) => option.ContentValue?.FirstOrDefault() switch
    {
        null => "",
        { Type: ContentTypes.Text } item => item.Value,
        var item => $"[{GetMediaName(item.Type)}: {item.Value}]"
    };

    /// <summary>
    /// Gets names of files shown in the question or in its answer: "[Изображение: 1.jpg, 2.jpg]". Media of different types are separated.
    /// </summary>
    public static string GetFiles(Question question, string parameterName)
    {
        var groups = GetMedia(question, parameterName).GroupBy(item => item.Type);
        return string.Join(' ', groups.Select(group => $"[{GetMediaName(group.Key)}: {string.Join(", ", group.Select(item => item.Value))}]"));
    }

    /// <summary>
    /// Gets numbers of files shown in the question: "[Изображение: 2]". One line for every media type.
    /// </summary>
    public static IEnumerable<string> GetFileCounts(Question question) => GetMedia(question, QuestionParameterNames.Question)
        .GroupBy(item => item.Type)
        .Select(group => $"[{GetMediaName(group.Key)}{(group.Count() > 1 ? $": {group.Count()}" : "")}]");

    private static IEnumerable<ContentItem> GetMedia(Question question, string parameterName) =>
        question.Parameters.TryGetValue(parameterName, out var parameter) && parameter.ContentValue != null ? parameter.ContentValue.Where(item => item.Type != ContentTypes.Text) : [];

    private static string GetMediaName(string type) => OptionLists.GetName(OptionLists.MediaTypes, type);
}
