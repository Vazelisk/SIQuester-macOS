using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Views.Workspaces.Online;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Views.Workspaces;

/// <summary>
/// Imports packages from the online library.
/// </summary>
public sealed partial class ImportSIStorageView : UserControl
{
    private LibraryModel? Model => root.DataContext as LibraryModel;

    public ImportSIStorageView()
    {
        InitializeComponent();

        PageModel.Track(this, root, (ImportSIStorageViewModel viewModel) => new LibraryModel(viewModel));
        PageFocus.Track(this, () => filterBox);

        importButton.Click += (_, _) => Model?.Import();
        retryButton.Click += (_, _) => _ = Model?.ReloadAsync();
        packages.AddHandler(KeyDownEvent, OnPackagesKeyDown, RoutingStrategies.Tunnel);

        packages.DoubleTapped += (_, e) =>
        {
            if ((e.Source as Visual).FindAncestor<ListBoxItem>() != null)
            {
                Model?.Import();
            }
        };
    }

    private void OnPackagesKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            Model?.Import();
            e.Handled = true;
        }
    }
}
