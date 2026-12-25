using SIQuester.ViewModel.Properties;
using Utils.Commands;

namespace SIQuester.ViewModel.Services;

/// <summary>
/// Holds a queue of operations. Supports undo-ing and redo-ing of them.
/// </summary>
public sealed class OperationsManager
{
    private const int MaxUndoListCount = 100;

    // TODO: rewrite undo-redo to a single linked list of changes and a pointer pointing to the current state in this list
    private readonly Stack<IChange> _undoList = new();
    private readonly Stack<IChange> _redoList = new();

    internal bool IsMakingUndo { get; private set; } = false; // Blocks undo-operations for Undo itself

    private ChangeGroup? _changeGroup = null;

    /// <summary>
    /// Undo command.
    /// </summary>
    public SimpleCommand Undo { get; private set; }

    /// <summary>
    /// Redo command.
    /// </summary>
    public SimpleCommand Redo { get; private set; }

    public event Action<Exception>? Error;

    public event Action? Changed;

    public OperationsManager()
    {
        Undo = new SimpleCommand(Undo_Executed) { CanBeExecuted = false };
        Redo = new SimpleCommand(Redo_Executed) { CanBeExecuted = false };
    }

    /// <summary>
    /// Number of steps which can be undone.
    /// </summary>
    public int UndoCount => _undoList.Count;

    public void CanUndoChanged() => Undo.CanBeExecuted = _undoList.Any();

    public void CanRedoChanged() => Redo.CanBeExecuted = _redoList.Any();

    public void RecordComplexChange(Action changeAction)
    {
        if (_changeGroup != null)
        {
            changeAction();
            return;
        }

        using var change = BeginComplexChange();
        changeAction();
        change.Commit();
    }

    internal void AddChange(IChange change)
    {
        if (IsMakingUndo)
        {
            return;
        }

        if (_changeGroup != null)
        {
            _changeGroup.Add(change);
        }
        else
        {
            if (_undoList.Any())
            {
                if (_undoList.Peek().Equals(change))
                {
                    return;
                }

                if (TryJoinWithStub(change))
                {
                    ClearRedo();
                    OnChanged();
                    return;
                }

                if (_undoList.Count == MaxUndoListCount * 2)
                {
                    var last = new Stack<IChange>(_undoList.Take(MaxUndoListCount));
                    _undoList.Clear();

                    foreach (var item in last)
                    {
                        _undoList.Push(item);
                    }
                }
            }

            AddUndo(change);
            ClearRedo();
            OnChanged();
        }
    }

    /// <summary>
    /// Commands add an empty answer, author or comment, and only then the user fills it. For him it is a single action:
    /// otherwise undo would leave an empty right answer in the package, and the game would accept any answer.
    /// </summary>
    /// <param name="change">New change or a group of changes.</param>
    /// <returns>Has the change been joined with the last step.</returns>
    private bool TryJoinWithStub(IChange change)
    {
        if (!_undoList.TryPeek(out var last))
        {
            return false;
        }

        var group = change as ChangeGroup;

        switch (last, group == null ? change : group[0])
        {
            // The item has been left empty: there is nothing to undo
            case (CollectionChange addition, CollectionChange removal) when group == null && removal.RemovesEmptyItemOf(addition):
                _undoList.Pop();
                CanUndoChanged();
                return true;

            case (CollectionChange addition, CollectionChange replacement) when replacement.FillEmptyItemOf(addition) is { } filled:
                _undoList.Pop();

                if (group == null)
                {
                    _undoList.Push(filled);
                }
                else
                {
                    group[0] = filled;
                    _undoList.Push(group);
                }

                return true;

            case (SimplePropertyValueChange addition, SimplePropertyValueChange replacement) when group == null && replacement.ReplacesStubOf(addition):
                if (addition.IsUseless)
                {
                    _undoList.Pop();
                    CanUndoChanged();
                }

                return true;

            default:
                return false;
        }
    }

    private void Undo_Executed(object? arg)
    {
        IsMakingUndo = true;

        try
        {
            var item = _undoList.Pop();
            CanUndoChanged();

            item.Undo();

            _redoList.Push(item);
            CanRedoChanged();
            OnChanged();
        }
        catch (Exception exc)
        {
            OnError(exc);
        }
        finally
        {
            IsMakingUndo = false;
        }
    }

    private void Redo_Executed(object? arg)
    {
        IsMakingUndo = true;

        try
        {
            var item = _redoList.Pop();
            CanRedoChanged();

            item.Redo();

            AddUndo(item);
            OnChanged();
        }
        catch (Exception exc)
        {
            OnError(exc);
        }
        finally
        {
            IsMakingUndo = false;
        }
    }

    private void OnChanged() => Changed?.Invoke();

    private void OnError(Exception exc) => Error?.Invoke(exc);

    private void ClearRedo()
    {
        _redoList.Clear();
        CanRedoChanged();
    }

    private void AddUndo(IChange change)
    {
        _undoList.Push(change);
        CanUndoChanged();
    }

    /// <summary>
    /// Starts complex group of changes that should be reverted as a single change.
    /// </summary>
    public ComplexChangeManager BeginComplexChange()
    {
        if (_changeGroup != null)
        {
            return new ComplexChangeManager(this, _changeGroup.Count); // nested change joins the outer one
        }

        _changeGroup = new ChangeGroup();

        return new ComplexChangeManager(this);
    }

    /// <summary>
    /// Finishes complex change.
    /// </summary>
    internal void CommitChange()
    {
        if (_changeGroup != null && _changeGroup.Count > 0)
        {
            IChange change = _changeGroup.Count == 1 ? _changeGroup[0] : _changeGroup;

            if (!TryJoinWithStub(change))
            {
                AddUndo(change);
            }

            ClearRedo();
            OnChanged();
        }

        _changeGroup = null;
    }

    internal void RollbackNested(int startIndex)
    {
        if (_changeGroup == null) return;
        IsMakingUndo = true;
        try
        {
            for (var i = _changeGroup.Count - 1; i >= startIndex; i--) { _changeGroup[i].Undo(); _changeGroup.RemoveAt(i); }
        }
        finally { IsMakingUndo = false; }
    }

    /// <summary>
    /// Rollbacks complex change.
    /// </summary>
    internal void RollbackChange()
    {
        if (_changeGroup != null && _changeGroup.Count > 0)
        {
            IsMakingUndo = true;

            try
            {
                _changeGroup.Undo();
            }
            finally
            {
                IsMakingUndo = false;
            }
        }

        _changeGroup = null;
    }
}
