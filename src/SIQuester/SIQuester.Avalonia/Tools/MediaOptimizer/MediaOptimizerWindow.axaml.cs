using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using SIQuester.Mac.Tools.Bulk;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Tools.MediaOptimizer;

/// <summary>
/// Reduces the size of package media.
/// </summary>
public sealed partial class MediaOptimizerWindow : ToolWindow
{
    private MediaOptimizerViewModel? ViewModel => DataContext as MediaOptimizerViewModel;

    protected override Button? DefaultButton => applyButton;

    public MediaOptimizerWindow()
    {
        InitializeComponent();

        foreach (var list in new[] { images, duplicates, unused })
        {
            list.AddHandler(KeyDownEvent, OnListKeyDown, RoutingStrategies.Tunnel);
        }

        allImagesButton.Click += (_, _) => ViewModel?.CheckAll(ViewModel.Images, true);
        noImagesButton.Click += (_, _) => ViewModel?.CheckAll(ViewModel.Images, false);
        allUnusedButton.Click += (_, _) => ViewModel?.CheckAll(ViewModel.Unused, true);
        noUnusedButton.Click += (_, _) => ViewModel?.CheckAll(ViewModel.Unused, false);
        stopButton.Click += (_, _) => ViewModel?.Stop();
        continueButton.Click += (_, _) => ViewModel?.Continue();
        applyButton.Click += (_, _) => Apply();
        closeButton.Click += (_, _) => Close();
    }

    private void Apply()
    {
        try
        {
            ViewModel?.Apply();
        }
        catch (Exception exc)
        {
            MainViewModel.ShowError(exc);
        }
    }

    private void OnListKeyDown(object? sender, KeyEventArgs e)
    {
        if (e is { Key: Key.Space, KeyModifiers: KeyModifiers.None }
            && (sender as ListBox)?.SelectedItem is MediaRow row and (ImageRow { IsReduced: true } or ExtraFileRow { CanRemove: true }))
        {
            row.IsChecked = !row.IsChecked;
            e.Handled = true;
        }
    }
}
