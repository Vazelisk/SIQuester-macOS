namespace SIQuester.ViewModel.Services;

public sealed class ComplexChangeManager : IDisposable
{
    private readonly OperationsManager _operationsManager;

    private bool _commited;

    private readonly int? _nestedStart;

    public ComplexChangeManager(OperationsManager operationsManager, int? nestedStart = null)
    {
        _operationsManager = operationsManager;
        _nestedStart = nestedStart;
    }

    public void Commit() => _commited = true;

    public void Dispose()
    {
        if (_nestedStart.HasValue)
        {
            if (!_commited) _operationsManager.RollbackNested(_nestedStart.Value);
            return;
        }

        if (_commited)
        {
            _operationsManager.CommitChange();
        }
        else
        {
            _operationsManager.RollbackChange();
        }
    }
}
