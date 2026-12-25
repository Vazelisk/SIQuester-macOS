using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Helpers;

/// <summary>
/// Tells the document what is being edited: the node (package, round, theme, question) and the list inside it (content, answers, authors...).
/// </summary>
/// <remarks>
/// Commands of the context toolbar act on <see cref="QDocument.ActiveNode" /> and <see cref="QDocument.ActiveItem" />.
/// The original editor tracks them by WPF focus scopes. Here the last focused editor stays active until another editor gets the focus,
/// so focus changes caused by toolbars, menus and the side panel do not matter.
/// </remarks>
/// <example>
/// <code>
/// &lt;Border h:EditScope.Node="{Binding}"&gt;            &lt;!-- DataContext is a QuestionViewModel --&gt;
///     &lt;e:ContentItemsView h:EditScope.Item="{Binding ContentValue}" /&gt;
/// &lt;/Border&gt;
/// </code>
/// </example>
public static class EditScope
{
    /// <summary>
    /// Node which becomes active when the focus is inside the control.
    /// </summary>
    public static readonly AttachedProperty<IItemViewModel?> NodeProperty =
        AvaloniaProperty.RegisterAttached<Control, IItemViewModel?>("Node", typeof(EditScope));

    /// <summary>
    /// List which becomes active when the focus is inside the control.
    /// </summary>
    public static readonly AttachedProperty<object?> ItemProperty =
        AvaloniaProperty.RegisterAttached<Control, object?>("Item", typeof(EditScope));

    public static IItemViewModel? GetNode(Control control) => control.GetValue(NodeProperty);

    public static void SetNode(Control control, IItemViewModel? value) => control.SetValue(NodeProperty, value);

    public static object? GetItem(Control control) => control.GetValue(ItemProperty);

    public static void SetItem(Control control, object? value) => control.SetValue(ItemProperty, value);

    /// <summary>
    /// Starts tracking of focus changes inside the document view. The DataContext of the view must be a <see cref="QDocument" />.
    /// </summary>
    public static void Track(Control documentView) =>
        documentView.AddHandler(InputElement.GotFocusEvent, OnGotFocus, RoutingStrategies.Bubble, true);

    private static void OnGotFocus(object? sender, FocusChangedEventArgs e)
    {
        if (sender is Control { DataContext: QDocument document } && e.Source is Visual source)
        {
            Activate(document, source);
        }
    }

    /// <summary>
    /// Activates the node and the list which contain the control. Does nothing when the control is not inside a node.
    /// </summary>
    public static void Activate(QDocument document, Visual source)
    {
        var node = source.FindAncestor<Control>(control => GetNode(control) != null) is { } nodeControl ? GetNode(nodeControl) : null;

        if (node == null)
        {
            return;
        }

        SelectNode(document, node);

        var item = source.FindAncestor<Control>(control => GetItem(control) != null || GetNode(control) != null) is { } itemControl ? GetItem(itemControl) : null;
        document.ActiveItem = item;
    }

    /// <summary>
    /// Selects the node. Unlike <see cref="QDocument.Navigate" /> keeps the focus and the active list.
    /// </summary>
    public static void SelectNode(QDocument document, IItemViewModel node)
    {
        if (document.ActiveNode == node && node.IsSelected)
        {
            return;
        }

        if (document.ActiveNode != null && document.ActiveNode != node)
        {
            document.ActiveNode.IsSelected = false;
        }

        node.IsSelected = true;
        document.ActiveNode = node;
    }
}
