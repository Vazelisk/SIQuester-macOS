using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using SIQuester.Mac.Controls;
using SIQuester.Mac.Helpers;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Tools.Bulk;

/// <summary>
/// Changes many questions, themes and rounds at once.
/// </summary>
public sealed partial class BulkEditWindow : ToolWindow
{
    private BulkEditViewModel? ViewModel => DataContext as BulkEditViewModel;

    protected override TextBox? SearchBox => textFilter;

    protected override Button? DefaultButton => applyButton;

    public BulkEditWindow()
    {
        InitializeComponent();

        rows.AddHandler(PointerPressedEvent, OnRowPressed, RoutingStrategies.Tunnel);
        rows.AddHandler(KeyDownEvent, OnRowKeyDown, RoutingStrategies.Tunnel);

        allButton.Click += (_, _) => ViewModel?.Table.CheckAll();
        noneButton.Click += (_, _) => ViewModel?.Table.CheckNone();
        invertButton.Click += (_, _) => ViewModel?.Table.Invert();
        reshuffleButton.Click += (_, _) => ViewModel?.Options.Reshuffle();
        reshuffleOptionsButton.Click += (_, _) => ViewModel?.Options.Reshuffle();
        applyButton.Click += (_, _) => Apply();
        closeButton.Click += (_, _) => Close();
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);

        // A question can be selected without its theme
        var visibleRows = ViewModel?.Table.VisibleRows ?? [];
        rows.FocusRow(visibleRows.FirstOrDefault(row => row is BulkGroupRow { IsChecked: true } or BulkRow { IsChecked: true }) ?? visibleRows.FirstOrDefault());
    }

    private async void Apply()
    {
        if (ViewModel is not { } viewModel)
        {
            return;
        }

        try
        {
            // The text being typed must be taken into account
            (FocusManager?.GetFocusedElement() as ICommitEditor)?.Commit();
            await viewModel.ApplyAsync();
        }
        catch (Exception exc)
        {
            MainViewModel.ShowError(exc);
        }
    }

    private void OnRowPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(rows).Properties.IsLeftButtonPressed && (e.Source as Visual)?.FindAncestor<ListBoxItem>()?.DataContext is BulkTableRow row)
        {
            ViewModel?.Table.Toggle(row, e.KeyModifiers.HasFlag(KeyModifiers.Shift));
        }
    }

    private void OnRowKeyDown(object? sender, KeyEventArgs e)
    {
        if (ViewModel is not { Table: { } table })
        {
            return;
        }

        if (e.Key == Key.Space && rows.SelectedItem is BulkTableRow row)
        {
            table.Toggle(row, e.KeyModifiers.HasFlag(KeyModifiers.Shift));
            e.Handled = true;
        }
        else if (PlatformKeys.Command(Key.A).Matches(e))
        {
            table.CheckAll();
            e.Handled = true;
        }
    }
}
