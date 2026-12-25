using Avalonia.Data.Converters;
using Avalonia.Media;
using SIPackages.Core;
using SIQuester.Mac.Helpers;
using SIQuester.Model;
using SIQuester.Properties;
using SIQuester.ViewModel.Model;

namespace SIQuester.Mac.Services;

/// <summary>
/// Localized lists of values used in packages. Created once: the interface language is changed only after a restart.
/// </summary>
public static class OptionLists
{
    /// <summary>
    /// Round types.
    /// </summary>
    public static IReadOnlyDictionary<string, string> RoundTypes { get; } = new Dictionary<string, string>
    {
        [SIPackages.Core.RoundTypes.Standart] = Resources.Table,
        [SIPackages.Core.RoundTypes.Final] = Resources.ThemeList,
    };

    /// <summary>
    /// Question types. The empty key is the default type of the round.
    /// </summary>
    public static IReadOnlyDictionary<string, string> QuestionTypes { get; } = CreateQuestionTypes();

    private static Dictionary<string, string> CreateQuestionTypes()
    {
        var names = new QuestionTypesNamesNew();
        var result = new Dictionary<string, string> { [SIPackages.Core.QuestionTypes.Default] = Loc.T("По умолчанию", "Default") };

        foreach (var (key, value) in names)
        {
            if (key.Length > 0)
            {
                result[key] = value;
            }
        }

        return result;
    }

    /// <summary>
    /// Answer types.
    /// </summary>
    public static IReadOnlyDictionary<string, string> AnswerTypes { get; } = new Dictionary<string, string>
    {
        [StepParameterValues.SetAnswerTypeType_Text] = Resources.SetAnswerTypeType_Text,
        [StepParameterValues.SetAnswerTypeType_Select] = Resources.SetAnswerTypeType_Select,
        [StepParameterValues.SetAnswerTypeType_Number] = Resources.SetAnswerTypeType_Number,
        [StepParameterValues.SetAnswerTypeType_Point] = Resources.SetAnswerTypeType_Point,
        [StepParameterValues.SetAnswerTypeType_ManagedByClient] = Resources.SetAnswerTypeType_ManagedByClient,
    };

    /// <summary>
    /// Modes of giving away a secret question.
    /// </summary>
    public static IReadOnlyDictionary<string, string> SelectionModes { get; } = new Dictionary<string, string>
    {
        [StepParameterValues.SetAnswererSelect_Any] = Resources.SetAnswererSelect_Any,
        [StepParameterValues.SetAnswererSelect_ExceptCurrent] = Resources.SetAnswererSelect_ExceptCurrent,
    };

    /// <summary>
    /// Modes of a number set (price of a secret question). Keys are names of <see cref="NumberSetMode" /> values.
    /// </summary>
    public static IReadOnlyDictionary<string, string> NumberSetModes { get; } = new Dictionary<string, string>
    {
        [nameof(NumberSetMode.FixedValue)] = Resources.NumberSetModeFixedValue,
        [nameof(NumberSetMode.MinimumOrMaximumInRound)] = Resources.NumberSetModeMinimumOrMaximumInRound,
        [nameof(NumberSetMode.Range)] = Resources.NumberSetModeRange,
        [nameof(NumberSetMode.RangeWithStep)] = Resources.NumberSetModeRangeWithStep,
    };

    /// <summary>
    /// Names of question parameters.
    /// </summary>
    public static IReadOnlyDictionary<string, string> ParameterNames { get; } = new Dictionary<string, string>
    {
        [QuestionParameterNames.Question] = Resources.Question,
        [QuestionParameterNames.Answer] = Resources.Answer,
        [QuestionParameterNames.Theme] = Resources.Theme,
        [QuestionParameterNames.Price] = Resources.Price,
        [QuestionParameterNames.SelectionMode] = Resources.SelectionMode,
        [QuestionParameterNames.AnswerType] = Resources.AnswerType,
        [QuestionParameterNames.AnswerOptions] = Resources.AnswerOptions,
        [QuestionParameterNames.AnswerDuration] = Resources.AnswerDuration,
        [QuestionParameterNames.AnswerDeviation] = Resources.AnswerDeviation,
        [QuestionParameterNames.CompletionMode] = Loc.T("Режим завершения", "Completion mode"),
    };

    /// <summary>
    /// Package languages.
    /// </summary>
    public static IReadOnlyDictionary<string, string> Languages { get; } = new Dictionary<string, string>
    {
        ["ru-RU"] = "Русский",
        ["en-US"] = "English",
        ["sr-RS"] = "Srpski",
        ["uz"] = "O'zbek",
        ["other"] = Resources.OtherLanguage,
    };

    /// <summary>
    /// Media types: content type and name.
    /// </summary>
    public static IReadOnlyDictionary<string, string> MediaTypes { get; } = new Dictionary<string, string>
    {
        [ContentTypes.Image] = ViewModel.Properties.Resources.Image,
        [ContentTypes.Audio] = ViewModel.Properties.Resources.Audio,
        [ContentTypes.Video] = ViewModel.Properties.Resources.Video,
        [ContentTypes.Html] = "HTML",
    };

    /// <summary>
    /// Gets the name of a value or the value itself if it is unknown.
    /// </summary>
    public static string GetName(IReadOnlyDictionary<string, string> list, string? key) => key != null && list.TryGetValue(key, out var name) ? name : key ?? "";

    /// <summary>
    /// Question type to its name.
    /// </summary>
    public static IValueConverter QuestionTypeName { get; } = new FuncValueConverter<string?, string>(type => GetName(QuestionTypes, type));

    /// <summary>
    /// Parameter key to its name.
    /// </summary>
    public static IValueConverter ParameterName { get; } = new FuncValueConverter<string?, string>(key => GetName(ParameterNames, key));

    /// <summary>
    /// Gets a colour of a question price in the table. Null means the default text colour.
    /// </summary>
    public static IBrush? GetQuestionTypeBrush(string? type) => type switch
    {
        SIPackages.Core.QuestionTypes.Stake => StakeBrush,
        SIPackages.Core.QuestionTypes.Secret or SIPackages.Core.QuestionTypes.SecretPublicPrice or SIPackages.Core.QuestionTypes.SecretNoQuestion => SecretBrush,
        SIPackages.Core.QuestionTypes.NoRisk => NoRiskBrush,
        SIPackages.Core.QuestionTypes.ForAll => ForAllBrush,
        SIPackages.Core.QuestionTypes.StakeAll => StakeAllBrush,
        _ => null
    };

    private static readonly IBrush StakeBrush = Brush.Parse("#FF3A00");
    private static readonly IBrush SecretBrush = Brush.Parse("#B900FF");
    private static readonly IBrush NoRiskBrush = Brush.Parse("#00B900");
    private static readonly IBrush ForAllBrush = Brush.Parse("#FFA500");
    private static readonly IBrush StakeAllBrush = Brush.Parse("#48D1CC");
}
