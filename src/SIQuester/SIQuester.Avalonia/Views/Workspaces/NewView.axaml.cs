using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Microsoft.Extensions.DependencyInjection;
using SIQuester.Mac.Controls;
using SIQuester.Mac.Tools;
using SIQuester.Mac.Views.Workspaces.NewPackage;
using SIQuester.ViewModel;
using SIQuester.ViewModel.Contracts;
using System.Globalization;

namespace SIQuester.Mac.Views.Workspaces;

/// <summary>
/// Creates a new package from a ready set of parameters or a template.
/// </summary>
public sealed partial class NewView : UserControl
{
    private NewPackageModel? Model => root.DataContext as NewPackageModel;

    public NewView()
    {
        InitializeComponent();

        PageModel.Track(this, root, (NewViewModel viewModel) => new NewPackageModel(
            viewModel,
            App.Current!.MainViewModel,
            App.Current.Services.GetRequiredService<IDocumentViewModelFactory>()));

        PageFocus.Track(this, () => starts.ContainerFromIndex(starts.SelectedIndex));

        createButton.Click += (_, _) => Create();
        removeButton.Click += (_, _) => Model?.RemoveTemplate();
        wizardButton.Click += (_, _) => PackageWizards.OpenMediaFolderWizard();
        starts.DoubleTapped += (_, _) => Create();
        starts.KeyDown += Starts_KeyDown;

        AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);
    }

    private void Starts_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is Key.Delete or Key.Back && Model is { Selected.IsOwn: true } model)
        {
            model.RemoveTemplate();
            e.Handled = true;
        }
    }

    /// <summary>
    /// Enter creates the package from any field. A default button is not used: it would react to Enter pressed in other tabs.
    /// </summary>
    private void OnPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || e.Source is Button and not ToggleButton)
        {
            return;
        }

        // The first Enter in a number field applies the number, so the user sees the result before creation
        if (e.Source is NumberBox box && box.Text != box.Value.ToString(CultureInfo.InvariantCulture))
        {
            return;
        }

        Create();
        e.Handled = true;
    }

    private void Create()
    {
        // Numbers are applied when their fields lose the focus
        if (TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is ICommitEditor editor)
        {
            editor.Commit();
        }

        Model?.Create();
    }
}
