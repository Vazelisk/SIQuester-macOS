using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using SIPackages;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Views.Editors;
using SIQuester.Mac.Views.Flat;
using SIQuester.Mac.Views.Tree;
using SIQuester.Model;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Views;

/// <content>
/// Selection of tiles with the mouse and the keyboard, context menu.
/// </content>
public sealed partial class FlatDocView
{
    /// <summary>
    /// Nodes which are collapsed in the tree view and have been expanded only to be selected here.
    /// </summary>
    private readonly HashSet<IItemViewModel> _expandedNodes = [];

    private readonly FlatNavigator _navigator = new();
    private readonly FlatMover _mover;
    private bool _isScrollBlocked;
    private bool _isDoubleClick;

    /// <summary>
    /// Context menu which was opened last.
    /// </summary>
    internal MenuFlyout? TileMenu { get; private set; }

    /// <summary>
    /// Makes the node active.
    /// </summary>
    private void Select(IItemViewModel node)
    {
        for (var owner = node.Owner; owner != null; owner = owner.Owner)
        {
            Expand(owner);
        }

        _document?.Navigate.Execute(node);
    }

    /// <summary>
    /// The document selects items of collapsed nodes with a delay: the tree view needs time to show them. There is nothing to wait for here.
    /// </summary>
    private void Expand(IItemViewModel node)
    {
        if (node is not QuestionViewModel && !node.IsExpanded)
        {
            node.IsExpanded = true;
            _expandedNodes.Add(node);
        }
    }

    /// <summary>
    /// Returns the tree to the state in which the user has left it. The active node stays visible.
    /// </summary>
    private void CollapseExpandedNodes(QDocument document)
    {
        foreach (var node in _expandedNodes)
        {
            if (!NodeCommands.IsInside(document.ActiveNode, node))
            {
                node.IsExpanded = false;
            }
        }

        _expandedNodes.Clear();
    }

    /// <summary>
    /// Moves the keyboard focus to tiles. The text being typed is written because its field loses the focus.
    /// </summary>
    internal void FocusTiles() => tiles.Focus(NavigationMethod.Directional);

    private void OnTilesFocused(object? sender, FocusChangedEventArgs e)
    {
        if (_document != null)
        {
            // Lists inside the question are not being edited any more: files are pasted to the question itself
            _document.ActiveItem = null;
        }
    }

    #region Mouse

    private void OnTilesPressed(object? sender, PointerPressedEventArgs e)
    {
        FocusTiles();
        _navigator.Reset();

        if ((e.Source as Visual)?.FindAncestor<FlatCellView>() is not { } cell || cell.Cell.Kind == FlatCellKind.Add)
        {
            return;
        }

        // The cell is under the pointer, so it must not move
        _isScrollBlocked = true;

        try
        {
            Select(cell.Node);
        }
        finally
        {
            _isScrollBlocked = false;
        }

        e.Handled = true;

        if (!cell.Cell.IsNode || !e.GetCurrentPoint(tiles).Properties.IsLeftButtonPressed)
        {
            return;
        }

        if (OperatingSystem.IsMacOS() && e.KeyModifiers == KeyModifiers.Control)
        {
            ShowContextMenu(true); // Control+click is a right click on a Mac
        }
        else if (cell.Node is not PackageViewModel)
        {
            ItemDrag.Prepare(cell, cell.Node, NodeCommands.GetTitle(cell.Node), e);
        }

        _isDoubleClick = e.ClickCount == 2;
    }

    /// <summary>
    /// Editing starts when the button is released: a pressed tile can be dragged. The event is not received after dragging.
    /// </summary>
    private void OnTilesReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (e.InitialPressMouseButton != MouseButton.Left
            || (tiles.InputHitTest(e.GetPosition(tiles)) as Visual)?.FindAncestor<FlatCellView>() is not { Cell.IsNode: true, Node: var node }
            || node != _document?.ActiveNode)
        {
            return;
        }

        // With the floating panel a single click on a tile is enough, as in the original editor
        if (_isDoubleClick || (_settings?.Edit == EditMode.FloatPanel && node is QuestionViewModel or ThemeViewModel))
        {
            StartEditing();
        }
    }

    private void OnContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        var isAtPointer = e.TryGetPosition(tiles, out var point);

        if (isAtPointer && GetNodeAt(point) is { } node && node != _document?.ActiveNode)
        {
            Select(node);
        }

        ShowContextMenu(isAtPointer);
        e.Handled = true;
    }

    /// <summary>
    /// Finds the node under the pointer. An empty place belongs to its theme or round, the area below the tiles belongs to the package.
    /// </summary>
    private IItemViewModel? GetNodeAt(Point point) =>
        HitTest(point) is { } hit ? hit.Cell?.Node ?? (hit.IsBelow ? _document?.Package : hit.Block.Owner) : _document?.Package;

    private void ShowContextMenu(bool isAtPointer)
    {
        if (_document is not { ActiveNode: { } node } document)
        {
            return;
        }

        TileMenu = new FlatContextMenu(document, _mover, StartEditing).Create(node, IsHorizontal(node));
        TileMenu.Closed += (_, _) => FocusTiles();
        TileMenu.ShowAt(isAtPointer ? tiles : FindCell(node) ?? (Control)tiles, isAtPointer);
    }

    /// <summary>
    /// Are neighbours of the node placed to the left and to the right of it. Otherwise they are above and below.
    /// </summary>
    private bool IsHorizontal(IItemViewModel node) => node switch
    {
        QuestionViewModel => true,
        ThemeViewModel => _shown?.Mode == FlatLayoutMode.List,
        _ => _shown is (FlatScale.Round, FlatLayoutMode.Table, _)
    };

    #endregion

    #region Keyboard

    /// <summary>
    /// Processes keys which work both in tiles and in the edit panel.
    /// </summary>
    private void OnPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        // The plus sign is typed with Shift
        if (e.KeyModifiers == PlatformKeys.CommandModifier || (e.Key == Key.OemPlus && e.KeyModifiers == (PlatformKeys.CommandModifier | KeyModifiers.Shift)))
        {
            switch (e.Key)
            {
                case Key.OemPlus:
                case Key.Add:
                    ChangeScale(1);
                    e.Handled = true;
                    break;

                case Key.OemMinus:
                case Key.Subtract:
                    ChangeScale(-1);
                    e.Handled = true;
                    break;
            }
        }
        else if (e.KeyModifiers == (PlatformKeys.CommandModifier | KeyModifiers.Alt) && e.Key is Key.Left or Key.Right)
        {
            GoToQuestion(e.Key == Key.Right);
            e.Handled = true;
        }
    }

    private void ChangeScale(int shift)
    {
        if (_settings != null)
        {
            var scale = Math.Max((int)FlatScale.Round, (int)_settings.FlatScale) + shift;
            _settings.FlatScale = (FlatScale)Math.Clamp(scale, (int)FlatScale.Round, (int)FlatScale.Question);
        }
    }

    private void OnTilesKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Handled || _document == null || e.Source != tiles)
        {
            return;
        }

        if (GetDirection(e.Key) is { } direction)
        {
            e.Handled = e.KeyModifiers switch
            {
                KeyModifiers.None => Select(_navigator.GetNext(TilesLayout, _document.ActiveNode, direction), true),
                KeyModifiers.Alt => Move(direction),
                var modifiers when modifiers == PlatformKeys.CommandModifier => Select(GetFarNode(direction), true),
                _ => false
            };

            return;
        }

        if (e.KeyModifiers == PlatformKeys.CommandModifier)
        {
            e.Handled = e.Key switch
            {
                Key.Home => Select(_navigator.GetEdge(TilesLayout, false), true),
                Key.End => Select(_navigator.GetEdge(TilesLayout, true), true),
                Key.D => Duplicate(),
                _ => false
            };
        }
        else if (e.KeyModifiers == KeyModifiers.None)
        {
            e.Handled = OnTilesKeyDown(e.Key);
        }
    }

    private bool OnTilesKeyDown(Key key)
    {
        switch (key)
        {
            case Key.Home:
            case Key.End:
                return Select(_navigator.GetRowEdge(TilesLayout, _document?.ActiveNode, key == Key.End), true);

            case Key.PageUp:
            case Key.PageDown:
                var direction = key == Key.PageDown ? NavigationDirection.Down : NavigationDirection.Up;
                return Select(_navigator.GetPage(TilesLayout, _document?.ActiveNode, direction, GetVisibleRowCount()), true);

            case Key.Enter:
            case Key.F2:
                StartEditing();
                return true;

            // As in the tree
            case Key.Space when _document?.ActiveNode is QuestionViewModel { Model.Price: not Question.InvalidPrice } question:
                EditCommands.Execute(_document.PlayQuestion, question);
                return true;

            case Key.Back:
            case Key.Delete:
                if (!SelectShownOwner())
                {
                    EditCommands.Execute(_document?.Delete);
                }

                return true;

            // Editors are the next stop after tiles, as in the fixed panel. Escape returns to tiles and then hides the editors
            case Key.Tab when _floatingPanel is { IsVisible: true, IsExpanded: false }:
                _floatingPanel.SetExpanded(true);
                _floatingPanel.Editors.FocusField();
                return true;

            case Key.Escape when _floatingPanel is { IsVisible: true, IsExpanded: true }:
                _floatingPanel.SetExpanded(false);
                return true;

            default:
                return false;
        }
    }

    /// <summary>
    /// Questions have no tiles at the smallest scale, but one of them can be active: it has been found or selected before.
    /// The user does not see it, so commands which delete the active node must not touch it.
    /// </summary>
    /// <returns>Has the theme of the invisible question been selected instead.</returns>
    internal bool SelectShownOwner() =>
        _settings?.FlatScale <= FlatScale.Round && _document?.ActiveNode is QuestionViewModel { OwnerTheme: { } theme } && Select(theme, true);

    private static NavigationDirection? GetDirection(Key key) => key switch
    {
        Key.Left => NavigationDirection.Left,
        Key.Right => NavigationDirection.Right,
        Key.Up => NavigationDirection.Up,
        Key.Down => NavigationDirection.Down,
        _ => null
    };

    /// <summary>
    /// Cmd+arrows: the edge of the row or of the package.
    /// </summary>
    private IItemViewModel? GetFarNode(NavigationDirection direction) => direction switch
    {
        NavigationDirection.Left => _navigator.GetRowEdge(TilesLayout, _document?.ActiveNode, false),
        NavigationDirection.Right => _navigator.GetRowEdge(TilesLayout, _document?.ActiveNode, true),
        NavigationDirection.Up => _navigator.GetEdge(TilesLayout, false),
        _ => _navigator.GetEdge(TilesLayout, true)
    };

    private int GetVisibleRowCount() => Math.Max(1, GetRowViews().Count(row => GetArea(row) is var area && area.Top >= 0 && area.Bottom <= tiles.Bounds.Height) - 1);

    /// <summary>
    /// Selects the node found by the keyboard. The key is always processed, so it does not scroll the view when there is nothing to select.
    /// </summary>
    private bool Select(IItemViewModel? node, bool isHandled)
    {
        if (node != null)
        {
            Select(node);
        }

        return isHandled;
    }

    private bool Duplicate()
    {
        if (_document?.ActiveNode is { } node)
        {
            EditorUi.Execute(() => NodeCommands.Duplicate(node));
        }

        return true;
    }

    /// <summary>
    /// Moves the selected node.
    /// </summary>
    private bool Move(NavigationDirection direction)
    {
        if (_document?.ActiveNode is { } node)
        {
            EditorUi.Execute(() => _mover.Move(node, direction));
        }

        return true;
    }

    #endregion
}
