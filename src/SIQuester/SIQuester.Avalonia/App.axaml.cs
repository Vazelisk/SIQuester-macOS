using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SIQuester.Mac.Controls;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services;
using SIQuester.Mac.Services.Spelling;
using SIQuester.Mac.Styles;
using SIQuester.Mac.Views;
using SIQuester.Model;
using SIQuester.ViewModel;
using SIQuester.ViewModel.Configuration;
using SIQuester.ViewModel.Contracts;
using SIQuester.ViewModel.Contracts.Host;
using SIQuester.ViewModel.Helpers;
using SIStatisticsService.Client;
using SIStorage.Service.Client;
using System.ComponentModel;
using System.Globalization;

namespace SIQuester.Mac;

/// <summary>
/// SIQuester application for macOS.
/// </summary>
public sealed partial class App : Application
{
    /// <summary>
    /// Delay between a settings change and saving of the settings file.
    /// </summary>
    private static readonly TimeSpan SettingsSaveDelay = TimeSpan.FromSeconds(2);

    private readonly List<string> _pendingFiles = [];

    private ServiceProvider? _services;
    private AppSettings? _settings;
    private MacPlatformManager? _platformManager;
    private MainViewModel? _mainViewModel;
    private WindowPlacement? _windowPlacement;
    private DispatcherTimer? _autoSaveTimer;
    private DispatcherTimer? _settingsTimer;
    private bool _isReady;

    /// <summary>
    /// Current application.
    /// </summary>
    internal static new App? Current => Application.Current as App;

    /// <summary>
    /// Application services.
    /// </summary>
    internal IServiceProvider Services => _services ?? throw new InvalidOperationException("Application is not initialized");

    internal MacPlatformManager PlatformManager => _platformManager ?? throw new InvalidOperationException("Application is not initialized");

    /// <summary>
    /// Main window or null if it has not been created yet.
    /// </summary>
    internal MainWindow? MainWindow => _platformManager?.MainWindow as MainWindow;

    internal MainViewModel MainViewModel => _mainViewModel ?? throw new InvalidOperationException("Application is not initialized");

    /// <summary>
    /// Spell checking or null if the main window has not been created yet.
    /// </summary>
    internal SpellingService? Spelling { get; private set; }

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
        TextMenuCaret.Enable();
        InactiveSelection.Enable();
        ToolTipBehavior.Enable();
        ModalToolTips.Enable();

        // The menu is filled later (see MainMenu), but the object must exist now: Avalonia exports the application menu right after
        // this method. Otherwise, it creates its own menu ("About Avalonia"), which cannot be replaced
        NativeMenu.SetMenu(this, []);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            StartDesktop(desktop);
        }

        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>
    /// Creates services, view models and the main window. Separated from the application lifetime to be available in tests.
    /// </summary>
    internal MainWindow CreateMainWindow(string[] args)
    {
        AppEnvironment.Initialize();

        _settings = SettingsStorage.Load(PlatformSettings?.GetColorValues().ThemeVariant == PlatformThemeVariant.Dark);
        AppSettings.Default = _settings;
        ApplyLanguage(_settings);
        ApplyStandardStrings();
        ThemeManager.Apply(this, _settings);
        _settings.PropertyChanged += Settings_PropertyChanged;

        _platformManager = new MacPlatformManager();
        _services = ConfigureServices(_settings, _platformManager);

        var logger = _services.GetRequiredService<ILogger<App>>();
        logger.LogInformation("Application started. Version: {version}, OS: {os}", typeof(App).Assembly.GetName().Version, Environment.OSVersion);

        _mainViewModel = new MainViewModel(
            args,
            _services.GetRequiredService<IOptions<AppOptions>>().Value,
            _services.GetRequiredService<IClipboardService>(),
            _services,
            _platformManager,
            _services.GetRequiredService<IDocumentViewModelFactory>(),
            _services.GetRequiredService<ILoggerFactory>())
        {
            CanRestoreDocuments = !RunningCopies.Register()
        };

        var window = new MainWindow { DataContext = _mainViewModel };

        _platformManager.MainWindow = window;
        MacPlatformManager.SelectionProvider = () => TextListEditor.LastFocused?.GetSelection();
        MacClipboardService.ClipboardProvider = () => window.Clipboard;

        window.Ready += OnMainWindowReady;

        var spelling = Spelling = new SpellingService(_settings);
        window.Ready += () => Dispatcher.UIThread.Post(spelling.Start, DispatcherPriority.ApplicationIdle);

        _settingsTimer = new DispatcherTimer { Interval = SettingsSaveDelay };
        _settingsTimer.Tick += (_, _) => SaveSettings();
        _settingsTimer.Start();

        return window;
    }

    private void StartDesktop(IClassicDesktopStyleApplicationLifetime desktop)
    {
        // Must be subscribed before the event loop starts: Finder passes the file right after the launch
        if (this.TryGetFeature<IActivatableLifetime>() is { } activatable)
        {
            activatable.Activated += OnActivated;
        }

        if (OperatingSystem.IsMacOS())
        {
            MacInput.Register(PlatformSettings?.HotkeyConfiguration);
        }

        Dispatcher.UIThread.UnhandledException += OnUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += (_, e) => FileLog.Write("Fatal", nameof(App), e.ExceptionObject.ToString() ?? "");

        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            FileLog.Write("Error", nameof(App), e.Exception.ToString());
            e.SetObserved();
        };

        desktop.MainWindow = CreateMainWindow(desktop.Args ?? []);
        _windowPlacement = WindowPlacement.Attach(desktop.MainWindow);
        desktop.ShutdownMode = ShutdownMode.OnMainWindowClose;

        desktop.ShutdownRequested += (_, e) =>
        {
            if (desktop.MainWindow is MainWindow window && !window.TryClose())
            {
                e.Cancel = true;
            }
        };

        desktop.Exit += (_, _) => Shutdown();
    }

    private static ServiceProvider ConfigureServices(AppSettings settings, MacPlatformManager platformManager)
    {
        var configuration = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(AppEnvironment.ContentFolder, "appsettings.json"), optional: true)
            .Build();

        var services = new ServiceCollection();

        services.AddLogging(logging =>
        {
            logging.SetMinimumLevel(LogLevel.Information);
            logging.AddProvider(new FileLoggerProvider());
        });

        // Optional network services: the editor works without them
        services.AddSIStatisticsServiceClient(configuration);
        services.AddSIStorageServiceClient(configuration);
        services.AddChgkServiceClient(configuration);

        services.AddSingleton<IConfiguration>(configuration);
        services.AddSingleton(settings);
        services.Configure<AppOptions>(configuration.GetSection(AppOptions.ConfigurationSectionName));
        services.AddSingleton<IClipboardService, MacClipboardService>();
        services.AddSingleton<IPlatformService>(platformManager);
        services.AddSIQuester();

        return services.BuildServiceProvider();
    }

    private static void ApplyLanguage(AppSettings settings)
    {
        CultureInfo culture;

        try
        {
            culture = new CultureInfo(settings.Language ?? "ru-RU");
        }
        catch (CultureNotFoundException)
        {
            culture = new CultureInfo("ru-RU");
        }

        settings.Language = culture.Name;
        CultureInfo.CurrentUICulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
    }

    /// <summary>
    /// Translates built-in strings of standard controls.
    /// </summary>
    private void ApplyStandardStrings()
    {
        Resources["StringTextFlyoutCutText"] = SIQuester.Properties.Resources.Cut;
        Resources["StringTextFlyoutCopyText"] = SIQuester.Properties.Resources.Copy;
        Resources["StringTextFlyoutPasteText"] = SIQuester.Properties.Resources.Paste;
        Resources["StringScrollBarScrollHere"] = Loc.T("Прокрутить сюда", "Scroll here");
        Resources["StringScrollBarTop"] = Loc.T("В начало", "Top");
        Resources["StringScrollBarBottom"] = Loc.T("В конец", "Bottom");
        Resources["StringScrollBarPageUp"] = Loc.T("Страница вверх", "Page up");
        Resources["StringScrollBarPageDown"] = Loc.T("Страница вниз", "Page down");
        Resources["StringScrollBarScrollUp"] = Loc.T("Прокрутить вверх", "Scroll up");
        Resources["StringScrollBarScrollDown"] = Loc.T("Прокрутить вниз", "Scroll down");
        Resources["StringScrollBarLeftEdge"] = Loc.T("К левому краю", "Left edge");
        Resources["StringScrollBarRightEdge"] = Loc.T("К правому краю", "Right edge");
        Resources["StringScrollBarPageLeft"] = Loc.T("Страница влево", "Page left");
        Resources["StringScrollBarPageRight"] = Loc.T("Страница вправо", "Page right");
        Resources["StringScrollBarScrollLeft"] = Loc.T("Прокрутить влево", "Scroll left");
        Resources["StringScrollBarScrollRight"] = Loc.T("Прокрутить вправо", "Scroll right");
    }

    private async void OnMainWindowReady()
    {
        if (_mainViewModel == null || _settings == null)
        {
            return;
        }

        try
        {
            await _mainViewModel.InitializeAsync();

            _isReady = true;
            OpenPendingFiles();
            UpdateAutoSave();
        }
        catch (Exception exc)
        {
            MainViewModel.ShowError(exc);
        }
    }

    private void OnActivated(object? sender, ActivatedEventArgs e)
    {
        if (e is FileActivatedEventArgs fileArgs)
        {
            _pendingFiles.AddRange(fileArgs.Files.Select(file => file.TryGetLocalPath()).OfType<string>());
            OpenPendingFiles();
        }
        else if (e.Kind == ActivationKind.Reopen && _platformManager?.MainWindow is { WindowState: WindowState.Minimized } window)
        {
            window.WindowState = _windowPlacement?.VisibleState ?? WindowState.Normal; // Click on the Dock icon
        }
    }

    private void OpenPendingFiles()
    {
        if (!_isReady || _pendingFiles.Count == 0)
        {
            return;
        }

        var files = _pendingFiles.ToArray();
        _pendingFiles.Clear();

        foreach (var file in files)
        {
            OpenFile(file);
        }

        _platformManager?.MainWindow?.Activate();
    }

    /// <summary>
    /// Opens the file or activates its tab when the file is already opened.
    /// </summary>
    internal void OpenFile(string path)
    {
        // An already opened file is activated by the view model
        MainViewModel.Open.Execute(path);
    }

    private void Settings_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_settings == null)
        {
            return;
        }

        if (e.PropertyName is nameof(AppSettings.Theme) or nameof(AppSettings.FontFamily) or nameof(AppSettings.FontSize))
        {
            Dispatcher.UIThread.Post(() => ThemeManager.Apply(this, _settings));
        }
        else if (e.PropertyName == nameof(AppSettings.AutoSave))
        {
            Dispatcher.UIThread.Post(UpdateAutoSave);
        }
    }

    /// <summary>
    /// Starts or stops auto-save: the setting is applied at once.
    /// </summary>
    private void UpdateAutoSave()
    {
        if (!_isReady || _settings == null)
        {
            return;
        }

        if (!_settings.AutoSave)
        {
            _autoSaveTimer?.Stop();
            return;
        }

        _autoSaveTimer ??= new DispatcherTimer(AppSettings.AutoSaveInterval, DispatcherPriority.Background, (_, _) => AutoSave());
        _autoSaveTimer.Start();
    }

    internal void AutoSave()
    {
        // A long text can be typed for several minutes before its field loses the focus.
        // Single-line fields are not touched: they can contain an unfinished number or file name
        if (MainWindow is { } window && window.FocusManager?.GetFocusedElement() is TextBox { AcceptsReturn: true })
        {
            window.FlushEditing();
        }

        _mainViewModel?.AutoSave();
    }

    private void SaveSettings()
    {
        if (_settings is { HasChanges: true })
        {
            SettingsStorage.Save(_settings);
        }
    }

    private void OnUnhandledException(object? sender, DispatcherUnhandledExceptionEventArgs e)
    {
        FileLog.Write("Error", nameof(App), e.Exception.ToString());
        e.Handled = true;

        // An unexpected error must not destroy unsaved documents: they are auto-saved and the editor goes on
        _mainViewModel?.AutoSave();

        Dispatcher.UIThread.Post(() => _platformManager?.ShowErrorMessage(
            $"{Loc.T("Непредвиденная ошибка. Документ остался открытым, подробности записаны в журнал", "Unexpected error. The document is still opened, see the log for details")}: {e.Exception.GetDescription()}"));
    }

    /// <summary>
    /// Releases resources and removes temporary files.
    /// </summary>
    internal void Shutdown()
    {
        _autoSaveTimer?.Stop();
        _settingsTimer?.Stop();
        SaveSettings();

        _mainViewModel?.Dispose();
        LocalContentServer.Shutdown();
        _platformManager?.Dispose();
        _services?.Dispose();

        // The last request to the system: if it fails or gets no answer, everything else has been already done
        Spelling?.Dispose();
    }
}
