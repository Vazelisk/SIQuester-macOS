using SIPackages;
using SIPackages.Core;
using SIQuester.Model;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Services.Editing;

/// <summary>
/// Recalculates question prices after items are moved. Follows the rules of the original editor.
/// </summary>
internal static class QuestionPrices
{
    /// <summary>
    /// Gets prices of the theme. Empty questions are skipped: they have no price.
    /// </summary>
    public static int[] Capture(ThemeViewModel theme) =>
        [.. theme.Questions.Select(question => question.Model.Price).Where(price => price != Question.InvalidPrice)];

    /// <summary>
    /// Assigns prices to questions by their positions: questions move, prices stay. An additional question continues the progression.
    /// </summary>
    public static void Restore(ThemeViewModel theme, IReadOnlyList<int> prices)
    {
        var assigned = new List<int>();

        foreach (var question in theme.Questions)
        {
            if (question.Model.Price == Question.InvalidPrice)
            {
                continue;
            }

            int price;

            if (assigned.Count < prices.Count)
            {
                price = prices[assigned.Count];
            }
            else if (assigned.Count == 0)
            {
                price = AppSettings.Default.QuestionBase;
            }
            else if (assigned.Count == 1)
            {
                price = 2 * assigned[0];
            }
            else
            {
                var step = assigned[^1] - assigned[^2];
                price = step > 0 ? assigned[^1] + step : assigned[^1];
            }

            question.Model.Price = price;
            assigned.Add(price);
        }
    }

    /// <summary>
    /// Gets prices of all places inside the owner: of rounds in a package or of themes in a round. A place contains prices of its themes.
    /// Final rounds are skipped: their questions have no usual prices.
    /// </summary>
    public static int[][][] CapturePlaces(IItemViewModel owner) => [.. GetPlaces(owner).Select(themes => (int[][])[.. themes.Select(Capture)])];

    /// <summary>
    /// Assigns prices to rounds or themes by their positions: they have changed their order, but the first place must cost the same as before.
    /// </summary>
    public static void RestorePlaces(IItemViewModel owner, int[][][] places)
    {
        foreach (var (index, themes) in GetPlaces(owner).Index())
        {
            foreach (var (themeIndex, theme) in themes.Index())
            {
                if (places[index].Length > 0)
                {
                    Restore(theme, places[index][Math.Min(themeIndex, places[index].Length - 1)]);
                }
            }
        }
    }

    private static IEnumerable<IReadOnlyList<ThemeViewModel>> GetPlaces(IItemViewModel owner) => owner switch
    {
        PackageViewModel package => package.Rounds.Where(round => round.Model.Type != RoundTypes.Final).Select(round => round.Themes),
        RoundViewModel round => round.Themes.Select(theme => (IReadOnlyList<ThemeViewModel>)[theme]),
        _ => []
    };

    /// <summary>
    /// Assigns standard prices to the theme: they depend on the round number. Themes of the final round and empty questions are not changed.
    /// </summary>
    public static void SetStandard(ThemeViewModel theme)
    {
        if (theme.OwnerRound is not { OwnerPackage: { } package } round || round.Model.Type == RoundTypes.Final)
        {
            return;
        }

        var basePrice = (package.Rounds.IndexOf(round) + 1) * AppSettings.Default.QuestionBase;

        for (var i = 0; i < theme.Questions.Count; i++)
        {
            if (theme.Questions[i].Model.Price != Question.InvalidPrice)
            {
                theme.Questions[i].Model.Price = basePrice * (i + 1);
            }
        }
    }
}
