using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Platform;
using Avalonia.Threading;
using SIQuester.Mac.Services;
using SIQuester.Mac.Tools.Frames.Sources;
using Utils;
using ControlExtensions = SIQuester.Mac.Helpers.ControlExtensions;

namespace SIQuester.Mac.Tools.Frames.Views;

/// <summary>
/// Shows the page which takes frames in a small view of the system browser engine or in the browser of the user.
/// </summary>
/// <remarks>
/// The view is always visible in the window: WebKit does not decode video in hidden views.
/// It is small because a native view cannot be covered by other controls, takes the keyboard and does not accept files from Finder.
/// </remarks>
internal sealed class FrameWebView : Decorator, IWebFrameHost
{
    private static readonly IBrush ScreenBrush = new ImmutableSolidColorBrush(Color.FromRgb(0x1b, 0x1b, 0x1b));
    private static readonly Uri EmptyPage = new("about:blank");

    private NativeWebView? _webView;
    private Uri? _address;

    /// <summary>
    /// Opens a page in the browser. Replaced in tests.
    /// </summary>
    internal static Action<string> BrowserOpener { get; set; } = Browser.Open;

    /// <summary>
    /// Use the browser of the user: some browsers know more formats than the system.
    /// </summary>
    public bool IsExternal { get; set; }

    /// <summary>
    /// Raised in the UI thread when the user has clicked the view, so the window has lost the keyboard.
    /// </summary>
    public event Action? Activated;

    /// <inheritdoc />
    public bool Show(Uri address) => Dispatcher.UIThread.Invoke(() =>
    {
        Close();
        _address = address;

        if (!IsExternal)
        {
            return TryOpen(address);
        }

        BrowserOpener(address.ToString());
        return true;
    });

    /// <inheritdoc />
    public void OnActivated() => Dispatcher.UIThread.Post(() => Activated?.Invoke());

    private bool TryOpen(Uri address)
    {
        // There is no browser engine in automated tests
        if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime)
        {
            return false;
        }

        try
        {
            var webView = new NativeWebView { Background = ScreenBrush };
            webView.EnvironmentRequested += OnEnvironmentRequested;
            webView.AdapterCreated += OnAdapterCreated;
            webView.NavigationStarted += OnNavigationStarted;
            webView.NewWindowRequested += (_, e) => e.Handled = true;

            Child = _webView = webView;
            ControlExtensions.ActiveWebViews++;
            webView.Navigate(address);
            return true;
        }
        catch (Exception exc)
        {
            // Any failure of the system component means that another engine must be used
            FileLog.Write("Error", nameof(FrameWebView), exc.ToString());
            Close();
            return false;
        }
    }

    /// <summary>
    /// Closes the page.
    /// </summary>
    public void Close()
    {
        if (_webView is not { } webView)
        {
            return;
        }

        _webView = null;
        ControlExtensions.ActiveWebViews--;

        try
        {
            webView.Navigate(EmptyPage);
        }
        catch (Exception exc)
        {
            FileLog.Write("Warning", nameof(FrameWebView), exc.Message);
        }

        Child = null;
    }

    private static void OnEnvironmentRequested(object? sender, WebViewEnvironmentRequestedEventArgs e)
    {
        if (e is AppleWKWebViewEnvironmentRequestedEventArgs environment)
        {
            environment.NonPersistentDataStore = true;
            environment.UpgradeKnownHostsToHTTPS = false;
        }
    }

    private static void OnAdapterCreated(object? sender, WebViewAdapterEventArgs e)
    {
        if (OperatingSystem.IsMacOS() && (sender as NativeWebView)?.TryGetPlatformHandle() is IAppleWKWebViewPlatformHandle handle)
        {
            WebKitActivity.Keep(handle.WKWebView);
        }
    }

    /// <summary>
    /// The view shows only its own page: a file dropped from Finder must not replace it.
    /// </summary>
    private void OnNavigationStarted(object? sender, WebViewNavigationStartingEventArgs e) =>
        e.Cancel = e.Request is { } address && address != _address && address.Scheme != EmptyPage.Scheme;
}
