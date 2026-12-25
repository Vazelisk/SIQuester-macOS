using SIPackages.Core;
using SIQuester.Mac.Helpers;
using SIQuester.ViewModel;
using System.Globalization;

namespace SIQuester.Mac.Tools.Bulk;

/// <summary>
/// Creates names by a template.
/// </summary>
/// <example>"Тема {n}", "{r}.{n} {name}".</example>
internal static class NameTemplate
{
    /// <summary>
    /// Number of the item.
    /// </summary>
    public const string Number = "{n}";

    /// <summary>
    /// Number of the round.
    /// </summary>
    public const string RoundNumber = "{r}";

    /// <summary>
    /// Previous name of the item.
    /// </summary>
    public const string Name = "{name}";

    public static string Format(string template, int number, int roundNumber, string name) => template
        .Replace(Number, number.ToString(CultureInfo.InvariantCulture), StringComparison.OrdinalIgnoreCase)
        .Replace(RoundNumber, roundNumber.ToString(CultureInfo.InvariantCulture), StringComparison.OrdinalIgnoreCase)
        .Replace(Name, name, StringComparison.OrdinalIgnoreCase)
        .Trim();
}

/// <summary>
/// Renames themes by a template.
/// </summary>
/// <param name="Template">Name template, see <see cref="NameTemplate" />.</param>
/// <param name="RestartInRound">Number themes of every round from the beginning. Otherwise numbering goes through the whole package.</param>
/// <param name="Start">First number.</param>
internal sealed record ThemeNames(string Template, bool RestartInRound, int Start = 1) : BulkOperation
{
    public override BulkStage Stage => BulkStage.Names;

    public override void Apply(BulkSelection selection, BulkNotes notes)
    {
        var selected = selection.Themes.ToHashSet<IItemViewModel>(ReferenceEqualityComparer.Instance);
        var number = Start;

        // Numbers depend on positions in the package, so themes which are not selected keep their numbers
        foreach (var (roundIndex, round) in selection.Document.Package.Rounds.Index())
        {
            if (RestartInRound)
            {
                number = Start;
            }

            foreach (var theme in round.Themes)
            {
                if (selected.Contains(theme))
                {
                    theme.Model.Name = NameTemplate.Format(Template, number, roundIndex + 1, theme.Model.Name);
                }

                number++;
            }
        }
    }
}

/// <summary>
/// Renames rounds by a template.
/// </summary>
/// <param name="Template">Name template, see <see cref="NameTemplate" />.</param>
/// <param name="SkipFinal">Do not rename final rounds.</param>
/// <param name="Start">Number of the first round.</param>
internal sealed record RoundNames(string Template, bool SkipFinal, int Start = 1) : BulkOperation
{
    public override BulkStage Stage => BulkStage.Names;

    public override void Apply(BulkSelection selection, BulkNotes notes)
    {
        foreach (var round in selection.Rounds)
        {
            if (SkipFinal && round.Model.Type == RoundTypes.Final)
            {
                notes.Skip(round, Loc.T("Финальные раунды не переименованы", "Final rounds are not renamed"));
                continue;
            }

            var number = selection.Document.Package.Rounds.IndexOf(round) + Start;
            round.Model.Name = NameTemplate.Format(Template, number, number, round.Model.Name);
        }
    }
}

/// <summary>
/// Sets the type of rounds.
/// </summary>
internal sealed record RoundTypeOperation(string Type) : BulkOperation
{
    public override BulkStage Stage => BulkStage.Names;

    public override void Apply(BulkSelection selection, BulkNotes notes)
    {
        foreach (var round in selection.Rounds)
        {
            round.Model.Type = Type;
        }
    }
}
