using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Platform;
using SIQuester.Mac.Services;

namespace SIQuester.Mac.Views.Player;

/// <summary>
/// Shows the original player page in the system web view (WebKit on macOS).
/// </summary>
internal sealed class PlayerWebView : Decorator
{
    /// <summary>
    /// Colour of the board: the page must not flash white while it is loading.
    /// </summary>
    private static readonly IBrush BoardBrush = new ImmutableSolidColorBrush(Color.Parse("#0A0E30"));

    private static readonly Uri EmptyPage = new("about:blank");

    private readonly PlayerSite _site;
    private NativeWebView? _webView;

    public PlayerWebView(PlayerSite site) => _site = site;

    /// <summary>
    /// Can the web view be created. It needs a real window: there is none in automated tests.
    /// </summary>
    public static bool IsSupported => Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime;

    /// <summary>
    /// Opens the page.
    /// </summary>
    /// <returns>False if the system has no web view.</returns>
    public bool TryOpen(Uri address)
    {
        try
        {
            var webView = new NativeWebView { Background = BoardBrush };
            webView.EnvironmentRequested += OnEnvironmentRequested;
            webView.NavigationStarted += OnNavigationStarted;
            webView.NewWindowRequested += OnNewWindowRequested;

            Child = _webView = webView;
            Helpers.ControlExtensions.ActiveWebViews++;

            webView.Navigate(address);
            return true;
        }
        catch (Exception exc)
        {
            // Any failure of the system component must lead to the simple view, not to an error message
            FileLog.Write("Error", nameof(PlayerWebView), exc.ToString());
            Close();
            return false;
        }
    }

    /// <summary>
    /// Closes the page and stops its sound.
    /// </summary>
    public void Close()
    {
        if (_webView is not { } webView)
        {
            return;
        }

        _webView = null;
        Helpers.ControlExtensions.ActiveWebViews--;

        try
        {
            webView.Navigate(EmptyPage);
        }
        catch (Exception exc)
        {
            FileLog.Write("Warning", nameof(PlayerWebView), exc.Message);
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

    private void OnNavigationStarted(object? sender, WebViewNavigationStartingEventArgs e)
    {
        // Package pages must not lead the user to other sites
        if (e.Request is { } address && !_site.IsAllowed(address))
        {
            e.Cancel = true;
        }
    }

    private static void OnNewWindowRequested(object? sender, WebViewNewWindowRequestedEventArgs e) => e.Handled = true;
}
