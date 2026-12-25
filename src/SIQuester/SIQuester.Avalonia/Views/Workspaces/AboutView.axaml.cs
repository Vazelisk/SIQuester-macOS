using Avalonia.Controls;
using Avalonia.Interactivity;
using SIQuester.Mac.Services;
using SIQuester.Mac.Views.Workspaces.About;
using SIQuester.ViewModel;
using Utils;

namespace SIQuester.Mac.Views.Workspaces;

/// <summary>
/// Shows versions, authors and licences.
/// </summary>
public sealed partial class AboutView : UserControl
{
    private AboutPageModel? Model => root.DataContext as AboutPageModel;

    public AboutView()
    {
        InitializeComponent();

        PageModel.Track(this, root, (AboutViewModel viewModel) => new AboutPageModel(viewModel));
        PageFocus.Track(this, () => siteLink);

        siteLink.Click += (_, _) => Model?.Source.OpenSite.Execute(null);
        repositoryLink.Click += (_, _) => Open(AboutPageModel.RepositoryAddress);
        appLink.Click += (_, _) => Open(AboutPageModel.AppAddress);
        logsButton.Click += (_, _) => Open(AppEnvironment.LogFolder);
        copyButton.Click += (_, _) => MacClipboardService.SetText(Model?.Report ?? "");
    }

    private void Component_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: ComponentItem component })
        {
            Open(component.Address);
        }
    }

    private static void Open(string target)
    {
        try
        {
            Browser.Open(target);
        }
        catch (Exception exc)
        {
            MainViewModel.ShowError(exc);
        }
    }
}
