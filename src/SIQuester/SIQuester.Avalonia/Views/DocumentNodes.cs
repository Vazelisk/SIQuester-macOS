using SIPackages;
using SIQuester.Mac.Helpers;
using SIQuester.Properties;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Views;

/// <summary>
/// Provides texts for package nodes.
/// </summary>
internal static class DocumentNodes
{
    /// <summary>
    /// Gets a short title of the node: a name or a question price. Unnamed nodes have a title too.
    /// </summary>
    public static string GetTitle(IItemViewModel node) => node is QuestionViewModel question
        ? question.Model.Price == Question.InvalidPrice ? Resources.EmptyQuestion : question.Model.Price.ToString()
        : node.GetModel().Name is { Length: > 0 } name ? name : Resources.Empty;

    /// <summary>
    /// Gets titles of the node and its owners without the package: "1-й раунд, Тема 1, 100".
    /// </summary>
    public static string GetPath(IItemViewModel node)
    {
        var titles = new List<string>();

        for (var item = node; item is { Owner: { } owner }; item = owner)
        {
            titles.Insert(0, GetTitle(item));
        }

        return titles.Count > 0 ? string.Join(", ", titles) : GetTitle(node);
    }

    /// <summary>
    /// Tells how many times something is used in the package.
    /// </summary>
    public static string GetUsageText(int count) => Loc.IsRussian
        ? $"Используется в {count} {Loc.Plural(count, "месте", "местах", "местах")}"
        : $"Used in {count} places";

    /// <summary>
    /// Gets inner nodes.
    /// </summary>
    public static IReadOnlyList<IItemViewModel> GetChildren(IItemViewModel node) => node switch
    {
        PackageViewModel package => package.Rounds,
        RoundViewModel round => round.Themes,
        ThemeViewModel theme => theme.Questions,
        _ => []
    };

    /// <summary>
    /// Enumerates the package with all its rounds, themes and questions in the order of the document.
    /// </summary>
    public static IEnumerable<IItemViewModel> GetAll(QDocument document)
    {
        yield return document.Package;

        foreach (var round in document.Package.Rounds)
        {
            yield return round;

            foreach (var theme in round.Themes)
            {
                yield return theme;

                foreach (var question in theme.Questions)
                {
                    yield return question;
                }
            }
        }
    }
}
