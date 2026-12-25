namespace SIQuester.Mac.Views.Editors;

/// <summary>
/// Defines an editor which has its own selection of items.
/// </summary>
/// <remarks>
/// While the focus is inside of such an editor (but not in a text field), commands of the "Edit" menu act on its selection.
/// Otherwise deleting of a selected picture would delete the whole question.
/// </remarks>
internal interface ISelectionEditor
{
    /// <summary>
    /// Are there any selected items.
    /// </summary>
    bool HasSelection { get; }

    void CopySelection();

    void CutSelection();

    void DeleteSelection();
}
