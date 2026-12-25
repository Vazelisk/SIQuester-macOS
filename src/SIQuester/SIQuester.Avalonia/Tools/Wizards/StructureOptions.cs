using SIQuester.Mac.Helpers;

namespace SIQuester.Mac.Tools.Wizards;

/// <summary>
/// Defines how questions are divided into themes and rounds and how prices are calculated.
/// </summary>
internal sealed record StructureOptions
{
    /// <summary>
    /// Place in a name template which is replaced with a number.
    /// </summary>
    public const string NumberPlace = "{n}";

    /// <summary>
    /// Place in a theme template which is replaced with the round number.
    /// </summary>
    public const string RoundPlace = "{r}";

    /// <summary>
    /// Use themes given by the source: names of folders or a table column.
    /// </summary>
    public bool UseSourceThemes { get; init; } = true;

    /// <summary>
    /// Use rounds given by the source.
    /// </summary>
    public bool UseSourceRounds { get; init; } = true;

    /// <summary>
    /// Number of questions in a theme. Zero means the most suitable number.
    /// </summary>
    public int QuestionsPerTheme { get; init; }

    /// <summary>
    /// Number of rounds. Themes are distributed evenly. Zero means the most suitable number.
    /// </summary>
    public int RoundCount { get; init; }

    /// <summary>
    /// Number of themes in every round. Used instead of <see cref="RoundCount" />.
    /// </summary>
    public IReadOnlyList<int>? ThemesPerRound { get; init; }

    /// <summary>
    /// Number of the last questions which make up the final round: every question is a separate theme.
    /// </summary>
    public int FinalQuestionCount { get; init; }

    public string ThemeTemplate { get; init; } = DefaultThemeTemplate;

    public string RoundTemplate { get; init; } = DefaultRoundTemplate;

    /// <summary>
    /// Numbers continue numbering of an existing package.
    /// </summary>
    public int FirstThemeNumber { get; init; } = 1;

    /// <inheritdoc cref="FirstThemeNumber" />
    public int FirstRoundNumber { get; init; } = 1;

    /// <summary>
    /// Order of questions. Null keeps the order of the source.
    /// </summary>
    public int? ShuffleSeed { get; init; }

    /// <summary>
    /// Price of the first question in a theme.
    /// </summary>
    public int BasePrice { get; init; } = 100;

    /// <summary>
    /// Price difference between questions of a theme.
    /// </summary>
    public int PriceStep { get; init; } = 100;

    /// <summary>
    /// Multiply prices by the round number: 100, 200... in the first round, 200, 400... in the second one.
    /// </summary>
    public bool MultiplyByRound { get; init; } = true;

    public static string DefaultThemeTemplate => Loc.T("Тема {n}", "Theme {n}");

    public static string DefaultRoundTemplate => Loc.T("{n}-й раунд", "Round {n}");

    /// <summary>
    /// Calculates a question price.
    /// </summary>
    /// <param name="roundNumber">Number of the round starting from 1.</param>
    /// <param name="index">Index of the question in its theme starting from 0.</param>
    public int GetPrice(int roundNumber, int index) =>
        (int)Math.Clamp((BasePrice + (long)PriceStep * index) * (MultiplyByRound ? roundNumber : 1), 0, int.MaxValue);
}
