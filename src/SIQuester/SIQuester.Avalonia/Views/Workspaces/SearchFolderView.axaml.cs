using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Views.Workspaces.FolderSearch;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Views.Workspaces;

/// <summary>
/// Searches for a text in packages of a folder.
/// </summary>
public sealed partial class SearchFolderView : UserControl
{
    private FolderSearchModel? Model => root.DataContext as FolderSearchModel;

    public SearchFolderView()
    {
        InitializeComponent();

        PageModel.Track(this, root, (SearchFolderViewModel viewModel) => new FolderSearchModel(viewModel, App.Current!.MainViewModel));
        PageFocus.Track(this, () => query);

        folderButton.Click += (_, _) => Model?.SelectFolder();
        stopButton.Click += (_, _) => Stop();
        results.AddHandler(KeyDownEvent, OnResultsKeyDown, RoutingStrategies.Tunnel);

        results.DoubleTapped += (_, e) =>
        {
            if ((e.Source as Visual).FindAncestor<ListBoxItem>() != null)
            {
                OpenSelected();
            }
        };
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);

        if (e.Handled)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.Enter or Key.Down when query.IsFocused && results.ItemCount > 0:
                // The found texts are reached from the search field without the mouse
                results.SelectedIndex = Math.Max(0, results.SelectedIndex);
                results.ContainerFromIndex(results.SelectedIndex)?.Focus(NavigationMethod.Directional);
                e.Handled = true;
                break;

            case Key.Escape when Model?.IsSearching == true:
                Stop();
                e.Handled = true;
                break;
        }
    }

    /// <summary>
    /// Enter opens the selected text. The list itself uses this key for selection.
    /// </summary>
    private void OnResultsKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            OpenSelected();
            e.Handled = true;
        }
    }

    private void Stop()
    {
        Model?.Stop();
        query.Focus();
    }

    private async void OpenSelected()
    {
        if (Model is not { } model || results.SelectedItem is not FoundText item)
        {
            return;
        }

        try
        {
            await model.OpenAsync(item);
        }
        catch (Exception exc)
        {
            MainViewModel.ShowError(exc);
        }
    }
}
