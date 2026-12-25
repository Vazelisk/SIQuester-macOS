using Avalonia.Platform;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services;
using SIQuester.Mac.Services.Spelling;
using SIQuester.Model;
using SIQuester.ViewModel;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using Resources = SIQuester.Properties.Resources;

namespace SIQuester.Mac.Views.Workspaces.Settings;

/// <summary>
/// Prepares application settings for the settings page.
/// </summary>
public sealed class SettingsPageModel : ModelViewBase
{
    public const int MinimumFontSize = 8;
    public const int MaximumFontSize = 48;
    public const int MaximumPrice = 100_000;

    /// <summary>
    /// Answer options are marked with letters from A to Z.
    /// </summary>
    public const int MaximumOptionCount = 26;

    private readonly string _startLanguage = CultureInfo.CurrentUICulture.Name;
    private readonly SpellingService? _spelling = App.Current?.Spelling;

    internal SettingsPageModel(SettingsViewModel source)
    {
        Source = source;
        Fonts = [.. source.Fonts.Select(font => KeyValuePair.Create(font, font))];
        Models = [.. source.GPTModels.Select(model => KeyValuePair.Create(model, model))];

        Settings.PropertyChanged += Settings_PropertyChanged;
        Settings.CostSetters.CollectionChanged += CostSetters_CollectionChanged;

        if (_spelling != null)
        {
            _spelling.Changed += Spelling_Changed;
        }

        FillCostSetters();
    }

    /// <summary>
    /// View model of the original page.
    /// </summary>
    public SettingsViewModel Source { get; }

    public AppSettings Settings => Source.Model;

    /// <summary>
    /// Interface languages. Names are not translated, so everybody can find their own one.
    /// </summary>
    public IReadOnlyDictionary<string, string> Languages { get; } = new Dictionary<string, string>
    {
        ["ru-RU"] = "Русский",
        ["en-US"] = "English",
    };

    public IReadOnlyDictionary<string, string> Themes { get; } = new Dictionary<string, string>
    {
        [nameof(ThemeOption.Light)] = Resources.ThemeOptionLight,
        [nameof(ThemeOption.Dark)] = Resources.ThemeOptionDark,
        [nameof(ThemeOption.DarkGray)] = Resources.ThemeOptionDarkGray,
    };

    public IReadOnlyDictionary<string, string> FlatLayoutModes { get; } = new Dictionary<string, string>
    {
        [nameof(FlatLayoutMode.Table)] = Resources.Table,
        [nameof(FlatLayoutMode.List)] = Resources.List,
    };

    public IReadOnlyList<KeyValuePair<string, string>> Fonts { get; }

    public IReadOnlyList<KeyValuePair<string, string>> Models { get; }

    /// <summary>
    /// Is the selected language different from the one the application is running with.
    /// </summary>
    public bool IsRestartRequired => Settings.Language != _startLanguage;

    public string AutoSaveHint { get; } = string.Format(
        Loc.T(
            "Каждые {0} с изменения записываются в отдельную копию. Файл пакета меняется только при сохранении, а копия поможет после сбоя",
            "Changes are written to a separate copy every {0} seconds. The package file is changed only when you save it, and the copy helps after a failure"),
        AppSettings.AutoSaveInterval.TotalSeconds);

    /// <summary>
    /// Are there dictionaries in the system.
    /// </summary>
    public bool IsSpellingAvailable => _spelling?.IsAvailable == true;

    private void Spelling_Changed() => OnPropertyChanged(nameof(IsSpellingAvailable));

    /// <summary>
    /// Rules of the "Set prices" command.
    /// </summary>
    public ObservableCollection<CostSetterRow> CostSetters { get; } = [];

    private void Settings_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AppSettings.Language))
        {
            OnPropertyChanged(nameof(IsRestartRequired));
        }
    }

    private void CostSetters_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        switch (e.Action)
        {
            case NotifyCollectionChangedAction.Add:
                for (var i = 0; i < e.NewItems!.Count; i++)
                {
                    CostSetters.Insert(e.NewStartingIndex + i, new CostSetterRow((CostSetter)e.NewItems[i]!));
                }

                break;

            case NotifyCollectionChangedAction.Remove:
                for (var i = 0; i < e.OldItems!.Count; i++)
                {
                    CostSetters.RemoveAt(e.OldStartingIndex);
                }

                break;

            default:
                FillCostSetters();
                break;
        }
    }

    private void FillCostSetters()
    {
        CostSetters.Clear();

        foreach (var costSetter in Settings.CostSetters)
        {
            CostSetters.Add(new CostSetterRow(costSetter));
        }
    }

    /// <summary>
    /// Adds an empty rule.
    /// </summary>
    public void AddCostSetter() => Settings.CostSetters.AddItem.Execute(null);

    public void RemoveCostSetter(CostSetterRow row) => Settings.CostSetters.DeleteItem.Execute(row.Model);

    /// <summary>
    /// Restores default values. The language and the GPT parameters are kept, as in the original editor.
    /// </summary>
    public void Reset()
    {
        var flatScale = Settings.FlatScale;

        Source.Reset.Execute(null);

        // The same values as at the first launch: the default font of the original editor does not exist on a Mac, the theme follows the system
        Settings.FontFamily = SettingsStorage.DefaultFontFamily;
        Settings.Theme = App.Current?.PlatformSettings?.GetColorValues().ThemeVariant == PlatformThemeVariant.Dark ? ThemeOption.DarkGray : ThemeOption.Light;
        Settings.ShowToolTips = true;

        // The scale is reset without a notification: opened documents would keep the old one
        var defaultScale = Settings.FlatScale;

        if (flatScale != defaultScale)
        {
            Settings.FlatScale = flatScale;
            Settings.FlatScale = defaultScale;
        }
    }

    protected override void Dispose(bool disposing)
    {
        Settings.PropertyChanged -= Settings_PropertyChanged;
        Settings.CostSetters.CollectionChanged -= CostSetters_CollectionChanged;

        if (_spelling != null)
        {
            _spelling.Changed -= Spelling_Changed;
        }

        base.Dispose(disposing);
    }
}
