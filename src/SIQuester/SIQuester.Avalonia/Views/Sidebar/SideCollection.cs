using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;

namespace SIQuester.Mac.Views.Sidebar;

/// <summary>
/// Collection which reports small changes one by one, so the list which shows it keeps its selection and position.
/// </summary>
internal sealed class SideCollection<T> : ObservableCollection<T> where T : class
{
    /// <summary>
    /// Replaces the content.
    /// </summary>
    public void Update(IReadOnlyList<T> items)
    {
        var newItems = items.ToHashSet();
        var oldItems = this.ToHashSet();

        // When the remaining items have another order, the list is sorted differently and all of it has to be shown again
        if (!this.Where(newItems.Contains).SequenceEqual(items.Where(oldItems.Contains)))
        {
            Items.Clear();

            foreach (var item in items)
            {
                Items.Add(item);
            }

            OnPropertyChanged(new PropertyChangedEventArgs(nameof(Count)));
            OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
            return;
        }

        for (var i = Count - 1; i >= 0; i--)
        {
            if (!newItems.Contains(this[i]))
            {
                RemoveAt(i);
            }
        }

        for (var i = 0; i < items.Count; i++)
        {
            if (i >= Count || this[i] != items[i])
            {
                Insert(i, items[i]);
            }
        }
    }
}
