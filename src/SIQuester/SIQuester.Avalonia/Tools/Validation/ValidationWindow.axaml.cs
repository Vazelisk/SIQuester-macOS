using Avalonia;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Input;
using Avalonia.Interactivity;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services;
using SIQuester.Mac.Tools.Bulk;
using SIQuester.Mac.Views.Spelling;
using SIQuester.ViewModel;
using System.ComponentModel;

namespace SIQuester.Mac.Tools.Validation;

/// <summary>
/// Shows problems of the package. The document can be edited while the window is open: results are refreshed automatically.
/// </summary>
public sealed partial class ValidationWindow : ToolWindow
{
    /// <summary>
    /// Hides the progress bar without changing the layout.
    /// </summary>
    public static IValueConverter BusyOpacity { get; } = new FuncValueConverter<bool, double>(isBusy => isBusy ? 1 : 0);

    private ValidationViewModel? ViewModel => DataContext as ValidationViewModel;

    protected override TextBox? SearchBox => filter;

    public ValidationWindow()
    {
        InitializeComponent();

        list.ContainerPrepared += OnContainerPrepared;
        list.AddHandler(Button.ClickEvent, OnRowButtonClick);
        list.DoubleTapped += (_, e) => Navigate((e.Source as Visual)?.FindAncestor<ListBoxItem>()?.DataContext);
        list.AddHandler(KeyDownEvent, OnListKeyDown, RoutingStrategies.Tunnel); // The list handles Enter itself

        refreshButton.Click += (_, _) => ViewModel?.Refresh();
        fixAllButton.Click += (_, _) => Fix(null);
        copyButton.Click += (_, _) => CopyReport();
        checkFileButton.Click += (_, _) => CheckFile();
        openFileButton.Click += (_, _) => OpenFile();
        backButton.Click += (_, _) => ShowDocument();
        closeButton.Click += (_, _) => Close();
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);

        if (ViewModel is { } viewModel && !FocusList())
        {
            viewModel.PropertyChanged += OnFirstResults;
        }

        void OnFirstResults(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(ValidationViewModel.Rows))
            {
                RestoreFocus();
            }
            else if (e.PropertyName == nameof(ValidationViewModel.IsBusy) && !viewModel.IsBusy)
            {
                // Misprints are found later than other problems, and there can be nothing except them
                viewModel.PropertyChanged -= OnFirstResults;
            }
        }
    }

    /// <inheritdoc />
    protected override void FocusContent() => FocusList();

    /// <summary>
    /// Moves the focus to the selected finding or to the first one, so the user can go through the list with the keyboard.
    /// </summary>
    /// <returns>False if there are no findings.</returns>
    internal bool FocusList()
    {
        var row = list.SelectedItem ?? ViewModel?.Rows.OfType<ValidationFindingRow>().FirstOrDefault();
        list.FocusRow(row);
        return row != null;
    }

    private void OnContainerPrepared(object? sender, ContainerPreparedEventArgs e)
    {
        // Titles of groups cannot be selected. Containers are reused, so the value is always set
        var isFinding = ViewModel?.Rows.ElementAtOrDefault(e.Index) is ValidationFindingRow;
        e.Container.Focusable = isFinding;
        e.Container.IsHitTestVisible = isFinding;
    }

    private void OnRowButtonClick(object? sender, RoutedEventArgs e)
    {
        if (e.Source is Button { DataContext: ValidationFindingRow row } button)
        {
            if (!button.Classes.Contains("fix"))
            {
                Navigate(row);
            }
            else if (row.Finding.UnknownWord is { } word)
            {
                ShowCorrections(button, word);
            }
            else
            {
                Fix(row);
            }

            e.Handled = true;
        }
    }

    private void OnListKeyDown(object? sender, KeyEventArgs e)
    {
        if (e is { Key: Key.Enter, KeyModifiers: KeyModifiers.None } && list.SelectedItem is ValidationFindingRow row)
        {
            Navigate(row);
            e.Handled = true;
        }
    }

    private void Navigate(object? row)
    {
        if (row is ValidationFindingRow finding)
        {
            ViewModel?.Navigate(finding);
        }
    }

    /// <summary>
    /// Corrects one problem or all of them.
    /// </summary>
    private void Fix(ValidationFindingRow? row)
    {
        try
        {
            if (row == null)
            {
                ViewModel?.FixAll();
            }
            else
            {
                ViewModel?.Fix(row);
            }
        }
        catch (Exception exc)
        {
            MainViewModel.ShowError(exc);
        }
    }

    /// <summary>
    /// Opens a menu with similar words: the best one can be wrong, so only the user can select it.
    /// </summary>
    private void ShowCorrections(Button button, UnknownWord word)
    {
        if (ViewModel is not { } viewModel || App.Current?.Spelling is not { } spelling)
        {
            return;
        }

        var menu = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedRight };

        foreach (var item in SpellingMenu.CreateItems(word.Word, word.Language, spelling, correction => viewModel.ReplaceWord(word, correction)))
        {
            menu.Items.Add(item);
        }

        menu.ShowAt(button);
    }

    private void CopyReport()
    {
        if (ViewModel != null)
        {
            MacClipboardService.SetText(ViewModel.GetText());
        }
    }

    private void CheckFile()
    {
        if (App.Current?.PlatformManager.ShowOpenUI() is [var path, ..])
        {
            ViewModel?.ShowFile(path);
        }
    }

    private void OpenFile()
    {
        if (ViewModel?.FilePath is { } path)
        {
            App.Current?.OpenFile(path);
        }
    }

    private void ShowDocument()
    {
        if (ViewModel is { } viewModel)
        {
            viewModel.ShowDocument(viewModel.Document);
        }
    }
}
