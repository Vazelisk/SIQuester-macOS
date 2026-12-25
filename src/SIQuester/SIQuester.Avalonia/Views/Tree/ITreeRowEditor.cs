using Avalonia;
using Avalonia.Controls;

namespace SIQuester.Mac.Views.Tree;

/// <summary>
/// Defines an editor of a node inside a tree row.
/// </summary>
internal interface ITreeRowEditor
{
    /// <summary>
    /// Control in the first line of the editor. The expander of the row is aligned to it.
    /// </summary>
    Control TitleElement { get; }

    /// <summary>
    /// Moves the focus to a field of the node.
    /// </summary>
    /// <param name="source">
    /// Double-clicked control: the corresponding field gets the focus. By default it is the main field: the name of the node, or the content of a question.
    /// </param>
    void StartEditing(Visual? source = null);

    /// <summary>
    /// Updates data that do not notify about their changes. Called when the row is shown and after every change of the document and its settings.
    /// </summary>
    void Refresh() { }

    /// <summary>
    /// Releases heavy parts: the row has left the screen and will show another node later.
    /// </summary>
    void Release() { }
}
