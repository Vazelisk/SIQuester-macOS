using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tools.Bulk;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Tools.Replace;

/// <summary>
/// Finds and replaces texts of the package. The document can be edited while the window is open.
/// </summary>
public sealed partial class ReplaceWindow : ToolWindow
{
    private ReplaceViewModel? ViewModel => DataContext as ReplaceViewModel;

    protected override TextBox? SearchBox => query;

    public ReplaceWindow()
    {
        InitializeComponent();

        query.KeyDown += OnQueryKeyDown;
        replacement.KeyDown += OnReplacementKeyDown;
        list.AddHandler(KeyDownEvent, OnListKeyDown, RoutingStrategies.Tunnel);
        list.AddHandler(Button.ClickEvent, OnRowButtonClick);
        list.DoubleTapped += (_, e) => Navigate((e.Source as Visual)?.FindAncestor<ListBoxItem>()?.DataContext);

        allButton.Click += (_, _) => ViewModel?.CheckAll(true);
        noneButton.Click += (_, _) => ViewModel?.CheckAll(false);
        replaceButton.Click += (_, _) => Execute(viewModel => viewModel.ReplaceCheckedAsync());
        replaceAllButton.Click += (_, _) => Execute(viewModel => viewModel.ReplaceAllAsync());
        closeButton.Click += (_, _) => Close();
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        FocusQuery();
    }

    /// <inheritdoc />
    protected override void FocusContent() => FocusQuery();

    /// <summary>
    /// Moves the focus to the searched text.
    /// </summary>
    internal void FocusQuery()
    {
        query.Focus();
        query.SelectAll();
    }

    private async void Execute(Func<ReplaceViewModel, Task> action)
    {
        if (ViewModel is not { } viewModel)
        {
            return;
        }

        try
        {
            await action(viewModel);
        }
        catch (Exception exc)
        {
            MainViewModel.ShowError(exc);
        }
    }

    private void OnQueryKeyDown(object? sender, KeyEventArgs e)
    {
        // Enter must not replace anything here: the replacement has not been typed yet
        if (e is { Key: Key.Enter, KeyModifiers: KeyModifiers.None })
        {
            replacement.Focus();
            replacement.SelectAll();
            e.Handled = true;
        }
    }

    private void OnReplacementKeyDown(object? sender, KeyEventArgs e)
    {
        if (e is { Key: Key.Enter, KeyModifiers: KeyModifiers.None })
        {
            Execute(viewModel => viewModel.ReplaceCheckedAsync());
            e.Handled = true;
        }
    }

    private void OnListKeyDown(object? sender, KeyEventArgs e)
    {
        if (list.SelectedItem is not ReplaceRow row || e.KeyModifiers != KeyModifiers.None)
        {
            return;
        }

        if (e.Key == Key.Enter)
        {
            Navigate(row);
            e.Handled = true;
        }
        else if (e.Key == Key.Space)
        {
            row.IsChecked = !row.IsChecked;
            e.Handled = true;
        }
    }

    private void OnRowButtonClick(object? sender, RoutedEventArgs e)
    {
        if (e.Source is Button button && button.Classes.Contains("navigate"))
        {
            Navigate(button.DataContext);
            e.Handled = true;
        }
    }

    private void Navigate(object? row)
    {
        if (row is ReplaceRow match)
        {
            ViewModel?.Navigate(match);
        }
    }
}
