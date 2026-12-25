using Avalonia;
using Avalonia.Automation;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Interactivity;
using Avalonia.Threading;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Views.Flat;
using SIQuester.Mac.Views.Tree;
using SIQuester.Model;
using SIQuester.ViewModel;
using System.ComponentModel;

namespace SIQuester.Mac.Views;

/// <summary>
/// Shows the package as tiles: rounds, themes and questions at different scales, with editing in a side panel or right in the tiles.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>The whole view is a virtualized list of rows prepared by <see cref="FlatLayoutBuilder" />.</item>
/// <item>The view reads the package again after every change recorded for undo, so it always shows the actual state, whoever has changed it.</item>
/// <item>Selection is the active node of the document. The keyboard focus stays on the whole tile area, not on separate tiles.</item>
/// </list>
/// </remarks>
public sealed partial class FlatDocView : UserControl
{
    /// <summary>
    /// Defines what must be updated.
    /// </summary>
    [Flags]
    private enum UpdateParts
    {
        None = 0,

        /// <summary>
        /// Selection marks and editors of the selected node.
        /// </summary>
        Selection = 1,

        /// <summary>
        /// Rows, tiles, files of the package.
        /// </summary>
        Package = 2,

        /// <summary>
        /// Scroll to the selected node.
        /// </summary>
        ScrollToSelection = 4,

        /// <summary>
        /// Move the focus to editors of the selected node.
        /// </summary>
        StartEditing = 8,
    }

    private readonly AvaloniaList<FlatRow> _rows = [];
    private readonly FlatViewContext _context = new();
    private readonly NodeTracker _tracker = new();

    private QDocument? _document;
    private AppSettings? _settings;
    private (FlatScale Scale, FlatLayoutMode Mode, EditMode Edit)? _shown;
    private double _shownWidth;
    private UpdateParts _scheduled;
    private bool _isUpdatePosted;
    private bool _isAttached;

    public FlatDocView()
    {
        InitializeComponent();

        rowsHost.ItemTemplate = new FuncDataTemplate<FlatRow>((row, _) => row == null ? null : new FlatRowView(row, _context));
        rowsHost.ItemsSource = _rows;

        root.SizeChanged += (_, _) => UpdatePanelWidth();
        scroller.SizeChanged += (_, _) => Schedule(UpdateParts.Package);
        scroller.ScrollChanged += (_, _) => OnScrolled();
        splitter.DragCompleted += (_, _) => _panelWidth = PanelColumn.ActualWidth;
        editPanel.EditingFinished += FocusTiles;
        editPanel.QuestionRequested += GoToQuestion;
        roundStrip.RoundRequested += round => ShowRound(round, true);
        addRoundButton.Click += (_, _) => EditCommands.Execute(_document?.Package.AddRound);

        AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);
        tiles.AddHandler(PointerPressedEvent, OnTilesPressed);
        tiles.AddHandler(PointerReleasedEvent, OnTilesReleased);
        tiles.AddHandler(ContextRequestedEvent, OnContextRequested);
        tiles.AddHandler(KeyDownEvent, OnTilesKeyDown);
        tiles.GotFocus += OnTilesFocused;

        _mover = new FlatMover(_context, _tracker);
        _inlineEditor = new InlineEditor(overlay);
        _inlineEditor.Closed += OnInlineEditorClosed;

        InitializeDragging();
    }

    /// <summary>
    /// Current arrangement of tiles.
    /// </summary>
    internal FlatLayout TilesLayout => _context.Layout;

    #region Hosting

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _isAttached = true;
        Subscribe();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _isAttached = false;
        Unsubscribe();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        Unsubscribe();
        Subscribe();
    }

    private void Subscribe()
    {
        if (!_isAttached || _document != null || DataContext is not QDocument document)
        {
            return;
        }

        _document = document;
        _settings = AppSettings.Default;
        _dropTargets = new FlatDropTargets(document, GetArea, GetRowViews, _tracker.AddMove);

        _document.PropertyChanged += Document_PropertyChanged;
        _document.OperationsManager.Changed += OnPackageChanged;
        _settings.PropertyChanged += Settings_PropertyChanged;

        EditScope.SetNode(tiles, document.ActiveNode);
        Schedule(UpdateParts.Package | UpdateParts.Selection | UpdateParts.ScrollToSelection);
        Dispatcher.UIThread.Post(FocusTilesIfNothingFocused, DispatcherPriority.Background);
    }

    private void Unsubscribe()
    {
        if (_document == null || _settings == null)
        {
            return;
        }

        _inlineEditor.Close(InlineEditResult.FocusLost);
        _floatingPanel?.Editors.Commit();
        editPanel.Commit();

        _document.PropertyChanged -= Document_PropertyChanged;
        _document.OperationsManager.Changed -= OnPackageChanged;
        _settings.PropertyChanged -= Settings_PropertyChanged;
        CollapseExpandedNodes(_document);

        _document = null;
        _settings = null;
        _dropTargets = null;
        _scheduled = UpdateParts.None;
    }

    private void Document_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(QDocument.ActiveNode))
        {
            // Tiles represent the active node: the document page finds them when the focus must return to this node
            EditScope.SetNode(tiles, _document?.ActiveNode);

            if (_document?.ActiveNode is { } node)
            {
                Expand(node); // An item added to this node will be selected at once
            }

            Schedule(_isScrollBlocked ? UpdateParts.Selection : UpdateParts.Selection | UpdateParts.ScrollToSelection);
        }
    }

    private void OnPackageChanged() => Schedule(UpdateParts.Package | UpdateParts.Selection);

    private void Settings_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        // The scale is compared for any property: resetting of settings changes it without a notification
        if (_settings != null && _shown != (_settings.FlatScale, _settings.FlatLayoutMode, _settings.Edit))
        {
            Schedule(UpdateParts.Package | UpdateParts.Selection | (IsSelectionVisible() ? UpdateParts.ScrollToSelection : 0));
        }
    }

    #endregion

    #region Update

    /// <summary>
    /// Several changes made by one command cause a single update.
    /// </summary>
    private void Schedule(UpdateParts parts)
    {
        if (!Dispatcher.UIThread.CheckAccess())
        {
            // Long operations change the package in background
            Dispatcher.UIThread.Post(() => Schedule(parts));
            return;
        }

        _scheduled |= parts;

        if (!_isUpdatePosted)
        {
            _isUpdatePosted = true;
            Dispatcher.UIThread.Post(Update);
        }
    }

    private void Update()
    {
        _isUpdatePosted = false;

        if (_document == null || _settings == null || scroller.Bounds.Width == 0)
        {
            return; // When the size is not known yet, everything is updated as soon as it is
        }

        var parts = _scheduled;
        _scheduled = UpdateParts.None;

        KeepSelectionAlive(_document);
        _context.ActiveNode = _document.ActiveNode;
        AutomationProperties.SetName(tiles, _document.ActiveNode is { } node ? NodeCommands.GetTitle(node) : Loc.T("Плитки пакета", "Package tiles"));

        if (parts.HasFlag(UpdateParts.Package))
        {
            _context.Files = new PackageFiles(_document);
            UpdateRows(_document, _settings);
        }

        foreach (var row in GetRowViews())
        {
            row.Refresh();
        }

        if (parts.HasFlag(UpdateParts.ScrollToSelection))
        {
            ScrollToNode(_document.ActiveNode);
        }

        UpdateEditors(parts.HasFlag(UpdateParts.StartEditing));
    }

    private void KeepSelectionAlive(QDocument document)
    {
        if (document.ActiveNode is not { } node)
        {
            return;
        }

        if (!NodeTracker.IsAlive(document, node))
        {
            Select(_tracker.FindReplacement(document, node));
            node = document.ActiveNode;
        }

        _tracker.Remember(node);
    }

    private void UpdateRows(QDocument document, AppSettings settings)
    {
        var isTable = settings.FlatLayoutMode == FlatLayoutMode.Table && settings.FlatScale != FlatScale.Round;
        var isRearranged = _shown?.Scale != settings.FlatScale || _shown?.Mode != settings.FlatLayoutMode;
        var topNode = GetTopNode();

        ApplyEditMode(settings.Edit);
        _shown = (settings.FlatScale, settings.FlatLayoutMode, settings.Edit);

        var width = scroller.Bounds.Width;
        var isWrapped = !isTable && width != _shownWidth;
        _shownWidth = width;

        var layout = FlatLayoutBuilder.Build(document.Package, settings.FlatScale, settings.FlatLayoutMode, width, settings.Edit != EditMode.None);
        _context.Layout = layout;

        scroller.HorizontalScrollBarVisibility = isTable ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
        rowsHost.MinWidth = isTable ? layout.Width : 0; // Rows outside the screen are not measured but affect the scroll bar
        emptyMessage.IsVisible = document.Package.Rounds.Count == 0;

        if (isRearranged)
        {
            _rows.Clear();
            _rows.AddRange(layout.Rows.Select(row => new FlatRow(row)));
            UpdateLayout();
        }
        else
        {
            MergeRows(layout.Rows);
        }

        if ((isRearranged || isWrapped) && topNode is not PackageViewModel)
        {
            ScrollToNode(topNode, true); // The user stays at the same place of the package
        }

        UpdateRoundStrip();
    }

    /// <summary>
    /// Replaces only changed rows, so the scroll position and loaded thumbnails are kept.
    /// </summary>
    private void MergeRows(IReadOnlyList<FlatRowData> rows)
    {
        var start = 0;

        while (start < _rows.Count && start < rows.Count && _rows[start].Data.Key == rows[start].Key)
        {
            _rows[start].Update(rows[start]);
            start++;
        }

        var end = 0;

        while (end < _rows.Count - start && end < rows.Count - start && _rows[^(end + 1)].Data.Key == rows[^(end + 1)].Key)
        {
            _rows[^(end + 1)].Update(rows[^(end + 1)]);
            end++;
        }

        if (_rows.Count > start + end)
        {
            _rows.RemoveRange(start, _rows.Count - start - end);
        }

        if (rows.Count > start + end)
        {
            _rows.InsertRange(start, rows.Skip(start).Take(rows.Count - start - end).Select(row => new FlatRow(row)));
        }
    }

    #endregion
}
