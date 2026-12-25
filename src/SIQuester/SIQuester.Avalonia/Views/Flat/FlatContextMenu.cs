using Avalonia.Controls;
using Avalonia.Input;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Views.Tree;
using SIQuester.ViewModel;
using Resources = SIQuester.Properties.Resources;

namespace SIQuester.Mac.Views.Flat;

/// <summary>
/// Creates context menus of tiles.
/// </summary>
/// <remarks>
/// The menu has the same commands as the menu of the tree, but neighbour tiles are often placed side by side,
/// and tiles are moved in the same way as arrow keys do it: also to neighbour themes and rounds.
/// </remarks>
/// <param name="document">Document which contains tiles.</param>
/// <param name="mover">Moves tiles.</param>
/// <param name="edit">Starts editing of the active node.</param>
internal sealed class FlatContextMenu(QDocument document, FlatMover mover, Action edit)
{
    /// <summary>
    /// Creates a menu for the active node.
    /// </summary>
    /// <param name="node">Active node.</param>
    /// <param name="isHorizontal">Neighbours of the node are placed to the left and to the right of it. Otherwise they are above and below.</param>
    public MenuFlyout Create(IItemViewModel node, bool isHorizontal) => TreeContextMenu.Create(
        [TreeContextMenu.Item(Loc.T("Изменить", "Edit"), edit, "app_edit", gesture: new KeyGesture(Key.Enter))],
        TreeContextMenu.GetAddItems(document, node, isHorizontal),
        TreeContextMenu.GetQuestionItems(document, node),
        TreeContextMenu.GetPriceItems(document, node),
        TreeContextMenu.GetClipboardItems(document, node),
        GetMoveItems(node, isHorizontal),
        TreeContextMenu.GetRemoveItems(document, node));

    private IEnumerable<MenuItem> GetMoveItems(IItemViewModel node, bool isHorizontal)
    {
        if (node is PackageViewModel)
        {
            yield break;
        }

        yield return isHorizontal
            ? MoveItem(Resources.MoveLeft, "app_left", Key.Left, NavigationDirection.Left)
            : MoveItem(Resources.MoveUp, "app_up", Key.Up, NavigationDirection.Up);

        yield return isHorizontal
            ? MoveItem(Resources.MoveRight, "app_right", Key.Right, NavigationDirection.Right)
            : MoveItem(Resources.MoveDown, "app_down", Key.Down, NavigationDirection.Down);

        MenuItem MoveItem(string header, string icon, Key key, NavigationDirection direction) => TreeContextMenu.Item(
            header,
            () => mover.Move(node, direction),
            icon,
            "IconMoveBrush",
            new KeyGesture(key, KeyModifiers.Alt),
            mover.CanMove(node, direction));
    }
}
