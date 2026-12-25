using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Microsoft.Extensions.Logging;
using SIPackages.Core;
using SIQuester.Mac.Controls;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services;
using SIQuester.Mac.Services.Editing;
using SIQuester.Mac.Tools;
using SIQuester.Mac.Tools.Frames;
using SIQuester.Mac.Tools.Wizards.Views;
using SIQuester.Mac.Views.Editors;
using SIQuester.Mac.Views.Sidebar;
using SIQuester.Mac.Views.Tree;
using SIQuester.Model;
using SIQuester.ViewModel;
using System.Collections.Specialized;
using System.ComponentModel;

namespace SIQuester.Mac.Views;

/// <summary>
/// Main application window: header, tabs with workspaces and the system menu.
/// </summary>
public sealed partial class MainWindow : Window
{
    private const string TextExtension = ".txt";

    private readonly Dictionary<WorkspaceViewModel, Control> _views = [];
    private MainViewModel? _viewModel;

    /// <summary>
    /// Workspace whose name is shown in the title.
    /// </summary>
    private WorkspaceViewModel? _shownWorkspace;

    private bool _isClosingConfirmed;
    private bool _isClosing;

    /// <summary>
    /// Key which is being held down and the control that had the focus when it was pressed.
    /// </summary>
    private (Key Key, IInputElement? Target) _heldKey;

    /// <summary>
    /// Raised once when the window is shown and ready to open documents.
    /// </summary>
    internal event Action? Ready;

    public MainWindow()
    {
        InitializeComponent();

        importButton.Flyout = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedLeft };
        wizardButton.Flyout = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedLeft };

        tabs.SelectionChanged += (_, _) => ShowActiveWorkspace();
        tabs.AddHandler(PointerWheelChangedEvent, OnTabWheel, RoutingStrategies.Tunnel);

        AddHandler(KeyDownEvent, OnHeldKeyDown, RoutingStrategies.Tunnel);
        AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);
        AddHandler(KeyUpEvent, (_, _) => _heldKey = default, RoutingStrategies.Tunnel, true);
        Deactivated += (_, _) => _heldKey = default;
        AddHandler(DragDrop.DragOverEvent, OnFileDragOver);
        AddHandler(DragDrop.DropEvent, OnFileDrop);
        tabs.AddHandler(DragDrop.DragOverEvent, OnTabDragOver);

        ItemDrag.SetTarget(tabs, (_, point, _) =>
        {
            // Dragging over a tab activates it: this allows to move items between packages
            if ((tabs.InputHitTest(point) as Visual)?.FindAncestor<ListBoxItem>()?.DataContext is WorkspaceViewModel workspace && workspace != ActiveWorkspace)
            {
                Activate(workspace);
            }

            return null;
        });

        tabs.AddHandler(PointerReleasedEvent, OnTabPointerReleased, RoutingStrategies.Tunnel);

        // These buttons do not take the focus. A text being typed must be written before their commands are executed: otherwise it is lost with the tab
        tabs.AddHandler(Button.ClickEvent, (_, _) => FlushEditing());
        saveAllButton.Click += (_, _) => FlushEditing();

        DragDrop.SetAllowDrop(this, true);
    }

    /// <summary>
    /// Currently opened document.
    /// </summary>
    private QDocument? ActiveDocument => _viewModel?.ActiveDocument;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);

        if (_viewModel != null)
        {
            _viewModel.DocList.CollectionChanged -= DocList_CollectionChanged;
            _viewModel.ActivationRequested -= Activate;
        }

        _viewModel = DataContext as MainViewModel;

        if (_viewModel == null)
        {
            return;
        }

        _viewModel.DocList.CollectionChanged += DocList_CollectionChanged;
        _viewModel.ActivationRequested += Activate;

        MainMenu.Attach(this, _viewModel);
        MainMenu.FillImportMenu((MenuFlyout)importButton.Flyout!, _viewModel);
        MainMenu.FillWizardMenu((MenuFlyout)wizardButton.Flyout!);
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);

        // Posted: the window must be completely shown before any dialog is opened over it
        Dispatcher.UIThread.Post(() =>
        {
            Ready?.Invoke();
            Ready = null;
        }, DispatcherPriority.Background);
    }

    #region Workspaces

    private void DocList_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        foreach (var workspace in e.OldItems?.OfType<WorkspaceViewModel>() ?? [])
        {
            if (_views.Remove(workspace, out var view))
            {
                workspaces.Children.Remove(view);
                view.DataContext = null;
            }
        }

        foreach (var workspace in e.NewItems?.OfType<WorkspaceViewModel>() ?? [])
        {
            // Every workspace keeps its own view, so scroll positions and expanded nodes survive tab switching
            var view = new ContentControl
            {
                Content = workspace,
                IsVisible = false,
                HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Stretch,
                VerticalContentAlignment = Avalonia.Layout.VerticalAlignment.Stretch
            };

            _views[workspace] = view;
            workspaces.Children.Add(view);
        }

        if (e.Action == NotifyCollectionChangedAction.Add && e.NewItems?[^1] is WorkspaceViewModel added)
        {
            Dispatcher.UIThread.Post(() => Activate(added));
        }
        else
        {
            Dispatcher.UIThread.Post(() =>
            {
                if (tabs.SelectedItem == null && _viewModel is { DocList.Count: > 0 })
                {
                    tabs.SelectedIndex = _viewModel.DocList.Count - 1;
                }

                ShowActiveWorkspace();
            });
        }
    }

    /// <summary>
    /// Makes the workspace tab active.
    /// </summary>
    internal void Activate(WorkspaceViewModel workspace)
    {
        if (_viewModel?.DocList.Contains(workspace) == true)
        {
            tabs.SelectedItem = workspace;
            tabs.ScrollIntoView(workspace);
            ShowActiveWorkspace();
        }
    }

    /// <summary>
    /// Selects the next or the previous tab.
    /// </summary>
    internal void SelectNextTab(int offset)
    {
        if (_viewModel is { DocList.Count: > 0 } viewModel)
        {
            var count = viewModel.DocList.Count;
            Activate(viewModel.DocList[((tabs.SelectedIndex + offset) % count + count) % count]);
        }
    }

    /// <summary>
    /// Currently selected workspace.
    /// </summary>
    internal WorkspaceViewModel? ActiveWorkspace => tabs.SelectedItem as WorkspaceViewModel;

    /// <summary>
    /// Closes the dialog which covers the document. If there is no dialog, closes the active tab.
    /// </summary>
    internal void CloseActive()
    {
        FlushEditing(); // Only after that it is known if there are unsaved changes
        ((ActiveWorkspace as QDocument)?.Dialog as WorkspaceViewModel ?? ActiveWorkspace)?.Close.Execute(null);
    }

    private void ShowActiveWorkspace()
    {
        if (_viewModel == null)
        {
            return;
        }

        FlushEditing();
        var active = ActiveWorkspace;

        foreach (var (workspace, view) in _views)
        {
            view.IsVisible = workspace == active;
        }

        startPage.IsVisible = _viewModel.DocList.Count == 0;
        _viewModel.ActiveDocument = active as QDocument;

        if (_shownWorkspace != active)
        {
            _shownWorkspace?.PropertyChanged -= Workspace_PropertyChanged;
            _shownWorkspace = active;
            _shownWorkspace?.PropertyChanged += Workspace_PropertyChanged;
        }

        UpdateTitle();
    }

    private void Workspace_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(WorkspaceViewModel.Header))
        {
            UpdateTitle();
        }
    }

    /// <summary>
    /// Shows the same name and the same mark of unsaved changes as the active tab.
    /// </summary>
    private void UpdateTitle() => Title = _shownWorkspace == null ? AppSettings.ProductName : $"{_shownWorkspace.Header} — {AppSettings.ProductName}";

    private void OnTabDragOver(object? sender, DragEventArgs e)
    {
        // Dragging over a tab activates it: this allows to drag items between packages
        if ((e.Source as Visual)?.FindAncestor<ListBoxItem>()?.DataContext is WorkspaceViewModel workspace && workspace != ActiveWorkspace)
        {
            Activate(workspace);
        }
    }

    /// <summary>
    /// A usual mouse wheel scrolls tabs too: they have only one direction.
    /// </summary>
    private void OnTabWheel(object? sender, PointerWheelEventArgs e)
    {
        const double step = 50;

        if (e.Delta.X == 0 && tabScroll.Extent.Width > tabScroll.Viewport.Width)
        {
            tabScroll.Offset = tabScroll.Offset.WithX(Math.Clamp(tabScroll.Offset.X - e.Delta.Y * step, 0, tabScroll.Extent.Width - tabScroll.Viewport.Width));
            e.Handled = true;
        }
    }

    private void OnTabPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (e.InitialPressMouseButton == MouseButton.Middle
            && (e.Source as Visual)?.FindAncestor<ListBoxItem>()?.DataContext is WorkspaceViewModel workspace)
        {
            FlushEditing();
            workspace.Close.Execute(null);
            e.Handled = true;
        }
    }

    #endregion

    #region Closing

    /// <summary>
    /// Can the window be closed right now. If not, questions about unsaved documents are asked and the window closes itself afterwards.
    /// </summary>
    /// <remarks>
    /// Used by all ways to finish the work: the red button, Cmd+Q, "Quit" in the Dock and logging out.
    /// </remarks>
    internal bool TryClose()
    {
        if (_isClosingConfirmed || _viewModel == null)
        {
            return true;
        }

        FlushEditing();

        if (_viewModel.DocList.Count == 0)
        {
            return true;
        }

        if (_isClosing)
        {
            return false;
        }

        // macOS interrupts logging out and restarting when the answer is not given at once.
        // So the answer is delayed only when there is something to ask or to wait for
        if (!SyncRunner.IsRunning && FrameGrabber.UnusedFilmCount == 0 && !_viewModel.DocList.Any(NeedsTimeToClose) && TryCloseWorkspaces(_viewModel))
        {
            return true;
        }

        Dispatcher.UIThread.Post(CloseDocuments);
        return false;
    }

    /// <summary>
    /// Must the user be asked before the tab is closed, or must it finish writing of a file (auto-saving too).
    /// </summary>
    private bool NeedsTimeToClose(WorkspaceViewModel workspace) => workspace switch
    {
        QDocument document => IsUnsaved(document) || !document.WaitForSavingAsync().AsTask().IsCompleted,
        ImportTextViewModel or WizardViewModel => true, // They can contain prepared questions
        _ => false,
    };

    /// <summary>
    /// Closes all tabs without questions.
    /// </summary>
    private bool TryCloseWorkspaces(MainViewModel viewModel)
    {
        try
        {
            foreach (var workspace in viewModel.DocList.ToArray())
            {
                workspace.Dispose();
                viewModel.DocList.Remove(workspace);
            }

            return _isClosingConfirmed = true;
        }
        catch (Exception exc)
        {
            viewModel.Logger.LogError(exc, "Closing error: {error}", exc.Message);
            return false;
        }
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);

        if (!e.Cancel && !TryClose())
        {
            e.Cancel = true;
        }
    }

    private async void CloseDocuments()
    {
        if (_viewModel == null || _isClosing)
        {
            return;
        }

        _isClosing = true;

        try
        {
            if (!ConfirmUnfinishedWork(_viewModel))
            {
                return;
            }

            // An unfinished text import offers to open what has been read as a new package, which is saved together with others
            foreach (var import in _viewModel.DocList.OfType<ImportTextViewModel>().ToArray())
            {
                await import.Close.ExecuteAsync(null);
            }

            // A package which is being saved must be completely written: only then its unsaved changes are known
            foreach (var document in _viewModel.DocList.OfType<QDocument>().ToArray())
            {
                await document.WaitForSavingAsync();
            }

            // All questions are asked before the first tab is closed: cancelling must leave everything as it was
            foreach (var document in _viewModel.DocList.OfType<QDocument>().Where(IsUnsaved).ToArray())
            {
                Activate(document);

                var save = App.Current?.PlatformManager.ConfirmWithCancel(
                    string.Format(ViewModel.Properties.Resources.DoYouWantToSave, document.FileName)) ?? null;

                if (save == null)
                {
                    return;
                }

                if (save.Value)
                {
                    await document.Save.ExecuteAsync(null);

                    if (IsUnsaved(document))
                    {
                        return; // The file dialog has been cancelled or saving has failed
                    }
                }
                else
                {
                    _discardedDocuments.Add(document);
                }
            }

            foreach (var workspace in _viewModel.DocList.ToArray())
            {
                if (workspace is QDocument document)
                {
                    await document.WaitForSavingAsync(); // An auto-save started while questions were shown must not appear again after closing
                }

                workspace.Dispose();
                _viewModel.DocList.Remove(workspace);
            }

            _isClosingConfirmed = true;
            Close();
        }
        catch (Exception exc)
        {
            _viewModel.Logger.LogError(exc, "Closing error: {error}", exc.Message);
            MainViewModel.ShowError(exc);
        }
        finally
        {
            _discardedDocuments.Clear();
            _isClosing = false;
        }
    }

    /// <summary>
    /// Asks about packages which have been prepared in wizards but not created: they are not saved anywhere.
    /// </summary>
    private bool ConfirmUnfinishedWork(MainViewModel viewModel)
    {
        foreach (var wizard in viewModel.DocList.OfType<WizardViewModel>().Where(wizard => wizard.HasUnfinishedWork).ToArray())
        {
            Activate(wizard);

            if (!Confirm(Loc.T(
                $"Пакет в мастере «{wizard.Header}» ещё не создан. Закрыть программу? Введённое пропадёт.",
                $"The package in the wizard \"{wizard.Header}\" has not been created yet. Quit? Everything you have entered will be lost.")))
            {
                return false;
            }
        }

        return FrameGrabber.UnusedFilmCount is not (> 0 and var count) || Confirm(Loc.T(
            $"В окне «Кадры из видео» есть кадры, которые не добавлены в пакет: {FrameText.Films(count)}. Закрыть программу? Выбирать их придётся заново.",
            $"The window \"Frames from video\" has frames which are not added to the package: {FrameText.Films(count)}. Quit? You will have to select them again."));

        static bool Confirm(string message) => App.Current?.PlatformManager.Confirm(message) != false;
    }

    private readonly HashSet<QDocument> _discardedDocuments = [];

    private bool IsUnsaved(QDocument document) => !_discardedDocuments.Contains(document) && (document.Changed || document.Path.Length == 0);

    #endregion

    #region Editing commands

    /// <summary>
    /// Writes the text being typed to the package. Text fields update the package when they lose focus,
    /// so it must be called before any command that reads the package (save, undo, preview...).
    /// </summary>
    internal void FlushEditing()
    {
        if (FocusManager?.GetFocusedElement() is not Visual focused)
        {
            return;
        }

        if (focused.FindAncestor<ICommitEditor>() is { } editor)
        {
            editor.Commit();
        }
        else if (focused is TextBox { IsReadOnly: false } box)
        {
            BindingOperations.GetBindingExpressionBase(box, TextBox.TextProperty)?.UpdateSource();
        }
    }

    /// <summary>
    /// Text field that has the focus.
    /// </summary>
    private TextBox? FocusedTextBox => FocusManager?.GetFocusedElement() as TextBox;

    /// <summary>
    /// Focused editor with its own selection (e.g. pictures of a question). Null when a text field or a node is focused.
    /// </summary>
    private ISelectionEditor? FocusedSelection =>
        FocusedTextBox == null && (FocusManager?.GetFocusedElement() as Visual).FindAncestor<ISelectionEditor>() is { HasSelection: true } editor ? editor : null;

    internal void Undo() => ExecuteHistoryCommand(false);

    internal void Redo() => ExecuteHistoryCommand(true);

    private void ExecuteHistoryCommand(bool isRedo)
    {
        var box = FocusedTextBox;

        // Fields that are not a part of the package (search, filters, dialogs, other workspaces) keep their own text history
        if (ActiveDocument is not { Dialog: null } document || box?.DataContext is WorkspaceViewModel)
        {
            if (isRedo)
            {
                box?.Redo();
            }
            else
            {
                box?.Undo();
            }

            return;
        }

        var stepCount = document.OperationsManager.UndoCount;
        FlushEditing();

        if (!isRedo && document.OperationsManager.UndoCount == stepCount - 1)
        {
            return; // A comment which has been just added and is still empty is cancelled. The previous change must stay
        }

        var command = isRedo ? document.OperationsManager.Redo : document.OperationsManager.Undo;

        if (!command.CanExecute(null))
        {
            return;
        }

        var states = new DocumentStates(document.Package);
        var active = document.ActiveNode;
        DocumentCommands.KeepFocus(() => command.Execute(null)); // The edited author or comment can disappear

        if (active != null && PackageItemMover.GetDocument(active) != document && states.FindReplacement(document.Package, active) is { } replacement)
        {
            NodeCommands.Show(document, replacement); // The user goes on working with the moved question: Backspace must not delete its neighbour
        }
        else if (states.FindChange(document.Package) is { } change)
        {
            // When the user does not see the result, it looks like nothing has happened, and one more change is undone
            DocumentCommands.GetShownView()?.Reveal(change.Node, change.IsHidden);
        }
    }

    internal void Cut()
    {
        if (FocusedSelection is { } selection)
        {
            selection.CutSelection();
        }
        else if (FocusedTextBox is { } box)
        {
            box.Cut();
        }
        else if (ActiveDocument is { Dialog: null } document
            && FocusedSidePanel == null
            && FocusManager?.GetFocusedElement() is Visual focused
            && focused.FindAncestor<FlatDocView>()?.SelectShownOwner() != true)
        {
            NodeCommands.Cut(document);
        }
    }

    internal void Copy()
    {
        if (FocusedTextBox is { } box)
        {
            box.Copy();
            return;
        }

        if (FocusManager?.GetFocusedElement() is SelectableTextBlock { SelectedText.Length: > 0 } block)
        {
            block.Copy();
            return;
        }

        if (FocusedSelection is { } selection)
        {
            selection.CopySelection();
            return;
        }

        ActiveDocument?.Copy.Execute(null);
    }

    /// <summary>
    /// Selects everything in the focused control. Controls process this key themselves, but on macOS the system menu intercepts it.
    /// </summary>
    internal void SelectAll() => SendCommandKey(Key.A);

    /// <summary>
    /// Duplicates selected pictures or the active node. A text field ignores this shortcut, but the node which is being edited is the active one.
    /// </summary>
    internal void Duplicate()
    {
        if (!SendCommandKey(Key.D)
            && DocumentCommands.GetShownView()?.IsContentFocused == true // Not from the search field or the side panel
            && ActiveDocument is { Dialog: null, ActiveNode: { } node })
        {
            EditorUi.Execute(() => NodeCommands.Duplicate(node));
        }
    }

    /// <summary>
    /// Sends the shortcut taken by the system menu to the focused control: it knows better what is selected.
    /// </summary>
    /// <returns>Has the shortcut been processed.</returns>
    private bool SendCommandKey(Key key)
    {
        if (FocusManager?.GetFocusedElement() is not InputElement element)
        {
            return false;
        }

        var e = new KeyEventArgs
        {
            RoutedEvent = KeyDownEvent,
            Source = element,
            Key = key,
            KeyModifiers = PlatformKeys.CommandModifier
        };

        element.RaiseEvent(e);
        return e.Handled;
    }

    internal async void Paste()
    {
        try
        {
            await PasteAsync();
        }
        catch (Exception exc)
        {
            MainViewModel.ShowError(exc);
        }
    }

    private async Task PasteAsync()
    {
        var document = ActiveDocument is { Dialog: null } activeDocument ? activeDocument : null;
        var hasText = Clipboard != null && !string.IsNullOrEmpty(await Clipboard.TryGetTextAsync());

        // Finder copies names of files as a text too. Files are not suitable for search fields and filters
        var hasFiles = Clipboard != null
            && FocusedTextBox?.DataContext is not WorkspaceViewModel
            && MediaFiles.HasMedia((await Clipboard.TryGetFilesAsync())?.Select(file => file.TryGetLocalPath()).OfType<string>() ?? []);

        if (document == null || (FocusedTextBox != null && hasText && !hasFiles))
        {
            if (FocusedTextBox is { } focusedBox)
            {
                focusedBox.Paste();
            }
            else if (ActiveWorkspace is WizardViewModel wizard)
            {
                await wizard.PasteAsync(); // Wizards accept copied tables and files wherever the focus is
            }

            return;
        }

        var files = await GetClipboardMediaFilesAsync();

        if (files.Count > 0)
        {
            if (FocusedSidePanel?.PasteFiles(files) == true)
            {
                return;
            }

            // A picture pasted while editing the right answer goes to the answer, not to the question
            if (document.ActiveItem is AnswersViewModel { IsRight: true } answers)
            {
                answers.TryPasteMedia(files);
                return;
            }

            if (GetTargetContent(document) is { } content)
            {
                ContentItemsView.InsertAfterCurrent(content, index => ContentOperations.AddFiles(content, index, files));
                return;
            }
        }

        if (ContentClipboard.HasItems() && GetTargetContent(document) is { } target)
        {
            ContentItemsView.InsertAfterCurrent(target, index => ContentClipboard.Paste(target, index));
            return;
        }

        if (FocusedTextBox is { } box)
        {
            box.Paste();
            return;
        }

        NodeCommands.Paste(document);
    }

    /// <summary>
    /// Gets content which receives pasted media: the active one or the body of the active question.
    /// </summary>
    private static ContentItemsViewModel? GetTargetContent(QDocument document)
    {
        if (document.ActiveItem is ContentItemsViewModel content)
        {
            return content;
        }

        return document.ActiveNode is QuestionViewModel question && question.Parameters.TryGetValue(QuestionParameterNames.Question, out var body)
            ? body.ContentValue
            : null;
    }

    /// <summary>
    /// Media files from the clipboard: copied files, or a copied picture (e.g. a screenshot) saved as a temporary PNG.
    /// </summary>
    private async Task<IReadOnlyList<string>> GetClipboardMediaFilesAsync()
    {
        if (Clipboard == null)
        {
            return [];
        }

        var files = (await Clipboard.TryGetFilesAsync())?.Select(file => file.TryGetLocalPath()).OfType<string>().Where(File.Exists).ToArray() ?? [];

        if (files.Length > 0)
        {
            return files;
        }

        using var bitmap = await Clipboard.TryGetBitmapAsync();
        return bitmap == null ? [] : [MediaFiles.SavePicture(bitmap)];
    }

    /// <summary>
    /// Side panel of the document if it contains the focus. It processes its own files and cards.
    /// </summary>
    private SidePanelView? FocusedSidePanel => (FocusManager?.GetFocusedElement() as Visual)?.FindAncestor<SidePanelView>();

    /// <summary>
    /// Deletes selected items or the active node. In a text field deletes the text before the caret, as all Mac applications do.
    /// </summary>
    internal void DeleteActive()
    {
        if (FocusedTextBox is { } box)
        {
            DeleteToLineStart(box);
        }
        else if (ActiveDocument is not { Dialog: null } document)
        {
            return;
        }
        else if (FocusedSelection is { } selection)
        {
            selection.DeleteSelection();
        }
        else if (FocusedSidePanel is { } sidePanel)
        {
            sidePanel.DeleteSelected();
        }
        else if (FocusManager?.GetFocusedElement() is Visual focused && focused.FindAncestor<FlatDocView>()?.SelectShownOwner() != true)
        {
            document.Delete.Execute(null); // Without the focus it is not known what the user is going to delete
        }
    }

    private static void DeleteToLineStart(TextBox box)
    {
        if (box.IsReadOnly || box.Text is not { Length: > 0 } text)
        {
            return;
        }

        if (box.SelectionStart == box.SelectionEnd)
        {
            var end = Math.Min(box.CaretIndex, text.Length);
            box.SelectionStart = end == 0 ? 0 : text.LastIndexOf('\n', end - 1) + 1;
            box.SelectionEnd = end;
        }

        if (box.SelectionStart != box.SelectionEnd)
        {
            box.SelectedText = "";
        }
    }

    /// <summary>
    /// The system repeats a held key. Backspace held to clear a text must stop when the text ends: after that its field disappears,
    /// and the same key would delete frames, questions and themes one after another.
    /// </summary>
    private void OnHeldKeyDown(object? sender, KeyEventArgs e)
    {
        var target = FocusManager?.GetFocusedElement();

        if (e.Key is Key.Back or Key.Delete && e.Key == _heldKey.Key)
        {
            e.Handled = target is not TextBox || target != _heldKey.Target;
            return;
        }

        _heldKey = (e.Key, target);
    }

    private void OnPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        if (ActiveDocument is { Dialog: not null })
        {
            return; // The dialog processes its keys itself, the document under it must not be changed
        }

        var commandModifier = PlatformKeys.CommandModifier;
        var hasCommand = (e.KeyModifiers & commandModifier) != 0;
        var hasShift = (e.KeyModifiers & KeyModifiers.Shift) != 0;

        // The document history is used even inside text fields, as in the original editor
        if (hasCommand && e.Key == Key.Z)
        {
            ExecuteHistoryCommand(hasShift);
            e.Handled = true;
            return;
        }

        if (hasCommand && e.Key == Key.Y)
        {
            ExecuteHistoryCommand(true);
            e.Handled = true;
            return;
        }

        if (hasCommand && e.Key == Key.V && !hasShift)
        {
            Paste();
            e.Handled = true;
            return;
        }

        if (hasCommand && e.Key == Key.C && FocusedTextBox == null)
        {
            Copy();
            e.Handled = true;
            return;
        }

        if (hasCommand && e.Key == Key.X && FocusedTextBox == null)
        {
            Cut();
            e.Handled = true;
            return;
        }

        // Insert adds a child item, Shift+Insert adds a sibling. There is no Insert key on Mac keyboards: Cmd+Enter is used there.
        // Search and filter fields are not a part of the package
        if ((e.Key == Key.Insert || (hasCommand && e.Key == Key.Enter)) && FocusedTextBox?.DataContext is not WorkspaceViewModel)
        {
            var command = hasShift ? ActiveDocument?.ActiveNode?.Owner?.Add : ActiveDocument?.ActiveNode?.Add;

            if (command != null)
            {
                FlushEditing();
                TextListEditor.LastFocused?.RemoveEmptyItems();
                command.Execute(null);
                e.Handled = true;
            }

            return;
        }

        // Fn+Delete or Cmd+Delete on a Mac keyboard. Plain Backspace is not used to avoid accidental removal
        if ((e.Key == Key.Delete || (e.Key == Key.Back && hasCommand)) && FocusedTextBox == null && ActiveDocument != null)
        {
            DeleteActive();
            e.Handled = true;
        }
    }

    #endregion

    #region File drag and drop

    /// <summary>
    /// Gets dropped files that can be opened: packages and texts with questions.
    /// </summary>
    private static IEnumerable<string> GetFiles(DragEventArgs e) =>
        (e.DataTransfer.TryGetFiles() ?? [])
            .Select(file => file.TryGetLocalPath())
            .OfType<string>()
            .Where(path => Path.GetExtension(path).ToLowerInvariant() is ".siq" or TextExtension);

    private void OnFileDragOver(object? sender, DragEventArgs e)
    {
        if (e.Handled)
        {
            return;
        }

        e.DragEffects = GetFiles(e).Any() ? DragDropEffects.Copy : DragDropEffects.None;
    }

    private void OnFileDrop(object? sender, DragEventArgs e)
    {
        if (e.Handled)
        {
            return;
        }

        var files = GetFiles(e).ToArray();
        e.Handled = files.Length > 0;

        // Posted: the drag operation must be finished before a dialog can be shown
        Dispatcher.UIThread.Post(() =>
        {
            foreach (var file in files)
            {
                if (Path.GetExtension(file).Equals(TextExtension, StringComparison.OrdinalIgnoreCase))
                {
                    _viewModel?.ImportTxt.Execute(file);
                }
                else
                {
                    App.Current?.OpenFile(file);
                }
            }
        });
    }

    #endregion
}
