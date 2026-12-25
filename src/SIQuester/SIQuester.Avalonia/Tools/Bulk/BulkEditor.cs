namespace SIQuester.Mac.Tools.Bulk;

/// <summary>
/// Applies operations to selected items of the package.
/// </summary>
internal static class BulkEditor
{
    /// <summary>
    /// Applies all operations as a single undo step. If an operation fails, nothing is changed.
    /// </summary>
    /// <returns>Notes about skipped items.</returns>
    public static BulkNotes Apply(BulkSelection selection, IEnumerable<BulkOperation> operations)
    {
        var notes = new BulkNotes();
        using var change = selection.Document.OperationsManager.BeginComplexChange();

        foreach (var operation in operations.OrderBy(operation => operation.Stage))
        {
            operation.Apply(selection, notes);
        }

        change.Commit();
        return notes;
    }
}
