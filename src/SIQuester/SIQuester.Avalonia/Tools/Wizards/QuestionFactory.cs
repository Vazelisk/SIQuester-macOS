using SIPackages;
using SIPackages.Core;
using System.Globalization;

namespace SIQuester.Mac.Tools.Wizards;

/// <summary>
/// Creates parts of questions.
/// </summary>
internal static class QuestionFactory
{
    /// <summary>
    /// Sets the question type and adds parameters which are required by this type.
    /// </summary>
    /// <remarks>
    /// Parameters are the same as those created by the editor when the type is changed.
    /// </remarks>
    public static void SetType(Question question, string type)
    {
        question.TypeName = type;

        if (type is QuestionTypes.Secret or QuestionTypes.SecretPublicPrice)
        {
            question.Parameters.TryAdd(QuestionParameterNames.Theme, new StepParameter());
        }

        if (type is QuestionTypes.Secret or QuestionTypes.SecretPublicPrice or QuestionTypes.SecretNoQuestion)
        {
            question.Parameters.TryAdd(QuestionParameterNames.Price, CreateNumberSet(new NumberSet()));
            question.Parameters.TryAdd(QuestionParameterNames.SelectionMode, CreateSimple(StepParameterValues.SetAnswererSelect_ExceptCurrent));
        }
    }

    public static StepParameter CreateSimple(string value) => new() { SimpleValue = value };

    public static StepParameter CreateSimple(int value) => CreateSimple(value.ToString(CultureInfo.InvariantCulture));

    public static StepParameter CreateNumberSet(NumberSet value) => new() { Type = StepParameterTypes.NumberSet, NumberSetValue = value };

    public static StepParameter CreateContent(List<ContentItem> items) => new() { Type = StepParameterTypes.Content, ContentValue = items };

    public static ContentItem CreateText(string value) => new() { Type = ContentTypes.Text, Value = value };

    /// <summary>
    /// Creates a content item for a file of the package.
    /// </summary>
    public static ContentItem CreateFile(DraftMediaFile file, TimeSpan duration = default) => new()
    {
        Type = file.Source.ContentType,
        Value = file.Name,
        IsRef = true,
        Placement = file.Source.ContentType == ContentTypes.Audio ? ContentPlacements.Background : ContentPlacements.Screen,
        Duration = duration,
    };
}
