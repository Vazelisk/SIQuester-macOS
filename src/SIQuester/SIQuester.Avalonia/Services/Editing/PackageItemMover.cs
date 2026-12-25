using SIPackages;
using SIQuester.Model;
using SIQuester.ViewModel;
using System.Collections;

namespace SIQuester.Mac.Services.Editing;

/// <summary>
/// Moves and copies rounds, themes and questions inside a package and between packages.
/// </summary>
/// <remarks>
/// A copy is inserted first and only then the original is removed. The opposite order loses data:
/// media used only by the removed item is deleted from the package together with it.
/// </remarks>
internal static class PackageItemMover
{
    /// <summary>
    /// Gets the document which contains the item.
    /// </summary>
    public static QDocument? GetDocument(IItemViewModel? item)
    {
        while (item is { Owner: { } owner })
        {
            item = owner;
        }

        return (item as PackageViewModel)?.Document;
    }

    /// <summary>
    /// Can the item be placed inside the owner: a round in a package, a theme in a round, a question in a theme.
    /// </summary>
    public static bool CanContain(IItemViewModel owner, IItemViewModel item) => (owner, item) switch
    {
        (PackageViewModel, RoundViewModel) => true,
        (RoundViewModel, ThemeViewModel) => true,
        (ThemeViewModel, QuestionViewModel) => true,
        _ => false
    };

    private static IList GetChildren(IItemViewModel owner) => owner switch
    {
        PackageViewModel package => package.Rounds,
        RoundViewModel round => round.Themes,
        ThemeViewModel theme => theme.Questions,
        _ => throw new ArgumentException("The item cannot contain other items", nameof(owner))
    };

    /// <summary>
    /// Will the move change anything.
    /// </summary>
    public static bool IsChange(IItemViewModel item, IItemViewModel owner, int index, bool copy)
    {
        if (!CanContain(owner, item))
        {
            return false;
        }

        if (copy || item.Owner != owner)
        {
            return true;
        }

        var oldIndex = GetChildren(owner).IndexOf(item);
        return index != oldIndex && index != oldIndex + 1;
    }

    /// <summary>
    /// Moves or copies the item. The whole operation is a single undo step in every changed document.
    /// </summary>
    /// <param name="item">Item to move.</param>
    /// <param name="owner">New owner.</param>
    /// <param name="index">Position among owner children before the item is removed from its old place.</param>
    /// <param name="copy">Keep the original item.</param>
    /// <returns>Inserted item or null if nothing has been changed.</returns>
    public static IItemViewModel? Move(IItemViewModel item, IItemViewModel owner, int index, bool copy = false)
    {
        var source = GetDocument(item);
        var target = GetDocument(owner);

        if (source == null || target == null || !IsChange(item, owner, index, copy))
        {
            return null;
        }

        var data = new InfoOwnerData(source, item);
        IItemViewModel inserted;

        using (var change = target.OperationsManager.BeginComplexChange())
        {
            // Rounds and themes only change their order, so prices stay on their places like prices of questions do
            var places = !copy && item.Owner == owner && AppSettings.Default.ChangePriceOnMove ? QuestionPrices.CapturePlaces(owner) : [];
            inserted = Insert(target, data, owner, index);

            if (!copy && source == target)
            {
                Remove(item);
            }

            if (places.Length > 0)
            {
                QuestionPrices.RestorePlaces(owner, places);
            }

            change.Commit();
        }

        if (!copy && source != target)
        {
            // The original is removed only when its copy is safe in the other document
            using var change = source.OperationsManager.BeginComplexChange();
            Remove(item);
            change.Commit();
        }

        target.Navigate.Execute(inserted);
        return inserted;
    }

    private static IItemViewModel Insert(QDocument document, InfoOwnerData data, IItemViewModel owner, int index)
    {
        var model = document.ImportItem(data);
        var children = GetChildren(owner);
        index = Math.Clamp(index, 0, children.Count);

        var changePrices = AppSettings.Default.ChangePriceOnMove;
        owner.IsExpanded = true;

        switch (owner, model)
        {
            case (PackageViewModel package, Round round):
                var roundViewModel = new RoundViewModel(round) { IsExpanded = true };
                package.Rounds.Insert(index, roundViewModel);

                if (changePrices)
                {
                    foreach (var child in roundViewModel.Themes)
                    {
                        QuestionPrices.SetStandard(child);
                    }
                }

                return roundViewModel;

            case (RoundViewModel round, Theme theme):
                var themeViewModel = new ThemeViewModel(theme);
                round.Themes.Insert(index, themeViewModel);

                if (changePrices)
                {
                    QuestionPrices.SetStandard(themeViewModel);
                }

                return themeViewModel;

            case (ThemeViewModel theme, Question question):
                var prices = QuestionPrices.Capture(theme);
                var questionViewModel = new QuestionViewModel(question);
                theme.Questions.Insert(index, questionViewModel);

                if (changePrices)
                {
                    QuestionPrices.Restore(theme, prices);
                }

                return questionViewModel;

            default:
                throw new InvalidOperationException("The item cannot be placed here");
        }
    }

    private static void Remove(IItemViewModel item)
    {
        switch (item)
        {
            case RoundViewModel { OwnerPackage: { } package } round:
                package.Rounds.Remove(round);
                break;

            case ThemeViewModel { OwnerRound: { } round } theme:
                round.Themes.Remove(theme);
                break;

            case QuestionViewModel { OwnerTheme: { } theme } question:
                var prices = QuestionPrices.Capture(theme);
                theme.Questions.Remove(question);

                if (AppSettings.Default.ChangePriceOnMove)
                {
                    QuestionPrices.Restore(theme, prices);
                }

                break;
        }
    }
}
