using Avalonia.Controls;
using SIQuester.Mac.Tools;

namespace SIQuester.Mac.Views;

/// <summary>
/// Shown when there are no opened workspaces.
/// </summary>
public sealed partial class StartPageView : UserControl
{
    public StartPageView()
    {
        InitializeComponent();

        framesWizard.Click += (_, _) => PackageWizards.OpenMediaFolderWizard();
        tableImport.Click += (_, _) => PackageWizards.OpenTableImport();
    }
}
