using SIQuester.ViewModel;
using System.Collections;

namespace SIQuester.Mac.Views.Tree;

/// <summary>
/// Visible line of the package tree: a package, a round, a theme or a question.
/// </summary>
internal sealed class TreeRow(IItemViewModel node, int level)
{
    /// <summary>
    /// Shown node.
    /// </summary>
    public IItemViewModel Node { get; } = node;

    /// <summary>
    /// Nesting level: 0 for the package, 3 for questions.
    /// </summary>
    public int Level { get; } = level;

    /// <summary>
    /// Position in the list of visible rows or -1 when the row does not belong to the list any more.
    /// </summary>
    public int Index { get; internal set; } = -1;

    /// <summary>
    /// Nested nodes. Questions have none.
    /// </summary>
    public IList? Children { get; } = NodeCommands.GetChildren(node);

    /// <summary>
    /// Are there nested nodes that can be shown or hidden.
    /// </summary>
    public bool HasChildren => Children is { Count: > 0 };

    /// <summary>
    /// Can the row be expanded: it has nested nodes or a detailed view.
    /// </summary>
    public bool IsExpandable => HasChildren || Node is QuestionViewModel;

    /// <summary>
    /// Last known height. Zero when the row has not been shown yet in its current state.
    /// </summary>
    public double Height { get; set; }
}
