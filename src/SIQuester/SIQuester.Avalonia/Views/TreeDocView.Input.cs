using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using SIPackages;
using SIQuester.Mac.Controls;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Views.Editors;
using SIQuester.Mac.Views.Tree;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Views;

/// <summary>
/// Focus, keyboard and pointer.
/// </summary>
public sealed partial class TreeDocView
{
    /// <summary>
    /// The user works in the tree: the focus was here before it disappeared or moved to a menu.
    /// </summary>
    private bool _hasFocus;

    #region Focus

    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);
        _hasFocus = true;

        // A click must not scroll: the control under the pointer would move away
        if (e.NavigationMethod != NavigationMethod.Pointer && e.Source is Control control and not TreeRowView)
        {
            control.BringIntoView();
        }
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);

        // The focus disappears together with a removed row and moves to menus for a while: these are not reasons to forget it
        if (e.NewFocusedElement is Visual element && !this.IsVisualAncestorOf(element) && element.FindAncestor<Visual>(visual => visual is PopupRoot or OverlayPopupHost) == null)
        {
            _hasFocus = false;
        }
    }

    #endregion

    #region Keyboard

    private void OnPanelKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Source is not Control source || source.FindAncestor<TreeRowView>() is not { Row: { } row } view)
        {
            return;
        }

        if (source is NumberBox && source.Classes.Contains("treeField"))
        {
            // The box writes or restores its value itself
            if (e.Key is Key.Enter or Key.Escape)
            {
                view.Focus();
                e.Handled = true;
            }
        }
        else if (e.Handled)
        {
            return;
        }
        else if (source == view)
        {
            e.Handled = OnRowKeyDown(row, view, e.Key, e.KeyModifiers);
        }
        else if (e.Key == Key.Escape)
        {
            if (source is TextBox box && box.Classes.Contains("treeField"))
            {
                // Forget the typed text
                BindingOperations.GetBindingExpressionBase(box, TextBox.TextProperty)?.UpdateTarget();
            }

            view.Focus();
            e.Handled = true;
        }
        else if (e.Key == Key.Enter && source is TextBox { AcceptsReturn: false } field && (field.Classes.Contains("treeField") || field.FindAncestor<SuggestBox>() != null))
        {
            view.Focus(); // The text is written when the field loses the focus
            e.Handled = true;
        }
    }

    private bool OnRowKeyDown(TreeRow row, TreeRowView view, Key key, KeyModifiers modifiers)
    {
        if (_rows == null || _document.Value is not { } document)
        {
            return false;
        }

        switch (key, modifiers)
        {
            case (Key.Up, KeyModifiers.None):
                SelectRow(row.Index > 0 ? _rows[row.Index - 1] : null);
                return true;

            case (Key.Down, KeyModifiers.None):
                SelectRow(row.Index < _rows.Count - 1 ? _rows[row.Index + 1] : null);
                return true;

            case (Key.Up, KeyModifiers.Alt):
            case (Key.Down, KeyModifiers.Alt):
                NodeCommands.MoveBy(row.Node, key == Key.Up ? -1 : 1);
                return true;

            case (Key.Left, KeyModifiers.None):
                if (row.Node.IsExpanded && row.IsExpandable)
                {
                    row.Node.IsExpanded = false;
                }
                else
                {
                    SelectRow(_rows.GetParent(row));
                }

                return true;

            case (Key.Right, KeyModifiers.None):
                if (!row.Node.IsExpanded)
                {
                    row.Node.IsExpanded = row.IsExpandable;
                }
                else if (row.HasChildren)
                {
                    SelectRow(_rows[row.Index + 1]);
                }

                return true;

            case (Key.Left, KeyModifiers.Alt):
            case (Key.Right, KeyModifiers.Alt):
                NodeCommands.SetExpanded(row.Node, key == Key.Right, true);
                return true;

            case (Key.Home, KeyModifiers.None):
                SelectRow(_rows[0]);
                return true;

            case (Key.End, KeyModifiers.None):
                SelectRow(_rows[^1]);
                return true;

            case (Key.PageUp, KeyModifiers.None):
            case (Key.PageDown, KeyModifiers.None):
                SelectRow(_panel.GetRowOnNextPage(row, key == Key.PageDown));
                return true;

            case (Key.Enter, KeyModifiers.None):
            case (Key.F2, KeyModifiers.None):
                view.StartEditing();
                return true;

            case (Key.Space, KeyModifiers.None) when row.Node is QuestionViewModel { Model.Price: not Question.InvalidPrice } question:
                document.PlayQuestion.Execute(question);
                return true;

            case (Key.Back, KeyModifiers.None):
            case (Key.Delete, KeyModifiers.None):
                document.Delete.Execute(null);
                return true;

            case (Key.D, _) when modifiers == PlatformKeys.CommandModifier:
                NodeCommands.Duplicate(row.Node);
                return true;

            default:
                return false;
        }
    }

    /// <summary>
    /// Selects the row with the keyboard.
    /// </summary>
    private void SelectRow(TreeRow? row)
    {
        if (row != null && _document.Value is { } document)
        {
            EditScope.SelectNode(document, row.Node);
            ShowRow(row, view => view.Focus(NavigationMethod.Directional));
        }
    }

    #endregion

    #region Pointer

    private static bool IsInside<T>(RoutedEventArgs e) where T : class => (e.Source as Visual)?.FindAncestor<T>() != null;

    /// <summary>
    /// A double click inside an editor belongs to this editor even if it does nothing there: the row must not be collapsed under the pointer.
    /// </summary>
    private static bool IsInsideEditor(RoutedEventArgs e) =>
        IsInside<TextBox>(e) || IsInside<Button>(e) || IsInside<ComboBox>(e) || IsInside<InfoHost>(e) || IsInside<QuestionParametersView>(e) || IsInside<AnswersView>(e);

    private static TreeRowView? GetView(RoutedEventArgs e) => (e.Source as Visual)?.FindAncestor<TreeRowView>();

    private void OnRowPressed(object? sender, PointerPressedEventArgs e)
    {
        if (GetView(e) is not { Row.Node: { } node } view || IsInside<TreeExpander>(e) || _document.Value is not { } document)
        {
            return;
        }

        EditScope.SelectNode(document, node);

        if (!e.GetCurrentPoint(view).Properties.IsLeftButtonPressed)
        {
            // Other buttons do not move the focus. But a text pasted from the menu of a field is written only when the field loses the focus
            (e.Source as Visual)?.FindAncestor<InputElement>(element => element is { Focusable: true, IsEffectivelyEnabled: true })?.Focus(NavigationMethod.Pointer);
        }
        else if (!e.Handled && node is not PackageViewModel)
        {
            ItemDrag.Prepare(view, node, NodeCommands.GetTitle(node), e);
        }
    }

    private void OnRowDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (GetView(e) is not { Row: { IsExpandable: true, Node: { } node } } view || IsInside<TreeExpander>(e) || IsInsideEditor(e))
        {
            return;
        }

        if (node is QuestionViewModel { IsExpanded: false })
        {
            view.StartEditing(e.Source as Visual);
        }
        else
        {
            node.IsExpanded = !node.IsExpanded;
        }

        e.Handled = true;
    }

    private void OnRowContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        if (GetView(e) is not { Row.Node: { } node } view || _document.Value is not { } document)
        {
            return;
        }

        EditScope.SelectNode(document, node);

        if (!view.IsKeyboardFocusWithin)
        {
            view.Focus(NavigationMethod.Pointer);
        }

        TreeContextMenu.Create(document, node).ShowAt(view, e.TryGetPosition(view, out _));
        e.Handled = true;
    }

    #endregion
}
