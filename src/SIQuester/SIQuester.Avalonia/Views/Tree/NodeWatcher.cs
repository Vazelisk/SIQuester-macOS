using Avalonia.Controls;
using Avalonia.VisualTree;

namespace SIQuester.Mac.Views.Tree;

/// <summary>
/// Follows the data of a control: subscribes to it while the control is shown and unsubscribes when the control is removed or gets other data.
/// </summary>
/// <typeparam name="T">Type of the data.</typeparam>
internal sealed class NodeWatcher<T> where T : class
{
    private readonly Action<T> _attached;
    private readonly Action<T> _detached;

    /// <summary>
    /// Current data. Null when the control is not shown.
    /// </summary>
    public T? Value { get; private set; }

    public NodeWatcher(Control owner, Action<T> attached, Action<T> detached)
    {
        _attached = attached;
        _detached = detached;

        owner.DataContextChanged += (_, _) => Watch(owner.IsAttachedToVisualTree() ? owner.DataContext as T : null);
        owner.AttachedToVisualTree += (_, _) => Watch(owner.DataContext as T);
        owner.DetachedFromVisualTree += (_, _) => Watch(null);
    }

    private void Watch(T? value)
    {
        if (Value == value)
        {
            return;
        }

        var oldValue = Value;
        Value = value;

        if (oldValue != null)
        {
            _detached(oldValue);
        }

        if (value != null)
        {
            _attached(value);
        }
    }
}
