using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SIQuester.Mac.Helpers;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Views;

/// <summary>
/// Remembers which control of the document page had the keyboard focus and returns the focus to it.
/// </summary>
/// <remarks>
/// The focus disappears when a dialog covers the page, a long operation disables it, another tab or another view of the package is opened.
/// Without it the keyboard does nothing until the user clicks something.
/// </remarks>
internal sealed class DocumentFocus
{
    private readonly Control _page;
    private readonly Action _focusActiveNode;
    private Control? _control;
    private IItemViewModel? _node;

    /// <param name="page">Page of the document.</param>
    /// <param name="focusActiveNode">Moves the focus to the active node without scrolling. Called when there is nothing to return the focus to.</param>
    public DocumentFocus(Control page, Action focusActiveNode)
    {
        _page = page;
        _focusActiveNode = focusActiveNode;
        page.AddHandler(InputElement.GotFocusEvent, OnGotFocus, RoutingStrategies.Bubble, true);
    }

    private void OnGotFocus(object? sender, FocusChangedEventArgs e)
    {
        _control = e.Source as Control;
        _node = GetNode(_control);
    }

    private static IItemViewModel? GetNode(Control? control) =>
        control.FindAncestor<Control>(item => EditScope.GetNode(item) != null) is { } owner ? EditScope.GetNode(owner) : null;

    /// <summary>
    /// Returns the focus to the page if nothing else has it. Posted: the page must be shown and enabled first.
    /// </summary>
    public void Restore() => Dispatcher.UIThread.Post(() =>
    {
        if (!_page.IsEffectivelyVisible || !_page.IsEffectivelyEnabled || TopLevel.GetTopLevel(_page)?.FocusManager is not { } focusManager || focusManager.GetFocusedElement() != null)
        {
            return;
        }

        if (!CanReturnToControl() || _control?.Focus() != true)
        {
            _focusActiveNode();
        }
    }, DispatcherPriority.Loaded);

    /// <summary>
    /// Does the last focused control still show the active node. A control outside of nodes, for example the search field, can always be used.
    /// </summary>
    /// <remarks>
    /// Rows of the tree are reused, so the same control can show another node now. Also a wizard or a dialog could activate another node,
    /// and the focus would make the old one active again.
    /// </remarks>
    private bool CanReturnToControl() =>
        _control != null
        && _page.IsVisualAncestorOf(_control)
        && GetNode(_control) == _node
        && (_node == null || _node == (_page.DataContext as QDocument)?.ActiveNode);

    /// <summary>
    /// Moves the focus from a closed page to the start page. If another tab is opened, it takes the focus itself.
    /// </summary>
    /// <remarks>
    /// The window remembers the last focused control even after its removal, so the closed package would stay in memory.
    /// </remarks>
    public static void Leave(TopLevel window) => Dispatcher.UIThread.Post(() =>
    {
        if (window.FocusManager?.GetFocusedElement() == null)
        {
            window.FindDescendant<StartPageView>()?.FindDescendant<InputElement>(item => item is { Focusable: true, IsEffectivelyVisible: true })?.Focus();
        }
    }, DispatcherPriority.Background);
}
