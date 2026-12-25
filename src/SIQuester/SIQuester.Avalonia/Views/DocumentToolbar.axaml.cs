using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tools;
using SIQuester.Mac.Views.Editors;
using SIQuester.Model;
using SIQuester.ViewModel;
using System.ComponentModel;
using Strings = SIQuester.Properties.Resources;

namespace SIQuester.Mac.Views;

/// <summary>
/// Main toolbar of the document page: saving, history, view options, tools and search.
/// </summary>
public sealed partial class DocumentToolbar : UserControl
{
    /// <summary>
    /// Width of the toolbar which is enough to show everything with full captions.
    /// </summary>
    private const double FullWidth = 1080;

    private readonly DocumentHistoryCommand _undo = new(false);
    private readonly DocumentHistoryCommand _redo = new(true);
    private QDocument? _document;
    private bool _isUpdating;

    /// <summary>
    /// Raised when the user finishes the search with Escape: the focus must return to the document.
    /// </summary>
    internal event Action? SearchCancelled;

    /// <summary>
    /// The user has typed something that has not been written to the package yet.
    /// </summary>
    internal bool HasTypedText
    {
        get => _undo.HasTypedText;
        set => _undo.HasTypedText = value;
    }

    public DocumentToolbar()
    {
        InitializeComponent();

        DocumentMenus.Attach(saveMenuButton, () => CreateMenu(DocumentMenus.CreateSaveMenu));
        DocumentMenus.Attach(actionsButton, () => CreateMenu(DocumentMenus.CreateActionsMenu));
        DocumentMenus.Attach(editModeButton, DocumentMenus.CreateEditModeMenu);
        DocumentMenus.Attach(moreButton, CreateOverflowMenu);

        undoButton.Command = _undo;
        redoButton.Command = _redo;

        bulkEditButton.Click += (_, _) => OpenTool(PackageTools.OpenBulkEdit);
        replaceButton.Click += (_, _) => OpenTool(PackageTools.OpenReplace);
        validationButton.Click += (_, _) => OpenTool(PackageTools.OpenValidation);
        optimizerButton.Click += (_, _) => OpenTool(PackageTools.OpenMediaOptimizer);

        // The text is long and rarely used, so it is created when it is requested
        var help = new Flyout { Placement = PlacementMode.BottomEdgeAlignedRight };
        help.Opening += (_, _) => help.Content ??= new DocumentHelpView();
        helpButton.Flyout = help;

        viewBox.SelectionChanged += OnViewSelected;
        scaleSlider.ValueChanged += OnScaleChanged;
        searchBox.AddHandler(KeyDownEvent, OnSearchKeyDown, RoutingStrategies.Tunnel);
        searchBox.LosingFocus += OnSearchLosingFocus;
        clearSearchButton.Click += OnClearSearchClick;
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        _document = DataContext as QDocument;
        _undo.SetDocument(_document);
        _redo.SetDocument(_document);
    }

    private IEnumerable<Control> CreateMenu(Func<QDocument, IEnumerable<Control>> create) => _document is { } document ? create(document) : [];

    private void OpenTool(Action<QDocument> open)
    {
        if (_document is { } document)
        {
            DocumentMenus.OpenTool(document, open);
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        AppSettings.Default.PropertyChanged += Settings_PropertyChanged;
        UpdateViewOptions();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        AppSettings.Default.PropertyChanged -= Settings_PropertyChanged;
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        Classes.Set("narrow", e.NewSize.Width < FullWidth);
    }

    #region View options

    private void Settings_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(AppSettings.View) or nameof(AppSettings.FlatScale))
        {
            UpdateViewOptions();
        }
    }

    private void UpdateViewOptions()
    {
        _isUpdating = true;

        try
        {
            var isFlat = AppSettings.Default.View == ViewMode.Flat;

            viewBox.SelectedIndex = isFlat ? 1 : 0;
            scaleSlider.Value = Math.Max(1, (int)AppSettings.Default.FlatScale);

            treeGroup.IsVisible = !isFlat;
            scaleGroup.IsVisible = editModeButton.IsVisible = isFlat;
        }
        finally
        {
            _isUpdating = false;
        }
    }

    private void OnViewSelected(object? sender, SelectionChangedEventArgs e)
    {
        if (!_isUpdating && viewBox.SelectedIndex > -1)
        {
            AppSettings.Default.View = viewBox.SelectedIndex == 1 ? ViewMode.Flat : ViewMode.TreeFull;
        }
    }

    private void OnScaleChanged(object? sender, RangeBaseValueChangedEventArgs e)
    {
        if (!_isUpdating)
        {
            AppSettings.Default.FlatScale = (FlatScale)(int)Math.Round(e.NewValue);
        }
    }

    #endregion

    #region Overflow

    /// <summary>
    /// Lists commands of the groups which do not fit.
    /// </summary>
    private IEnumerable<Control> CreateOverflowMenu()
    {
        var isFirst = true;

        foreach (var group in panel.HiddenGroups)
        {
            if (!isFirst)
            {
                yield return new Separator();
            }

            isFirst = false;

            foreach (var item in CreateOverflowItems(group))
            {
                yield return item;
            }
        }
    }

    private IEnumerable<Control> CreateOverflowItems(Control group)
    {
        if (group == viewGroup)
        {
            return [EditorUi.CreateSubmenu(Strings.View, DocumentMenus.CreateViewMenu())];
        }

        if (group == scaleGroup)
        {
            return [EditorUi.CreateSubmenu(Strings.Scale, DocumentMenus.CreateScaleMenu())];
        }

        return ((Panel)group).Children.OfType<Button>().Select(CreateOverflowItem);
    }

    private MenuItem CreateOverflowItem(Button button)
    {
        var title = ToolTip.GetTip(button)?.ToString() ?? "";

        if (button == saveMenuButton)
        {
            return EditorUi.CreateSubmenu(title, CreateMenu(DocumentMenus.CreateSaveMenu));
        }

        if (button == actionsButton)
        {
            return EditorUi.CreateSubmenu(title, CreateMenu(DocumentMenus.CreateActionsMenu));
        }

        if (button is ToggleButton toggle)
        {
            var option = DocumentMenus.Item(title, () => toggle.IsChecked = toggle.IsChecked != true);
            option.ToggleType = MenuItemToggleType.CheckBox;
            option.IsChecked = toggle.IsChecked == true;
            return option;
        }

        return DocumentMenus.Item(title, ((DocumentToolButton)button).Perform, isEnabled: button.IsEffectivelyEnabled);
    }

    #endregion

    #region Search

    /// <summary>
    /// Views move the focus to the node which they show. A found node must not take it from the user who is typing.
    /// </summary>
    private void OnSearchLosingFocus(object? sender, FocusChangingEventArgs e)
    {
        var isFoundNode = _document is { SearchText.Length: > 0, ActiveNode: { } node } && e.NewFocusedElement is Control control && EditScope.GetNode(control) == node;

        if (isFoundNode && e.NavigationMethod == NavigationMethod.Unspecified)
        {
            e.TryCancel();
        }
    }

    private void OnSearchKeyDown(object? sender, KeyEventArgs e)
    {
        if (_document is not { } document)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.Enter:
                var text = document.SearchText;

                // The search starts with a delay after the last typed letter
                BindingOperations.GetBindingExpressionBase(searchBox, TextBox.TextProperty)?.UpdateSource();

                if (document.SearchText == text)
                {
                    var command = e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? document.PreviousSearchResult : document.NextSearchResult;

                    if (command.CanExecute(null))
                    {
                        command.Execute(null);
                    }
                }

                e.Handled = true;
                break;

            case Key.Escape:
                CancelSearch();
                e.Handled = true;
                break;
        }
    }

    private void OnClearSearchClick(object? sender, RoutedEventArgs e)
    {
        CancelSearch();
        e.Handled = true; // The command is bound only to know when the button can be used
    }

    /// <summary>
    /// Clears the search field and returns to the document.
    /// </summary>
    private void CancelSearch()
    {
        searchBox.Text = "";
        BindingOperations.GetBindingExpressionBase(searchBox, TextBox.TextProperty)?.UpdateSource();
        SearchCancelled?.Invoke();
    }

    #endregion
}
