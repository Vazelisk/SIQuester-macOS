using SIPackages;
using SIPackages.Core;
using SIQuester.ViewModel;
using System.Globalization;

namespace SIQuester.Mac.Views.Editors;

/// <summary>
/// Reads and changes parameters of a question.
/// </summary>
internal static class QuestionParameters
{
    /// <summary>
    /// Finds a parameter.
    /// </summary>
    public static StepParameterViewModel? Find(QuestionViewModel question, string key) =>
        question.Parameters.FirstOrDefault(parameter => parameter.Key == key).Value;

    /// <summary>
    /// Gets a document which contains the question. Null when the question has been removed.
    /// </summary>
    public static QDocument? GetDocument(QuestionViewModel question) => question.OwnerTheme?.OwnerRound?.OwnerPackage?.Document;

    /// <summary>
    /// Makes several changes as a single undo step.
    /// </summary>
    public static void Change(QuestionViewModel question, Action change)
    {
        if (GetDocument(question) is { } document)
        {
            document.OperationsManager.RecordComplexChange(change);
        }
    }

    /// <summary>
    /// Describes a content item by a single line: a text or a type with a file name.
    /// </summary>
    public static string Describe(ContentItem item) => item.Type == ContentTypes.Text ? item.Value : $"{ContentMenus.GetTypeName(item.Type)}: {item.Value}";

    /// <summary>
    /// Describes a parameter of any type.
    /// </summary>
    public static string Describe(StepParameter parameter) => parameter switch
    {
        { ContentValue: { } content } => string.Join(", ", content.Select(Describe)),
        { GroupValue: { } group } => string.Join("; ", group.Select(item => $"{item.Key}: {Describe(item.Value)}")),
        { NumberSetValue: { } numbers } => numbers.ToString(),
        _ => parameter.SimpleValue
    };

    /// <summary>
    /// Sets a value of a simple parameter. Creates the parameter when it is necessary.
    /// </summary>
    public static void SetSimpleValue(QuestionViewModel question, string key, string value)
    {
        if (Find(question, key) is { } parameter)
        {
            parameter.Model.SimpleValue = value;
        }
        else
        {
            question.Parameters.AddParameter(key, new StepParameterViewModel(question, new StepParameter { Type = StepParameterTypes.Simple, SimpleValue = value }));
        }
    }

    /// <summary>
    /// Removes a parameter.
    /// </summary>
    public static void Remove(QuestionViewModel question, string key)
    {
        for (var i = 0; i < question.Parameters.Count; i++)
        {
            if (question.Parameters[i].Key == key)
            {
                question.Parameters.RemoveAt(i);
                return;
            }
        }
    }

    /// <summary>
    /// Gets the first right answer: numeric, point and selection answers consist of a single value.
    /// </summary>
    public static string GetAnswer(QuestionViewModel question) => question.Right.FirstOrDefault() ?? "";

    public static void SetAnswer(QuestionViewModel question, string value)
    {
        if (question.Right.Count == 0)
        {
            question.Right.Add(value);
        }
        else if (question.Right[0] != value)
        {
            question.Right[0] = value;
        }
    }

    /// <summary>
    /// Gets a numeric answer. Returns false when the package contains something else.
    /// </summary>
    /// <remarks>
    /// View models of the shared code use the culture of the system, and in some cultures the minus sign is a different character.
    /// </remarks>
    public static bool TryGetNumber(QuestionViewModel question, out int number) =>
        int.TryParse(GetAnswer(question), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out number);

    public static void SetNumber(QuestionViewModel question, int number) => SetAnswer(question, number.ToString(CultureInfo.InvariantCulture));

    /// <summary>
    /// Gets an allowed deviation of a numeric answer or of a point.
    /// </summary>
    public static double GetDeviation(QuestionViewModel question) =>
        double.TryParse(Find(question, QuestionParameterNames.AnswerDeviation)?.Model.SimpleValue, NumberStyles.Float, CultureInfo.InvariantCulture, out var deviation) ? deviation : 0;

    public static void SetDeviation(QuestionViewModel question, double deviation) =>
        SetSimpleValue(question, QuestionParameterNames.AnswerDeviation, deviation.ToString(CultureInfo.InvariantCulture));
}
