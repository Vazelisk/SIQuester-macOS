using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using SIQuester.Mac.Views.Flat;
using SIQuester.Mac.Views.Tree;
using SIQuester.Model;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Views;

/// <content>
/// Editors of the selected node: the fixed panel, the floating panel and the field over a tile.
/// </content>
public sealed partial class FlatDocView
{
    private const double MaximumDefaultPanelWidth = 400;
    private const double MinimumPanelWidth = 280;
    private const double MinimumTilesWidth = 160;

    /// <summary>
    /// Part of the page which is occupied by the panel in a small window.
    /// </summary>
    private const double PanelShare = 0.4;

    /// <summary>
    /// Width of the edit panel selected by the user. It is common for all documents and is kept until the application is closed.
    /// Null means that the width depends on the window.
    /// </summary>
    private static double? _panelWidth;

    private readonly InlineEditor _inlineEditor;
    private FloatingPanel? _floatingPanel;
    private FieldPlace? _requestedField;
    private bool _isPanelUpdatePosted;

    private ColumnDefinition PanelColumn => root.ColumnDefinitions[2];

    /// <summary>
    /// Forgets the state which is common for all documents. Used by tests.
    /// </summary>
    internal static void ResetPanels()
    {
        _panelWidth = null;
        FloatingPanel.Reset();
    }

    /// <summary>
    /// Moves the focus to editors of the selected node. Opens the edit panel when editors are not shown.
    /// </summary>
    private void StartEditing()
    {
        if (_settings == null)
        {
            return;
        }

        if (_settings.Edit == EditMode.None)
        {
            _settings.Edit = EditMode.FixedPanel;
        }

        Schedule(UpdateParts.Selection | UpdateParts.ScrollToSelection | UpdateParts.StartEditing);
    }

    /// <summary>
    /// Shows all fields of the selected node: a found text must be visible and take the keyboard,
    /// otherwise Backspace meant for a letter would delete the question.
    /// </summary>
    /// <returns>Has the edit panel been opened.</returns>
    internal bool ShowEditors()
    {
        if (_settings?.Edit == EditMode.FloatPanel)
        {
            _floatingPanel?.SetExpanded(true);
        }

        if (_settings?.Edit != EditMode.None)
        {
            return false;
        }

        _settings.Edit = EditMode.FixedPanel;
        return true;
    }

    /// <summary>
    /// Goes to the next or to the previous question. When a field of the panel is being edited, the same field of the other question gets the focus:
    /// for example, answers of all questions can be typed one after another.
    /// </summary>
    private void GoToQuestion(bool isNext)
    {
        if (_document == null || _navigator.GetQuestion(_document, _document.ActiveNode, isNext) is not { } question)
        {
            return;
        }

        var panel = panelHost.IsKeyboardFocusWithin ? editPanel : _floatingPanel?.Editors is { IsKeyboardFocusWithin: true } editors ? editors : null;
        var isEditing = _inlineEditor.Node != null || panel?.FocusedField != null;
        _requestedField = panel?.FocusedField;
        Select(question);

        if (isEditing)
        {
            Schedule(UpdateParts.StartEditing);
        }
    }

    private void UpdateEditors(bool startEditing)
    {
        if (_document == null || _settings == null)
        {
            return;
        }

        var node = _document.ActiveNode;
        var activated = GetActivatedPart(node);
        var hadFocus = panelHost.IsKeyboardFocusWithin || _floatingPanel?.IsKeyboardFocusWithin == true;

        var field = _requestedField;
        _requestedField = null;

        UpdateFloatingPanel(_settings.Edit == EditMode.FloatPanel ? node : null);

        if (_settings.Edit == EditMode.FixedPanel && !startEditing && !hadFocus && activated == ActivatedPart.None)
        {
            UpdatePanelLater();
            return;
        }

        editPanel.SetNode(_settings.Edit == EditMode.FixedPanel ? node : null);

        switch (_settings.Edit)
        {
            case EditMode.FixedPanel when startEditing:
                editPanel.FocusField(field);
                break;

            case EditMode.FixedPanel when activated != ActivatedPart.None:
                FocusNewItemLater(editPanel);
                break;

            case EditMode.FloatPanel when activated == ActivatedPart.Field:
                _floatingPanel?.SetExpanded(true); // There is no field for it near the tile
                break;

            case EditMode.FloatPanel when activated == ActivatedPart.Node && node is QuestionViewModel && _floatingPanel?.IsExpanded == true:
                FocusNewItemLater(_floatingPanel.Editors);
                break;

            case EditMode.FloatPanel when field != null && _floatingPanel?.IsExpanded == true:
                _floatingPanel.Editors.FocusField(field);
                break;

            case EditMode.FloatPanel when (startEditing || activated == ActivatedPart.Node) && node != null:
                QDocument.ActivatedObject = null;
                OpenInlineEditor(node);
                break;

            case EditMode.None when activated == ActivatedPart.Field:
                _settings.Edit = EditMode.FixedPanel; // The added field must be filled
                break;

            case EditMode.None when activated == ActivatedPart.Node:
                QDocument.ActivatedObject = null; // The new tile is selected, there is nothing to focus
                break;

            default:
                if (hadFocus)
                {
                    FocusTilesIfNothingFocused(); // The focused editor has been removed together with its node
                }

                break;
        }
    }

    /// <summary>
    /// Shows editors of the selected node when there is nothing more important to do. Creating of editors takes more time than selecting of a tile,
    /// so the selection would lag behind a pressed arrow key.
    /// </summary>
    private void UpdatePanelLater()
    {
        if (_isPanelUpdatePosted)
        {
            return;
        }

        _isPanelUpdatePosted = true;

        Dispatcher.UIThread.Post(
            () =>
            {
                _isPanelUpdatePosted = false;

                if (_document != null && _settings?.Edit == EditMode.FixedPanel)
                {
                    editPanel.SetNode(_document.ActiveNode);
                }
            },
            DispatcherPriority.Background);
    }

    /// <summary>
    /// Keyboard navigation must work when the user has not clicked anything yet or when the focused control has disappeared.
    /// </summary>
    private void FocusTilesIfNothingFocused()
    {
        if (IsEffectivelyVisible && TopLevel.GetTopLevel(this)?.FocusManager is { } focusManager && focusManager.GetFocusedElement() == null)
        {
            FocusTiles();
        }
    }

    #region New items

    /// <summary>
    /// Defines what has just been created by a command and must get the focus.
    /// </summary>
    private enum ActivatedPart
    {
        None,

        /// <summary>
        /// The active node itself.
        /// </summary>
        Node,

        /// <summary>
        /// Something inside the active node: a text, an author, a comment.
        /// </summary>
        Field,
    }

    private static ActivatedPart GetActivatedPart(IItemViewModel? node)
    {
        if (node == null || QDocument.ActivatedObject is not { } item)
        {
            return ActivatedPart.None;
        }

        if (item == node)
        {
            return ActivatedPart.Node;
        }

        if (item is ContentItemViewModel { Owner: { } content })
        {
            // A new question has a single text. The same object is activated when a text is added to an existing question or to a complex answer
            return content.Owner != node ? ActivatedPart.None
                : content.Count == 1 && node is QuestionViewModel owner && content == NodeCommands.GetBody(owner) ? ActivatedPart.Node
                : ActivatedPart.Field;
        }

        var info = node.Info;

        return item == info.Authors || item == info.Sources || item == info.Comments || item == info.ShowmanComments || (node is QuestionViewModel question && item == question.Wrong)
            ? ActivatedPart.Field
            : ActivatedPart.None;
    }

    /// <summary>
    /// The new item is focused by its own editor. When it has no suitable one, the focus is moved to the main field of the node.
    /// </summary>
    private void FocusNewItemLater(NodeEditPanel panel) => Dispatcher.UIThread.Post(
        () =>
        {
            if (GetActivatedPart(panel.Node) != ActivatedPart.None)
            {
                QDocument.ActivatedObject = null;
                panel.FocusField();
            }
        },
        DispatcherPriority.Background);

    #endregion

    #region Fixed panel

    private void ApplyEditMode(EditMode mode)
    {
        if (_shown?.Edit == mode)
        {
            return;
        }

        var hasPanel = mode == EditMode.FixedPanel;

        if (!hasPanel && panelHost.IsKeyboardFocusWithin)
        {
            FocusTiles();
        }

        splitter.IsVisible = panelHost.IsVisible = hasPanel;
        UpdatePanelWidth();
        UpdateLayout(); // Rows are built for the new width of the tiles
    }

    /// <summary>
    /// Fits the panel to the window: tiles must not disappear when the window becomes smaller.
    /// </summary>
    private void UpdatePanelWidth()
    {
        if (!panelHost.IsVisible)
        {
            PanelColumn.MinWidth = 0;
            PanelColumn.Width = new GridLength(0);
            return;
        }

        var available = Math.Max(0, root.Bounds.Width - splitter.Width);
        var maximum = Math.Max(0, available - MinimumTilesWidth);
        var width = _panelWidth ?? Math.Min(MaximumDefaultPanelWidth, available * PanelShare);

        PanelColumn.MaxWidth = maximum;
        PanelColumn.MinWidth = Math.Min(MinimumPanelWidth, maximum);
        PanelColumn.Width = new GridLength(Math.Clamp(width, PanelColumn.MinWidth, maximum));
    }

    #endregion

    #region Floating panel

    private void UpdateFloatingPanel(IItemViewModel? node)
    {
        if (node == null)
        {
            _inlineEditor.Close(InlineEditResult.FocusLost);

            if (_floatingPanel != null)
            {
                _floatingPanel.SetNode(null);
                _floatingPanel.IsVisible = false;
            }

            return;
        }

        if (_floatingPanel == null)
        {
            _floatingPanel = new FloatingPanel();
            _floatingPanel.Resized += PlaceOverlays;
            _floatingPanel.Editors.EditingFinished += FocusTiles;
            overlay.Children.Add(_floatingPanel);
        }

        if (_inlineEditor.Node != null && _inlineEditor.Node != node)
        {
            _inlineEditor.Close(InlineEditResult.FocusLost);
        }

        _floatingPanel.SetNode(node);
        UpdateLayout();
        PlaceOverlays();
    }

    /// <summary>
    /// Keeps the floating panel and the field near the selected tile. Called from scrolling events, so it must not start a new layout pass.
    /// </summary>
    private void PlaceOverlays()
    {
        if (_settings?.Edit != EditMode.FloatPanel || _document?.ActiveNode is not { } node || _floatingPanel == null)
        {
            return;
        }

        var cell = FindCell(node);
        var area = cell == null ? default : GetArea(cell);
        var isVisible = cell != null && area.Bottom > 4 && area.Top < overlay.Bounds.Height - 4 && area.Right > 4 && area.Left < overlay.Bounds.Width - 4;

        _inlineEditor.Place(isVisible ? GetArea(cell!.EditedPart) : null);
        _floatingPanel.IsVisible = isVisible;

        if (isVisible)
        {
            _floatingPanel.Place(area, overlay.Bounds.Size, double.IsNaN(cell!.Cell.Width));
        }
    }

    /// <summary>
    /// Hides the panel while something is being dragged: it could cover the place for it.
    /// </summary>
    /// <param name="isMedia">Media are dragged. They can be dropped to editors of the panel, so the panel with editors stays visible.</param>
    private void HideFloatingPanel(bool isMedia)
    {
        if (_floatingPanel != null && !(isMedia && _floatingPanel.IsExpanded))
        {
            _floatingPanel.IsVisible = false;
        }
    }

    #endregion

    #region Field over a tile

    private void OpenInlineEditor(IItemViewModel node)
    {
        if (!InlineEditor.CanEdit(node))
        {
            return;
        }

        ScrollToNode(node);

        if (FindCell(node) is { } cell)
        {
            _inlineEditor.Open(cell, GetArea(cell.EditedPart));
            PlaceOverlays();
        }
    }

    private void OnInlineEditorClosed(InlineEditResult result)
    {
        if (result == InlineEditResult.FocusLost)
        {
            FocusTilesIfNothingFocused(); // The field is closed without the user when another node is selected by a command
            return;
        }

        FocusTiles();

        switch (result)
        {
            case InlineEditResult.Up:
                Select(_navigator.GetNext(TilesLayout, _document?.ActiveNode, NavigationDirection.Up), true);
                break;

            case InlineEditResult.Down:
                Select(_navigator.GetNext(TilesLayout, _document?.ActiveNode, NavigationDirection.Down), true);
                break;

            case InlineEditResult.Next:
                EditNext(NavigationDirection.Right);
                break;

            case InlineEditResult.Previous:
                EditNext(NavigationDirection.Left);
                break;
        }
    }

    /// <summary>
    /// Edits the next tile: prices and names can be typed one after another.
    /// </summary>
    private void EditNext(NavigationDirection direction)
    {
        var node = _document?.ActiveNode;

        do
        {
            node = _navigator.GetNext(TilesLayout, node, direction);
        }
        while (node != null && !InlineEditor.CanEdit(node));

        if (node != null)
        {
            Select(node);
            StartEditing();
        }
    }

    #endregion
}
