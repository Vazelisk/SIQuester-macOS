using SIQuester.Mac.Tools.Bulk;

namespace SIQuester.Mac.Tools.Frames;

/// <summary>
/// Last operation with one or many films which can be reverted: adding to the package, new titles, new frames, removing from the list.
/// </summary>
/// <param name="context">Shared objects.</param>
internal sealed class LastOperation(FrameContext context) : ToolViewModel
{
    private Action? _undo;
    private Action? _forget;
    private bool _isInDocument;

    /// <summary>
    /// Can the operation be reverted.
    /// </summary>
    public bool CanUndo { get; private set => Set(ref field, value); }

    /// <summary>
    /// Number of the operation among all changes. Tells which change has been made later.
    /// </summary>
    public long Number { get; private set; }

    /// <summary>
    /// Remembers an operation.
    /// </summary>
    /// <param name="undo">Reverts the operation.</param>
    /// <param name="forget">Called when the operation cannot be reverted any more.</param>
    /// <param name="isInDocument">The operation has changed the document.</param>
    public void Set(Action undo, Action? forget = null, bool isInDocument = false)
    {
        Forget();
        (_undo, _forget, _isInDocument, Number) = (undo, forget, isInDocument, context.CreateChangeNumber());
        CanUndo = true;
    }

    /// <summary>
    /// The document has been changed by somebody else, so the operation with it cannot be reverted.
    /// </summary>
    public void ForgetDocument()
    {
        if (_isInDocument)
        {
            Forget();
        }
    }

    public void Forget()
    {
        var forget = _forget;
        Clear();
        forget?.Invoke();
    }

    /// <summary>
    /// Reverts the operation.
    /// </summary>
    public void Undo()
    {
        var undo = _undo;
        Clear();
        undo?.Invoke();
    }

    private void Clear()
    {
        (_undo, _forget, _isInDocument, Number) = (null, null, false, 0);
        CanUndo = false;
    }
}
