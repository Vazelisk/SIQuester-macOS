using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using SIQuester.Mac.Controls;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Views.Workspaces.Settings;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Views.Workspaces;

/// <summary>
/// Edits application settings. Changes are applied at once.
/// </summary>
/// <remarks>
/// Settings which have no effect on this computer are not shown: installation of updates, spell checking without dictionaries of the system.
/// </remarks>
public sealed partial class SettingsView : UserControl
{
    private SettingsPageModel? Model => root.DataContext as SettingsPageModel;

    public SettingsView()
    {
        InitializeComponent();

        PageModel.Track(this, root, (SettingsViewModel viewModel) => new SettingsPageModel(viewModel));
        PageFocus.Track(this, () => languageBox);
        addCostSetterButton.Click += (_, _) => AddCostSetter();
        resetButton.Click += (_, _) => Reset();
    }

    private void AddCostSetter()
    {
        Model?.AddCostSetter();

        // The first field of the new rule is ready for typing
        Dispatcher.UIThread.Post(() =>
        {
            if (costSetters.ContainerFromIndex(costSetters.ItemCount - 1)?.FindDescendant<NumberBox>() is { } box)
            {
                box.Focus();
                box.SelectAll();
            }
        }, DispatcherPriority.Input);
    }

    private void RemoveCostSetter_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: CostSetterRow row })
        {
            Model?.RemoveCostSetter(row);
        }
    }

    private void Reset()
    {
        var question = Loc.T(
            "Вернуть настройки по умолчанию? Язык и параметры GPT останутся прежними",
            "Restore default settings? The language and the GPT parameters will be kept");

        if (App.Current?.PlatformManager.Confirm(question) == true)
        {
            Model?.Reset();
        }
    }
}
