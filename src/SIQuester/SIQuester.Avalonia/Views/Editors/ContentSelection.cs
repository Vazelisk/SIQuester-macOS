using SIQuester.ViewModel;

namespace SIQuester.Mac.Views.Editors;

/// <summary>
/// Selected items of a content list: a single item, a range or separate items.
/// </summary>
/// <remarks>
/// Commands of the toolbar know only the current item of the list, so one of the selected items is always current.
/// </remarks>
internal sealed class ContentSelection
{
    private readonly List<ContentItemViewModel> _selected = [];
    private ContentItemsViewModel? _list;

    /// <summary>
    /// Item which stays selected while a range is extended with Shift.
    /// </summary>
    private ContentItemViewModel? _anchor;

    private bool _isUpdating;

    /// <summary>
    /// Raised when other items have been selected.
    /// </summary>
    public event Action? Changed;

    /// <summary>
    /// List which contains the items. Nothing is selected in a new list.
    /// </summary>
    public ContentItemsViewModel? List
    {
        get => _list;
        set
        {
            _list = value;
            _selected.Clear();
            _anchor = null;
        }
    }

    /// <summary>
    /// Selected items in the order of the list.
    /// </summary>
    public IReadOnlyList<ContentItemViewModel> Items => _list == null ? [] : [.. _list.Where(_selected.Contains)];

    public int Count => _selected.Count;

    public bool Contains(ContentItemViewModel item) => _selected.Contains(item);

    /// <summary>
    /// Selects a single item.
    /// </summary>
    public void Select(ContentItemViewModel item) => Select([item], item);

    /// <summary>
    /// Selects items.
    /// </summary>
    /// <param name="items">Selected items.</param>
    /// <param name="current">Item that is used by commands of the toolbar.</param>
    public void Select(IReadOnlyList<ContentItemViewModel> items, ContentItemViewModel current)
    {
        if (_list == null)
        {
            return;
        }

        _selected.Clear();
        _selected.AddRange(items);
        _anchor = items.Count == 1 || _anchor == null ? current : _anchor;
        Changed?.Invoke();

        _isUpdating = true;

        try
        {
            _list.CurrentItem = _selected.Contains(current) ? current : _selected.LastOrDefault();
        }
        finally
        {
            _isUpdating = false;
        }
    }

    /// <summary>
    /// Selects all items from the last clicked one to the provided one.
    /// </summary>
    public void SelectRange(ContentItemViewModel item)
    {
        if (_list == null)
        {
            return;
        }

        var (from, to) = (_list.IndexOf(_anchor ?? item), _list.IndexOf(item));

        if (from == -1)
        {
            from = to;
        }

        Select([.. _list.Skip(Math.Min(from, to)).Take(Math.Abs(from - to) + 1)], item);
    }

    /// <summary>
    /// Adds the item to the selection or removes it from there.
    /// </summary>
    public void Toggle(ContentItemViewModel item)
    {
        var selection = Items.ToList();

        if (!selection.Remove(item))
        {
            selection.Add(item);
        }

        _anchor = item;
        Select(selection, item);
    }

    /// <summary>
    /// Excludes an item which has been removed from the list.
    /// </summary>
    public void Exclude(ContentItemViewModel item) => _selected.Remove(item);

    /// <summary>
    /// Follows the current item of the list. It is reset when another list becomes active and changed by commands of the toolbar.
    /// </summary>
    public void FollowCurrentItem()
    {
        if (_isUpdating || _list == null)
        {
            return;
        }

        if (_list.CurrentItem is not { } current)
        {
            _selected.Clear();
            _anchor = null;
            Changed?.Invoke();
        }
        else if (!_selected.Contains(current))
        {
            Select(current);
        }
    }
}
