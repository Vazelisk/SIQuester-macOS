using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Microsoft.Extensions.DependencyInjection;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Views.Workspaces.Online;
using SIQuester.ViewModel;
using SIQuester.ViewModel.Contracts;
using SIQuester.ViewModel.Model;

namespace SIQuester.Mac.Views.Workspaces;

/// <summary>
/// Imports tours from the online question database.
/// </summary>
public sealed partial class ImportDBStorageView : UserControl
{
    private TourDatabaseModel? Model => root.DataContext as TourDatabaseModel;

    public ImportDBStorageView()
    {
        InitializeComponent();

        PageModel.Track(this, root, (ImportDBStorageViewModel viewModel) => new TourDatabaseModel(
            viewModel,
            App.Current!.MainViewModel,
            App.Current.Services.GetRequiredService<IDocumentViewModelFactory>()));

        PageFocus.Track(this, () => filterBox);

        importButton.Click += (_, _) => Import();
        retryButton.Click += (_, _) => _ = Model?.LoadAsync();
        tree.AddHandler(TreeViewItem.ExpandedEvent, OnNodeExpanded);
        tree.AddHandler(KeyDownEvent, OnTreeKeyDown, RoutingStrategies.Tunnel);

        tree.DoubleTapped += (_, e) =>
        {
            // A double click on a tournament expands it: this is done by the tree itself
            if ((e.Source as Visual).FindAncestor<TreeViewItem>()?.DataContext is DBNode { ChildrenLoaded: true, Children.Length: 0 })
            {
                Import();
            }
        };
    }

    private void OnNodeExpanded(object? sender, RoutedEventArgs e)
    {
        if (e.Source is TreeViewItem { DataContext: DBNode { ChildrenLoaded: false } node })
        {
            _ = Model?.ExpandAsync(node);
        }
    }

    private void OnTreeKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            Import();
            e.Handled = true;
        }
    }

    private void Import() => _ = Model?.ImportAsync();
}
