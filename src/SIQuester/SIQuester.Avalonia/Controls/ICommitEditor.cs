namespace SIQuester.Mac.Controls;

/// <summary>
/// Defines an editor which keeps typed text until it loses the focus.
/// </summary>
/// <remarks>
/// Every write to the package is a separate undo step, so editors must not write on every key press.
/// <see cref="Commit" /> is called before any command that reads the package: save, undo, preview, tab switch, toolbar buttons.
/// </remarks>
public interface ICommitEditor
{
    /// <summary>
    /// Writes the typed text to the package. Does nothing when the text has not been changed by the user.
    /// </summary>
    void Commit();
}
