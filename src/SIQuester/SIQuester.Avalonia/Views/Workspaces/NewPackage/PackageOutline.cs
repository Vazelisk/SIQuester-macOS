using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Helpers;

namespace SIQuester.Mac.Views.Workspaces.NewPackage;

/// <summary>
/// Describes a round of an existing package.
/// </summary>
/// <param name="Name">Round name.</param>
/// <param name="IsFinal">Is it a final round.</param>
/// <param name="ThemeCount">Number of themes.</param>
/// <param name="QuestionCount">Number of questions.</param>
/// <param name="Prices">Prices as text.</param>
internal sealed record RoundOutline(string Name, bool IsFinal, int ThemeCount, int QuestionCount, string Prices);

/// <summary>
/// Reads the structure of a package template to show it before a package is created.
/// </summary>
internal static class PackageOutline
{
    /// <summary>
    /// Maximum number of prices shown as a list.
    /// </summary>
    private const int MaximumPriceCount = 12;

    /// <summary>
    /// Reads rounds of the package file.
    /// </summary>
    public static IReadOnlyList<RoundOutline> Load(string path)
    {
        using var stream = File.OpenRead(path);
        using var document = SIDocument.Load(stream);

        return [.. document.Package.Rounds.Select(CreateRound)];
    }

    private static RoundOutline CreateRound(Round round) => new(
        round.Name,
        round.Type == RoundTypes.Final,
        round.Themes.Count,
        round.Themes.Sum(theme => theme.Questions.Count),
        round.Type == RoundTypes.Final ? "" : FormatPrices(round));

    private static string FormatPrices(Round round)
    {
        var prices = round.Themes
            .Select(theme => theme.Questions.Where(question => question.Price != Question.InvalidPrice).Select(question => question.Price).ToArray())
            .Where(list => list.Length > 0)
            .ToArray();

        if (prices.Length == 0)
        {
            return "";
        }

        return prices[0].Length <= MaximumPriceCount && prices.All(list => list.SequenceEqual(prices[0]))
            ? FormatPrices(prices[0])
            : $"{prices.Min(list => list.Min())}–{prices.Max(list => list.Max())} {Loc.T("(в темах разные)", "(different in themes)")}";
    }

    /// <summary>
    /// Formats prices of one theme. A long list is shortened.
    /// </summary>
    public static string FormatPrices(IReadOnlyCollection<int> prices) => prices.Count <= MaximumPriceCount
        ? string.Join(", ", prices)
        : $"{string.Join(", ", prices.Take(3))} … {prices.Last()}";
}
