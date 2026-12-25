using SIQuester.ViewModel;
using System.Collections;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;

namespace SIQuester.Mac.Views.Tree;

/// <summary>
/// Describes a change of the row list.
/// </summary>
/// <param name="Index">Position of the change.</param>
/// <param name="Removed">Rows that were removed starting from the position.</param>
/// <param name="Added">Rows that were inserted at the position after the removal.</param>
internal sealed record TreeRowsChange(int Index, IReadOnlyList<TreeRow> Removed, IReadOnlyList<TreeRow> Added);

/// <summary>
/// Flat list of tree nodes which are visible at the moment, i.e. all their parents are expanded.
/// </summary>
/// <remarks>
/// The list follows the package: nodes that are added, removed, moved, expanded and collapsed change only their own part of the list.
/// Only visible nodes are watched, so the content of collapsed themes costs nothing.
/// </remarks>
internal sealed class TreeRowList : IDisposable
{
    private readonly List<TreeRow> _rows = [];
    private readonly Dictionary<IItemViewModel, TreeRow> _rowsByNode = [];
    private readonly Dictionary<object, TreeRow> _rowsByChildren = new(ReferenceEqualityComparer.Instance);

    /// <summary>
    /// Raised after rows have been inserted or removed.
    /// </summary>
    public event Action<TreeRowsChange>? Changed;

    /// <summary>
    /// Raised when a row starts or stops having nested nodes, is expanded or collapsed.
    /// </summary>
    public event Action<TreeRow>? RowChanged;

    /// <summary>
    /// Raised when a node is selected. A repeated selection of the same node is a request to show it again.
    /// </summary>
    public event Action? NodeSelected;

    public TreeRowList(PackageViewModel package) => _rows.AddRange(Attach(Create(package, 0), 0));

    public int Count => _rows.Count;

    public TreeRow this[int index] => _rows[index];

    /// <summary>
    /// Visible rows from top to bottom.
    /// </summary>
    public IReadOnlyList<TreeRow> Items => _rows;

    /// <summary>
    /// Finds the row of the node. There is no row when the node is inside a collapsed one.
    /// </summary>
    public bool TryGetRow(IItemViewModel? node, [NotNullWhen(true)] out TreeRow? row)
    {
        row = null;
        return node != null && _rowsByNode.TryGetValue(node, out row);
    }

    /// <summary>
    /// Gets the row of the closest visible owner.
    /// </summary>
    public TreeRow? GetParent(TreeRow row)
    {
        for (var i = row.Index - 1; i >= 0; i--)
        {
            if (_rows[i].Level < row.Level)
            {
                return _rows[i];
            }
        }

        return null;
    }

    /// <summary>
    /// Gets the index after the last visible descendant of the row.
    /// </summary>
    public int GetEnd(TreeRow row)
    {
        var index = row.Index + 1;

        while (index < _rows.Count && _rows[index].Level > row.Level)
        {
            index++;
        }

        return index;
    }

    /// <summary>
    /// Stops watching the package.
    /// </summary>
    public void Dispose()
    {
        foreach (var row in _rows)
        {
            Unwatch(row);
        }

        _rows.Clear();
        _rowsByNode.Clear();
        _rowsByChildren.Clear();
    }

    /// <summary>
    /// Creates rows for the node and its visible descendants.
    /// </summary>
    private static List<TreeRow> Create(IItemViewModel node, int level)
    {
        var result = new List<TreeRow>();
        fill(node, level);
        return result;

        void fill(IItemViewModel node, int level)
        {
            var row = new TreeRow(node, level);
            result.Add(row);

            if (node.IsExpanded && row.Children != null)
            {
                foreach (IItemViewModel child in row.Children)
                {
                    fill(child, level + 1);
                }
            }
        }
    }

    private List<TreeRow> Attach(List<TreeRow> rows, int index)
    {
        for (var i = 0; i < rows.Count; i++)
        {
            rows[i].Index = index + i;
            Watch(rows[i]);
        }

        return rows;
    }

    private void Watch(TreeRow row)
    {
        _rowsByNode[row.Node] = row;
        ((INotifyPropertyChanged)row.Node).PropertyChanged += Node_PropertyChanged;

        if (row.Children is INotifyCollectionChanged children)
        {
            _rowsByChildren[children] = row;
            children.CollectionChanged += Children_CollectionChanged;
        }
    }

    private void Unwatch(TreeRow row)
    {
        row.Index = -1;
        ((INotifyPropertyChanged)row.Node).PropertyChanged -= Node_PropertyChanged;

        if (row.Children is INotifyCollectionChanged children)
        {
            children.CollectionChanged -= Children_CollectionChanged;

            if (_rowsByChildren.GetValueOrDefault(children) == row)
            {
                _rowsByChildren.Remove(children);
            }
        }

        // While questions are being swapped, a node is contained in its collection twice for a moment
        if (_rowsByNode.GetValueOrDefault(row.Node) == row)
        {
            _rowsByNode.Remove(row.Node);
        }
    }

    private void Node_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is not IItemViewModel node || !TryGetRow(node, out var row))
        {
            return;
        }

        switch (e.PropertyName)
        {
            case nameof(IItemViewModel.IsExpanded):
                OnExpandedChanged(row);
                break;

            case nameof(IItemViewModel.IsSelected) when node.IsSelected:
                NodeSelected?.Invoke();
                break;
        }
    }

    private void OnExpandedChanged(TreeRow row)
    {
        if (row.Children == null)
        {
            row.Height = 0; // An expanded question contains editors instead of a short description
        }
        else if (row.Node.IsExpanded)
        {
            Replace(row.Index + 1, 0, CreateChildren(row, row.Children));
        }
        else
        {
            Replace(row.Index + 1, GetEnd(row) - row.Index - 1, []);
        }

        RowChanged?.Invoke(row);
    }

    private void Children_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (sender == null || !_rowsByChildren.TryGetValue(sender, out var row) || row.Children == null)
        {
            return;
        }

        if (row.Node.IsExpanded)
        {
            switch (e.Action)
            {
                case NotifyCollectionChangedAction.Add:
                    Replace(GetChildIndex(row, e.NewStartingIndex), 0, CreateChildren(row, e.NewItems!));
                    break;

                case NotifyCollectionChangedAction.Remove:
                    RemoveChildren(row, e.OldStartingIndex, e.OldItems!.Count, []);
                    break;

                case NotifyCollectionChangedAction.Replace:
                    RemoveChildren(row, e.OldStartingIndex, e.OldItems!.Count, CreateChildren(row, e.NewItems!));
                    break;

                case NotifyCollectionChangedAction.Move:
                    RemoveChildren(row, e.OldStartingIndex, e.OldItems!.Count, []);
                    Replace(GetChildIndex(row, e.NewStartingIndex), 0, CreateChildren(row, e.NewItems!));
                    break;

                default:
                    Replace(row.Index + 1, GetEnd(row) - row.Index - 1, CreateChildren(row, row.Children));
                    break;
            }
        }

        RowChanged?.Invoke(row);
    }

    private static List<TreeRow> CreateChildren(TreeRow owner, IList nodes) =>
        [.. nodes.Cast<IItemViewModel>().SelectMany(node => Create(node, owner.Level + 1))];

    /// <summary>
    /// Gets the index of the row for the nested node with the given number.
    /// </summary>
    /// <remarks>
    /// Rows are found by their positions because the collection has already been changed and nodes can be temporarily duplicated.
    /// </remarks>
    private int GetChildIndex(TreeRow owner, int childNumber)
    {
        var index = owner.Index + 1;

        for (; childNumber > 0 && index < _rows.Count && _rows[index].Level > owner.Level; childNumber--)
        {
            index = GetEnd(_rows[index]);
        }

        return index;
    }

    private void RemoveChildren(TreeRow owner, int childNumber, int childCount, List<TreeRow> replacement)
    {
        var start = GetChildIndex(owner, childNumber);
        Replace(start, GetChildIndex(owner, childNumber + childCount) - start, replacement);
    }

    private void Replace(int index, int removedCount, List<TreeRow> added)
    {
        if (removedCount == 0 && added.Count == 0)
        {
            return;
        }

        var removed = _rows.GetRange(index, removedCount);
        _rows.RemoveRange(index, removedCount);
        removed.ForEach(Unwatch);

        _rows.InsertRange(index, added);
        Attach(added, index);

        for (var i = index + added.Count; i < _rows.Count; i++)
        {
            _rows[i].Index = i;
        }

        Changed?.Invoke(new TreeRowsChange(index, removed, added));
    }
}
