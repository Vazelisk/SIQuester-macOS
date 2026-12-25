using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Threading;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services;
using ControlExtensions = SIQuester.Mac.Helpers.ControlExtensions;

namespace SIQuester.Mac.Views.Editors;

/// <summary>
/// Plays audio and video. When it is impossible, offers to open the file in another application.
/// </summary>
internal sealed class MediaPlayerWindow : Window
{
    /// <summary>
    /// The browser engine opens a local file much faster. If there is no answer, something is wrong with it.
    /// </summary>
    private static readonly TimeSpan OpeningTimeout = TimeSpan.FromSeconds(12);

    private readonly MediaPlayerSession _session;
    private readonly string _title;
    private readonly bool _isVideo;
    private readonly Panel _screen = new() { Background = EditorUi.ScreenBrush };
    private readonly TextBlock _status = EditorUi.CreateHint("");
    private readonly DispatcherTimer _timer = new() { Interval = OpeningTimeout };
    private NativeWebView? _webView;

    /// <summary>
    /// Message about impossible playback. Null while everything is all right.
    /// </summary>
    internal string? Message { get; private set; }

    /// <summary>
    /// Opens the file in the default system application.
    /// </summary>
    internal Button OpenButton { get; }

    internal MediaPlayerSession Session => _session;

    protected override Type StyleKeyOverride => typeof(Window);

    /// <summary>
    /// Creates a player.
    /// </summary>
    /// <param name="session">Page with the file.</param>
    /// <param name="title">File name.</param>
    /// <param name="isVideo">Is it a video.</param>
    /// <param name="openExternally">Opens the file in another application.</param>
    public MediaPlayerWindow(MediaPlayerSession session, string title, bool isVideo, Action openExternally)
    {
        _session = session;
        _title = title;
        _isVideo = isVideo;

        Title = title;
        Width = isVideo ? 860 : 520;
        Height = isVideo ? 560 : 170;
        MinWidth = 360;
        MinHeight = 150;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        this.WithResource(BackgroundProperty, "WindowBackgroundBrush");
        this.WithResource(ForegroundProperty, "WindowForegroundBrush");

        OpenButton = new Button { Content = Loc.T("Открыть во внешней программе", "Open in external application") };

        OpenButton.Click += (_, _) => EditorUi.Execute(() =>
        {
            // Two players must not sound together
            _session.Dispose();
            openExternally();
            Close();
        });

        DockPanel.SetDock(OpenButton, Dock.Right);

        var footer = new DockPanel { Margin = new Thickness(10, 8), Children = { OpenButton, _status } };
        DockPanel.SetDock(footer, Dock.Bottom);

        Content = new DockPanel { Children = { footer, _screen } };

        _session.StateChanged += ShowState;
        _session.CloseRequested += Close;
        _timer.Tick += (_, _) => OnTimeout();
        EditorUi.CloseByKeys(this);
        ShowState();
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);

        try
        {
            if (CreateWebView(this) is { } webView)
            {
                OpenPage(webView);
                return;
            }
        }
        catch (Exception exc)
        {
            // Any failure of the system component leads to the message with another way to open the file
            FileLog.Write("Warning", nameof(MediaPlayerWindow), exc.Message);
        }

        _session.Fail();
    }

    private void OpenPage(NativeWebView webView)
    {
        _webView = webView;
        ControlExtensions.ActiveWebViews++;

        webView.EnvironmentRequested += OnEnvironmentRequested;

        // The page contains only the player, so nothing else can be opened here
        webView.NavigationStarted += (_, e) => e.Cancel = e.Request is { } address && address != _session.PageUrl && address.Scheme != "about";
        webView.NewWindowRequested += (_, e) => e.Handled = true;

        _screen.Children.Add(webView);
        webView.Navigate(_session.PageUrl);
        _timer.Start();
    }

    private static void OnEnvironmentRequested(object? sender, WebViewEnvironmentRequestedEventArgs e)
    {
        if (e is AppleWKWebViewEnvironmentRequestedEventArgs environment)
        {
            environment.NonPersistentDataStore = true;
            environment.UpgradeKnownHostsToHTTPS = false; // The local server has no certificate
        }
    }

    /// <summary>
    /// Creates a system web view. Returns null when the window does not belong to a desktop system.
    /// </summary>
    private static NativeWebView? CreateWebView(TopLevel topLevel) =>
        topLevel.TryGetPlatformHandle() is { HandleDescriptor: "HWND" or "NSWindow" or "NSView" or "XID" } ? new NativeWebView { Background = EditorUi.ScreenBrush } : null;

    private void OnTimeout()
    {
        _timer.Stop();

        if (_session.State == MediaPlayerState.Opening)
        {
            _session.Fail();
        }
    }

    private void ShowState()
    {
        switch (_session.State)
        {
            case MediaPlayerState.Opening:
                _status.Text = Loc.T("Загрузка…", "Loading…");
                break;

            case MediaPlayerState.Failed:
                _timer.Stop();
                ShowMessage();
                break;

            default:
                _timer.Stop();
                _status.Text = _session.Duration > TimeSpan.Zero ? DurationText.FormatWithUnits(TimeSpan.FromSeconds(Math.Round(_session.Duration.TotalSeconds, 1))) : "";
                break;
        }
    }

    /// <summary>
    /// Shows why the file is not played.
    /// </summary>
    private void ShowMessage()
    {
        CloseWebView();

        Message = Path.GetExtension(_title).Equals(".opus", StringComparison.OrdinalIgnoreCase)
            ? Loc.T(
                "Встроенный проигрыватель не может воспроизвести этот файл. Формат OPUS поддерживается начиная с macOS 15.4. В игре файл будет работать.",
                "The built-in player cannot play this file. OPUS format is supported since macOS 15.4. The file will work in the game.")
            : Loc.T(
                "Встроенный проигрыватель не может воспроизвести этот файл. Откройте его во внешней программе.",
                "The built-in player cannot play this file. Open it in an external application.");

        _status.Text = "";

        _screen.Children.Add(new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(24, 8),
            Spacing = 8,
            Children =
            {
                EditorUi.CreateIcon(_isVideo ? "app_video" : "app_audio", 32, "WarningBrush"),
                new TextBlock { Text = Message, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center }
            }
        });

        OpenButton.Classes.Add("accent");
        OpenButton.Focus();
    }

    private void CloseWebView()
    {
        if (_webView == null)
        {
            return;
        }

        // An empty page guarantees that the sound is stopped
        _webView.Navigate(new Uri("about:blank"));
        _screen.Children.Remove(_webView);
        _webView = null;
        ControlExtensions.ActiveWebViews--;
    }

    protected override void OnClosed(EventArgs e)
    {
        _timer.Stop();
        _session.StateChanged -= ShowState;
        _session.Dispose();
        CloseWebView();
        base.OnClosed(e);
    }
}
