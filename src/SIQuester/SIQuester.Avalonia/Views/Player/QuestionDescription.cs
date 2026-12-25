using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services;
using SIQuester.Properties;
using SIQuester.ViewModel;
using System.Globalization;

namespace SIQuester.Mac.Views.Player;

/// <summary>
/// Describes a question to the author: its place in the package and settings which are not visible on the board.
/// </summary>
internal static class QuestionDescription
{
    /// <summary>
    /// Gets the theme name and the price: this text is shown at the top of the board as in the game.
    /// </summary>
    public static string GetCaption(QuestionViewModel question)
    {
        var theme = question.OwnerTheme?.Model.Name ?? "";
        var hasPrice = question.Model.Price != Question.InvalidPrice && question.OwnerTheme?.OwnerRound?.Model.Type != RoundTypes.Final;

        return !hasPrice ? theme : theme.Length == 0 ? question.Model.Price.ToString(CultureInfo.CurrentUICulture) : $"{theme}, {question.Model.Price}";
    }

    /// <summary>
    /// Gets the round, the theme, the price, the type of the question and settings of its answer.
    /// </summary>
    /// <param name="question">Question to describe.</param>
    /// <param name="defaultType">Type of round questions which have no explicit type.</param>
    public static string GetText(QuestionViewModel question, string defaultType)
    {
        var parts = new List<string>
        {
            question.OwnerTheme?.OwnerRound?.Model.Name ?? "",
            GetCaption(question),
            OptionLists.GetName(OptionLists.QuestionTypes, question.TypeName.Length > 0 ? question.TypeName : defaultType),
            GetAnswerType(question.Model.Parameters),
            GetAnswerTime(question.Model.Parameters),
        };

        return string.Join(" · ", parts.Where(part => part.Length > 0));
    }

    private static string GetAnswerType(StepParameters parameters)
    {
        if (!parameters.TryGetValue(QuestionParameterNames.AnswerType, out var type) || string.IsNullOrEmpty(type.SimpleValue))
        {
            return "";
        }

        var text = $"{Resources.Answer}: {OptionLists.GetName(OptionLists.AnswerTypes, type.SimpleValue)}";

        return parameters.TryGetValue(QuestionParameterNames.AnswerDeviation, out var deviation) && deviation.SimpleValue is { Length: > 0 } value and not "0"
            ? $"{text} ± {value}"
            : text;
    }

    private static string GetAnswerTime(StepParameters parameters) =>
        parameters.TryGetValue(QuestionParameterNames.AnswerDuration, out var duration) && int.TryParse(duration.SimpleValue, CultureInfo.InvariantCulture, out var seconds) && seconds > 0
            ? $"{Loc.T("Время на ответ", "Answer time")}: {seconds} {Loc.T("с", "s")}"
            : "";
}
