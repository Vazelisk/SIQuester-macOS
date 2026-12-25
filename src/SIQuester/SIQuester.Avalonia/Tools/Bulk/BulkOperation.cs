using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Helpers;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Tools.Bulk;

/// <summary>
/// Order of operations applied together.
/// </summary>
/// <remarks>
/// Questions are rearranged before new prices are assigned, options are shuffled after they have been created by a new answer type,
/// and texts are cleaned in the end, together with values set by other operations.
/// </remarks>
internal enum BulkStage
{
    QuestionOrder,
    Price,
    QuestionType,
    AnswerType,
    AnswerOptions,
    AnswerVariants,
    Content,
    AnswerTime,
    Info,
    Names,
    TextCleanup
}

/// <summary>
/// Defines a change which is applied to all selected items.
/// </summary>
/// <remarks>
/// Operations work only with view models of the document, so every change gets into the undo history.
/// They are immutable: the same operation is executed on a copy of the package for the preview and then on the package itself.
/// </remarks>
internal abstract record BulkOperation
{
    public abstract BulkStage Stage { get; }

    /// <summary>
    /// Applies the operation.
    /// </summary>
    /// <param name="selection">Selected items.</param>
    /// <param name="notes">Collects reasons why some items have been skipped.</param>
    public abstract void Apply(BulkSelection selection, BulkNotes notes);

    /// <summary>
    /// Enumerates selected questions except empty ones: they have no price, content and answers and must stay empty.
    /// </summary>
    protected static IEnumerable<QuestionViewModel> GetFilledQuestions(BulkSelection selection, BulkNotes notes)
    {
        foreach (var question in selection.Questions)
        {
            if (question.Model.Price == Question.InvalidPrice)
            {
                notes.Skip(question, Loc.T("Пустые вопросы пропущены", "Empty questions are skipped"));
            }
            else
            {
                yield return question;
            }
        }
    }

    /// <summary>
    /// Is it a question of a final round.
    /// </summary>
    protected static bool IsFinal(QuestionViewModel question) => question.OwnerTheme?.OwnerRound?.Model.Type == RoundTypes.Final;
}

/// <summary>
/// Collects reasons why some items have not been changed.
/// </summary>
internal sealed class BulkNotes
{
    private readonly Dictionary<string, HashSet<IItemViewModel>> _items = [];

    /// <summary>
    /// Remembers that the item has been skipped.
    /// </summary>
    public void Skip(IItemViewModel item, string reason)
    {
        if (!_items.TryGetValue(reason, out var items))
        {
            _items[reason] = items = new(ReferenceEqualityComparer.Instance);
        }

        items.Add(item);
    }

    /// <summary>
    /// Texts for the user: "reason: number of items".
    /// </summary>
    public IReadOnlyList<string> Texts => [.. _items.Select(item => $"{item.Key}: {item.Value.Count}")];
}
