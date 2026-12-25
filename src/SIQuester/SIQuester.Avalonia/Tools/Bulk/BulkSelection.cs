using SIQuester.ViewModel;

namespace SIQuester.Mac.Tools.Bulk;

/// <summary>
/// Position of a round, a theme or a question inside the package. Allows to find the same item in a copy of the package.
/// </summary>
/// <param name="Round">Round index.</param>
/// <param name="Theme">Theme index or -1 for a round.</param>
/// <param name="Question">Question index or -1 for a round or a theme.</param>
internal readonly record struct ItemPath(int Round, int Theme = -1, int Question = -1)
{
    /// <summary>
    /// Gets the item of the package or null if there is no such item.
    /// </summary>
    public IItemViewModel? Find(PackageViewModel package)
    {
        var round = package.Rounds.ElementAtOrDefault(Round);
        var theme = Theme == -1 ? null : round?.Themes.ElementAtOrDefault(Theme);

        return Question != -1 ? theme?.Questions.ElementAtOrDefault(Question) : Theme != -1 ? theme : round;
    }
}

/// <summary>
/// Items changed by bulk operations: selected questions and the themes and rounds which contain them.
/// </summary>
internal sealed class BulkSelection
{
    public QDocument Document { get; }

    /// <summary>
    /// Rounds which contain selected items.
    /// </summary>
    public IReadOnlyList<RoundViewModel> Rounds { get; }

    /// <summary>
    /// Themes which contain selected questions and selected themes without questions.
    /// </summary>
    public IReadOnlyList<ThemeViewModel> Themes { get; }

    public IReadOnlyList<QuestionViewModel> Questions { get; }

    /// <summary>
    /// Creates a selection.
    /// </summary>
    /// <param name="document">Document.</param>
    /// <param name="items">Selected questions, themes without questions and rounds without themes.</param>
    public BulkSelection(QDocument document, IEnumerable<IItemViewModel> items)
    {
        Document = document;

        var selected = items.ToHashSet<IItemViewModel>(ReferenceEqualityComparer.Instance);
        var rounds = new List<RoundViewModel>();
        var themes = new List<ThemeViewModel>();
        var questions = new List<QuestionViewModel>();

        // The document is enumerated instead of the selection to keep the document order
        foreach (var round in document.Package.Rounds)
        {
            var themeCount = themes.Count;

            foreach (var theme in round.Themes)
            {
                var questionCount = questions.Count;
                questions.AddRange(theme.Questions.Where(selected.Contains));

                if (questions.Count > questionCount || selected.Contains(theme))
                {
                    themes.Add(theme);
                }
            }

            if (themes.Count > themeCount || selected.Contains(round))
            {
                rounds.Add(round);
            }
        }

        Rounds = rounds;
        Themes = themes;
        Questions = questions;
    }

    /// <summary>
    /// Enumerates selected items: rounds, themes and questions.
    /// </summary>
    public IEnumerable<IItemViewModel> Items => [.. Rounds, .. Themes, .. Questions];
}
