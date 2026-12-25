using Avalonia.Controls;
using Avalonia.Input;
using SIQuester.Mac.Views.Workspaces.Loading;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Views.Workspaces;

/// <summary>
/// Shown while a package is being opened. When it cannot be opened, explains the reason.
/// </summary>
public sealed partial class DocumentLoaderView : UserControl
{
    private LoadingPageModel? Model => root.DataContext as LoadingPageModel;

    public DocumentLoaderView()
    {
        InitializeComponent();

        PageModel.Track(this, root, (DocumentLoaderViewModel viewModel) => new LoadingPageModel(viewModel, App.Current!.MainViewModel));

        var focus = PageFocus.Track(this, () => Model?.IsFailed == true ? closeButton : cancelButton);

        errorPanel.PropertyChanged += (_, e) =>
        {
            if (e.Property == IsVisibleProperty)
            {
                focus.Restore(); // The "Cancel" button has disappeared
            }
        };

        cancelButton.Click += (_, _) => Model?.Close();
        closeButton.Click += (_, _) => Model?.Close();
        retryButton.Click += (_, _) => Model?.Retry();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);

        if (!e.Handled && e.Key == Key.Escape)
        {
            Model?.Close();
            e.Handled = true;
        }
    }
}
