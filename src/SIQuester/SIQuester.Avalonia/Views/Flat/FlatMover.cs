using Avalonia.Input;
using SIQuester.Mac.Services.Editing;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Views.Flat;

/// <summary>
/// Moves nodes with arrow keys and menu commands. Questions pass from one theme to another, themes pass from one round to another.
/// </summary>
/// <param name="context">Data of the view. The arrangement of tiles defines what is above and below a question.</param>
/// <param name="tracker">Remembers moved nodes.</param>
internal sealed class FlatMover(FlatViewContext context, NodeTracker tracker)
{
    /// <summary>
    /// Is there any place in the given direction.
    /// </summary>
    public bool CanMove(IItemViewModel node, NavigationDirection direction) => GetTarget(node, direction) != null;

    /// <summary>
    /// Moves the node to the next place in the given direction. Every movement is a separate undo step.
    /// </summary>
    public void Move(IItemViewModel node, NavigationDirection direction)
    {
        if (GetTarget(node, direction) is var (owner, index) && PackageItemMover.Move(node, owner, index) is { } inserted)
        {
            tracker.AddMove(node, inserted);
        }
    }

    /// <summary>
    /// Finds the place in the given direction.
    /// </summary>
    /// <returns>New owner and position (before the node is removed from its old place), or null when the node cannot be moved further.</returns>
    private (IItemViewModel Owner, int Index)? GetTarget(IItemViewModel node, NavigationDirection direction)
    {
        var isForward = direction is NavigationDirection.Right or NavigationDirection.Down;

        switch (node)
        {
            case QuestionViewModel { OwnerTheme: { } theme } question:
                return direction is NavigationDirection.Up or NavigationDirection.Down
                    ? GetVerticalTarget(question, direction)
                    : GetNeighbour(theme.Questions.IndexOf(question), theme.Questions.Count, theme, isForward, GetThemes(theme), item => item.Questions.Count);

            case ThemeViewModel { OwnerRound: { OwnerPackage: { } package } round } theme:
                return GetNeighbour(round.Themes.IndexOf(theme), round.Themes.Count, round, isForward, package.Rounds, item => item.Themes.Count);

            case RoundViewModel { OwnerPackage: { } package } round:
                return GetNeighbour(package.Rounds.IndexOf(round), package.Rounds.Count, package, isForward, [package], item => item.Rounds.Count);

            default:
                return null;
        }
    }

    private static List<ThemeViewModel> GetThemes(ThemeViewModel theme) =>
        theme.OwnerRound?.OwnerPackage is { } package ? [.. package.Rounds.SelectMany(round => round.Themes)] : [theme];

    private static (IItemViewModel, int)? GetNeighbour<T>(int index, int count, T owner, bool isForward, IList<T> owners, Func<T, int> getCount) where T : class, IItemViewModel
    {
        if (isForward ? index + 1 < count : index > 0)
        {
            return (owner, isForward ? index + 2 : index - 1);
        }

        var ownerIndex = owners.IndexOf(owner) + (isForward ? 1 : -1);

        return ownerIndex >= 0 && ownerIndex < owners.Count
            ? (owners[ownerIndex], isForward ? 0 : getCount(owners[ownerIndex]))
            : null;
    }

    /// <summary>
    /// The question takes the place of the tile which is above or below it on the screen.
    /// </summary>
    private (IItemViewModel, int)? GetVerticalTarget(QuestionViewModel question, NavigationDirection direction)
    {
        var navigator = new FlatNavigator();

        for (var next = navigator.GetNext(context.Layout, question, direction); next != null; next = navigator.GetNext(context.Layout, next, direction))
        {
            switch (next)
            {
                case QuestionViewModel { OwnerTheme: { } theme } target:
                    var index = theme.Questions.IndexOf(target);
                    return (theme, theme == question.OwnerTheme && direction == NavigationDirection.Down ? index + 1 : index);

                case ThemeViewModel { Questions.Count: 0 } theme:
                    return (theme, 0);
            }
        }

        return null;
    }
}
