using SIPackages;
using SIPackages.Core;
using SIPackages.Helpers;
using SIQuester.Mac.Tools.Wizards;
using SIQuester.ViewModel.Properties;
using System.Globalization;

namespace SIQuester.Mac.Views.Workspaces.NewPackage;

/// <summary>
/// Describes rounds, themes and prices of a package to be created.
/// </summary>
/// <remarks>
/// Extends the parameters of the original wizard: the number of themes can be different in every round.
/// </remarks>
public sealed record PackageLayout
{
    /// <summary>
    /// Number of themes in every table round.
    /// </summary>
    public required IReadOnlyList<int> RoundThemes { get; init; }

    /// <summary>
    /// Number of questions in a theme.
    /// </summary>
    public required int QuestionCount { get; init; }

    /// <summary>
    /// Price of the first question of the first round.
    /// </summary>
    public required int BasePrice { get; init; }

    public bool HasFinal { get; init; }

    public int FinalThemeCount { get; init; }

    /// <summary>
    /// Rounds and themes get names like in the wizard: "1-й раунд", "Тема 1". Themes of other packages are named by the author.
    /// </summary>
    public bool HasNames { get; init; }

    /// <summary>
    /// Classic game: the same as the standard package of the original editor.
    /// </summary>
    public static PackageLayout Classic { get; } = new() { RoundThemes = [6, 6, 6], QuestionCount = 5, BasePrice = 100, HasFinal = true, FinalThemeCount = 7 };

    /// <summary>
    /// "Guess by frames": four rounds with four questions in a theme and without a final.
    /// </summary>
    public static PackageLayout Frames { get; } = new() { RoundThemes = [6, 6, 5, 5], QuestionCount = 4, BasePrice = 100, FinalThemeCount = 7, HasNames = true };

    public static PackageLayout SingleRound { get; } = new() { RoundThemes = [6], QuestionCount = 5, BasePrice = 100, FinalThemeCount = 7 };

    public int TotalRounds => RoundThemes.Count + (HasFinal ? 1 : 0);

    public int TotalThemes => RoundThemes.Sum() + (HasFinal ? FinalThemeCount : 0);

    public int TotalQuestions => RoundThemes.Sum() * QuestionCount + (HasFinal ? FinalThemeCount : 0);

    /// <summary>
    /// Gets prices of questions in a round.
    /// </summary>
    /// <param name="roundIndex">Round index starting from zero.</param>
    public IEnumerable<int> GetPrices(int roundIndex) => Enumerable.Range(1, QuestionCount).Select(number => BasePrice * (roundIndex + 1) * number);

    /// <summary>
    /// Gets the name of a round.
    /// </summary>
    /// <param name="roundIndex">Round index starting from zero.</param>
    public string GetRoundName(int roundIndex) => Format(HasNames ? StructureOptions.DefaultRoundTemplate : StructureOptions.NumberPlace, roundIndex + 1);

    private static string Format(string template, int number) => template.Replace(StructureOptions.NumberPlace, number.ToString(CultureInfo.InvariantCulture));

    /// <summary>
    /// Adds rounds, themes and empty questions to the package.
    /// </summary>
    public void Fill(Package package)
    {
        var themeNumber = 0;

        for (var i = 0; i < RoundThemes.Count; i++)
        {
            var round = package.CreateRound(RoundTypes.Standart, GetRoundName(i));

            for (var j = 0; j < RoundThemes[i]; j++)
            {
                var theme = round.CreateTheme(HasNames ? Format(StructureOptions.DefaultThemeTemplate, ++themeNumber) : null);

                foreach (var price in GetPrices(i))
                {
                    theme.CreateQuestion(price);
                }
            }
        }

        if (!HasFinal)
        {
            return;
        }

        var final = package.CreateRound(RoundTypes.Final, Resources.FinalName);

        for (var i = 0; i < FinalThemeCount; i++)
        {
            final.CreateTheme(null).CreateQuestion(0);
        }
    }
}
