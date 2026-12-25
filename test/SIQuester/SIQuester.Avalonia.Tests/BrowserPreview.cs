using NUnit.Framework;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views.Dialogs;
using SIQuester.Mac.Views.Player;
using System.Diagnostics;
using System.Text.Json.Nodes;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Question preview whose page is opened in a real browser.
/// </summary>
internal sealed class BrowserPreview : IDisposable
{
    /// <summary>
    /// Text of the game table.
    /// </summary>
    public const string TableText = "document.querySelector('#table').innerText";

    private readonly DialogHost _host;
    private readonly QuestionPlayView _view;
    private readonly HeadlessBrowser _browser;

    /// <summary>
    /// Player of the current question.
    /// </summary>
    public QuestionPlayer Player => _view.Player ?? throw new InvalidOperationException("The preview is closed");

    private BrowserPreview(DialogHost host, QuestionPlayView view, HeadlessBrowser browser) => (_host, _view, _browser) = (host, view, browser);

    /// <summary>
    /// Opens the question with the provided number. The playback is paused. The test is skipped when there is no browser.
    /// </summary>
    public static async Task<BrowserPreview> OpenAsync(DialogHost host, int number)
    {
        if (string.IsNullOrEmpty(HeadlessBrowser.ExecutablePath))
        {
            Assert.Ignore("SIQ_BROWSER does not contain a path to a Chromium-based browser");
        }

        var view = await host.OpenPreviewAsync(number);
        await host.User.ClickAsync(view.browserButton);

        var preview = new BrowserPreview(host, view, await HeadlessBrowser.OpenAsync(host.OpenedAddress!, TestEnvironment.CreateFolder(), 1280, 640));

        try
        {
            await host.App.WaitAsync(() => view.Player!.CanPlayMedia);
            return preview;
        }
        catch
        {
            preview.Dispose();
            throw;
        }
    }

    public Task<JsonNode?> EvaluateAsync(string script) => _browser.EvaluateAsync(script);

    /// <summary>
    /// Waits until the script returns true.
    /// </summary>
    public async Task WaitAsync(string condition)
    {
        var watch = Stopwatch.StartNew();

        while (watch.Elapsed < TimeSpan.FromSeconds(15))
        {
            if ((bool?)await EvaluateAsync(condition) == true)
            {
                return;
            }

            await _host.App.LayoutAsync();
        }

        Assert.Fail($"{condition}; board: {await EvaluateAsync(TableText)}; log: {string.Join('\n', _browser.Log)}");
    }

    /// <summary>
    /// Presses a key on the page.
    /// </summary>
    public Task PressAsync(string key, string code, int keyCode) =>
        _browser.SendAsync("Input.dispatchKeyEvent", new { type = "keyDown", key, code, windowsVirtualKeyCode = keyCode });

    /// <summary>
    /// Saves a screenshot of the page when the screenshot folder is set.
    /// </summary>
    public async Task ScreenshotAsync(string name)
    {
        if (TestEnvironment.ScreenshotFolder is { Length: > 0 } folder)
        {
            Directory.CreateDirectory(folder);
            await _browser.ScreenshotAsync(Path.Combine(folder, name + ".png"));
        }
    }

    /// <summary>
    /// The page must work without errors. Only a missing font format is allowed: the browser takes the next one.
    /// </summary>
    public void AssertNoErrors() =>
        Assert.That(_browser.Log.Where(entry => entry.Contains("\"error\"", StringComparison.Ordinal) && !entry.Contains(".woff", StringComparison.Ordinal)), Is.Empty);

    public void Dispose() => _browser.Dispose();
}
