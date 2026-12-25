using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using NUnit.Framework;
using SIPackages.Core;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views.Editors;
using SIQuester.ViewModel;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.RegularExpressions;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Player of sounds and videos: the page provided by the local server and the window. There is no web view on the headless platform.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed partial class MediaPlaybackTests
{
    private static readonly byte[] Sound = [.. Enumerable.Range(0, 1000).Select(i => (byte)i)];

    private readonly List<string> _opened = [];

    /// <summary>
    /// The shared server is stopped together with the application, so it cannot be used by several tests.
    /// </summary>
    private LocalContentServer _server = null!;

    [SetUp]
    public void SetUp()
    {
        _opened.Clear();
        MediaPlayback.ExternalOpener = _opened.Add;
        _server = new LocalContentServer();
    }

    [TearDown]
    public void TearDown() => _server.Dispose();

    private static string CreateFile(string name)
    {
        var path = Path.Combine(TestEnvironment.CreateFolder(), name);
        File.WriteAllBytes(path, Sound);
        return path;
    }

    [GeneratedRegex("fetch\\(\"([^\"]+)\"")]
    private static partial Regex PostUrlRegex();

    [GeneratedRegex("EventSource\\(\"([^\"]+)\"")]
    private static partial Regex EventsUrlRegex();

    private static string GetAddress(Regex regex, string page) => Regex.Unescape(regex.Match(page).Groups[1].Value);

    [AvaloniaTest]
    public async Task Page_IsProvided_ByLocalServer()
    {
        using var host = await AppHost.StartAsync();
        using var client = new HttpClient();
        using var session = new MediaPlayerSession(CreateFile("Песня & шум.mp3"), false, _server);

        using var response = await client.GetAsync(session.PageUrl);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("text/html"));

        var page = await response.Content.ReadAsStringAsync();
        Assert.That(page, Does.Contain("<audio id=\"media\" controls autoplay"));
        Assert.That(page, Does.Contain($"src=\"{session.SourceUrl}\""));
        Assert.That(page, Does.Contain("default-src 'none'"));

        // The player works offline and never tells other sites what the user is listening to
        var addresses = Regex.Matches(page, @"https?://[^/""';\s]+").Select(match => match.Value).Distinct();
        Assert.That(addresses, Is.EqualTo(new[] { $"http://127.0.0.1:{_server.Port}" }));

        // Browser engines request media by parts
        using var request = new HttpRequestMessage(HttpMethod.Get, session.SourceUrl) { Headers = { Range = new RangeHeaderValue(10, 19) } };
        using var part = await client.SendAsync(request);
        Assert.That(part.StatusCode, Is.EqualTo(HttpStatusCode.PartialContent));
        Assert.That(part.Content.Headers.ContentType?.MediaType, Is.EqualTo("audio/mpeg"));
        Assert.That(part.Content.Headers.ContentRange?.ToString(), Is.EqualTo("bytes 10-19/1000"));
        Assert.That(await part.Content.ReadAsByteArrayAsync(), Is.EqualTo(Sound[10..20]));
    }

    [AvaloniaTest]
    public async Task ExternalVideo_IsAllowed_ByPagePolicy()
    {
        using var host = await AppHost.StartAsync();
        using var client = new HttpClient();
        using var session = new MediaPlayerSession("https://example.com:8080/films/1.mp4?a=1&b=2", true, _server);

        var page = await client.GetStringAsync(session.PageUrl);
        Assert.That(page, Does.Contain("<video id=\"media\""));
        Assert.That(page, Does.Contain("src=\"https://example.com:8080/films/1.mp4?a=1&amp;b=2\""));
        Assert.That(page, Does.Contain("media-src https://example.com:8080;"));
    }

    [AvaloniaTest]
    public async Task State_FollowsMessages_OfPage()
    {
        using var host = await AppHost.StartAsync();
        using var client = new HttpClient();
        using var session = new MediaPlayerSession(CreateFile("1.mp3"), false, _server);
        var (states, closed) = (new List<MediaPlayerState>(), 0);
        session.StateChanged += () => states.Add(session.State);
        session.CloseRequested += () => closed++;

        var page = await client.GetStringAsync(session.PageUrl);
        var address = GetAddress(PostUrlRegex(), page);

        async Task postAsync(string message)
        {
            using var response = await client.PostAsync(address, new StringContent(message, Encoding.UTF8));
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
        }

        Assert.That(session.State, Is.EqualTo(MediaPlayerState.Opening));
        await postAsync("{\"type\":\"ready\",\"duration\":3.24}");
        await host.WaitAsync(() => session.State == MediaPlayerState.Ready);
        Assert.That(session.Duration, Is.EqualTo(TimeSpan.FromSeconds(3.24)));

        await postAsync("{\"type\":\"ended\"}");
        await host.WaitAsync(() => session.State == MediaPlayerState.Ended);

        foreach (var message in new[] { "", "text", "[]", "{}", "{\"type\":\"ready\"}", "{\"type\":\"ready\",\"duration\":1e300}", "{\"type\":5}", "{\"type\":\"unknown\"}" })
        {
            await postAsync(message);
        }

        await postAsync("{\"type\":\"close\"}");
        await host.WaitAsync(() => closed == 1);
        await postAsync("{\"type\":\"error\",\"code\":4}");
        await host.WaitAsync(() => session.State == MediaPlayerState.Failed);
        Assert.That(states, Is.EqualTo(new[] { MediaPlayerState.Ready, MediaPlayerState.Ended, MediaPlayerState.Failed }), "Wrong messages are ignored");
    }

    [AvaloniaTest]
    public async Task Playback_IsStopped_WhenSessionIsClosed()
    {
        using var host = await AppHost.StartAsync();
        using var client = new HttpClient();
        var session = new MediaPlayerSession(CreateFile("1.mp3"), false, _server);

        var page = await client.GetStringAsync(session.PageUrl);
        using var events = new StreamReader(await client.GetStreamAsync(GetAddress(EventsUrlRegex(), page)));

        session.Dispose();
        session.Dispose();

        var text = await events.ReadToEndAsync().WaitAsync(TimeSpan.FromSeconds(10));
        Assert.That(text, Does.Contain("data: {\"type\":\"stop\"}"));

        using var response = await client.GetAsync(session.PageUrl);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound), "The page does not exist any more");
    }

    /// <summary>
    /// Finds a question of the demo package with the media type.
    /// </summary>
    private static async Task<(EditorHost host, ContentItemsView view, ContentItemView item)> ShowAsync(string contentType)
    {
        var host = await EditorHost.StartAsync(TestEnvironment.CopyPackage(TestEnvironment.DemoPackage), 1000, 640);
        var question = host.Document.Package.Rounds[0].Themes.SelectMany(theme => theme.Questions).First(item => item.GetContent().Any(content => content.Model.Type == contentType));
        var view = await host.ShowAsync(new ContentItemsView(), EditorHost.GetBody(question), question);
        return (host, view, view.ItemViews.First(item => item.Item.Model.Type == contentType));
    }

    private static Button GetPlayButton(ContentItemView view) =>
        view.FindDescendant<Button>(button => (string?)ToolTip.GetTip(button) == "Старт") ?? throw new InvalidOperationException("There is no button");

    private static async Task<MediaPlayerWindow> WaitForPlayerAsync(EditorHost host)
    {
        await host.WaitAsync(() => host.HasWindow<MediaPlayerWindow>());
        await host.LayoutAsync();
        return host.GetWindow<MediaPlayerWindow>();
    }

    [AvaloniaTest]
    public async Task Sound_IsOpenedExternally_WithoutBrowserEngine()
    {
        var (host, _, item) = await ShowAsync(ContentTypes.Audio);
        using var _ = host;

        // The first click must work: the file is unpacked at that moment
        EditorHost.Click(GetPlayButton(item));
        var window = await WaitForPlayerAsync(host);
        Assert.That(window.Title, Is.EqualTo("sample-3s.mp3"));
        Assert.That(window.Message, Does.StartWith("Встроенный проигрыватель не может воспроизвести этот файл"));
        Assert.That(window.OpenButton.IsFocused, Is.True);
        PageLayout.AssertNothingIsCut((Control)window.Content!);
        await host.ScreenshotThemesAsync("editors-player-sound", window);

        host.Press(Key.Enter, window: window);
        await host.WaitAsync(() => _opened.Count == 1);
        Assert.That(Path.GetFileName(_opened[0]), Is.EqualTo("sample-3s.mp3"), "Other applications show the name of the file");
        Assert.That(new FileInfo(_opened[0]).Length, Is.GreaterThan(1000));
        Assert.That(host.HasWindow<MediaPlayerWindow>(), Is.False, "Two players must not sound together");
        Assert.That(host.Document.Changed, Is.False);
    }

    [AvaloniaTest]
    public async Task Player_IsSingle_AndClosedFromKeyboard()
    {
        var (host, view, item) = await ShowAsync(ContentTypes.Video);
        using var _ = host;

        EditorHost.Click(GetPlayButton(item));
        var first = await WaitForPlayerAsync(host);
        await host.ScreenshotAsync("editors-player-video", first);

        // A double click does the same
        EditorHost.DoubleClick(item);
        await host.WaitAsync(() => !first.IsVisible && host.HasWindow<MediaPlayerWindow>());
        Assert.That(host.Window.OwnedWindows.OfType<MediaPlayerWindow>().Count(), Is.EqualTo(1));

        host.Press(Key.Escape, window: host.GetWindow<MediaPlayerWindow>());
        Assert.That(host.HasWindow<MediaPlayerWindow>(), Is.False);

        // Space plays the selected item
        item.Focus();
        host.Press(Key.Space);
        host.Press(Key.Escape, window: await WaitForPlayerAsync(host));

        host.ClickMenu(ContentMenus.CreateItemMenu(view, item), "Воспроизвести");
        host.Press(Key.W, RawInputModifiers.Control, await WaitForPlayerAsync(host));
        Assert.That(host.HasWindow<MediaPlayerWindow>(), Is.False);

        // The question preview stops the player
        host.ClickMenu(ContentMenus.CreateItemMenu(view, item), "Воспроизвести");
        await WaitForPlayerAsync(host);
        MediaPlayback.Stop();
        Assert.That(host.HasWindow<MediaPlayerWindow>(), Is.False);
    }

    [AvaloniaTest]
    public async Task Message_ExplainsOpusFormat()
    {
        using var host = await EditorHost.StartAsync(TestPackages.CreateSimple());
        ContentOperations.AddFiles(host.Body, 1, [CreateFile("Тема.opus")]);
        var view = await host.ShowAsync(new ContentItemsView(), host.Body);

        view.Preview(host.Body[1]);
        var window = await WaitForPlayerAsync(host);
        Assert.That(window.Message, Does.Contain("macOS 15.4"));
        PageLayout.AssertNothingIsCut((Control)window.Content!);
    }

    [AvaloniaTest]
    public async Task HtmlPage_IsOpened_InBrowser()
    {
        var (host, view, item) = await ShowAsync(ContentTypes.Html);
        using var _ = host;

        EditorHost.Click(item);
        host.ClickMenu(ContentMenus.CreateItemMenu(view, item), "Открыть в браузере");
        await host.WaitAsync(() => _opened.Count == 1);
        Assert.That(Path.GetFileName(_opened[0]), Is.EqualTo(item.Item.Model.Value));

        // External links are opened as they are
        host.Dialogs.Text = "https://example.com/page.html";
        view.Items!.LinkUri.Execute(ContentTypes.Html);
        await host.LayoutAsync();
        view.Preview(view.Items.Single(content => content.Model is { Type: ContentTypes.Html, IsRef: false }));
        await host.WaitAsync(() => _opened.Count == 2);
        Assert.That(_opened[1], Is.EqualTo("https://example.com/page.html"));
    }

    [AvaloniaTest]
    public async Task Page_PlaysFiles_InRealBrowser()
    {
        if (string.IsNullOrEmpty(HeadlessBrowser.ExecutablePath))
        {
            Assert.Ignore("SIQ_BROWSER is not set");
        }

        using var host = await EditorHost.StartAsync(TestEnvironment.CopyPackage(TestEnvironment.DemoPackage));

        foreach (var file in host.Document.Audio.Files.Concat<MediaOwnerViewModel>(host.Document.Video.Files).Cast<MediaItemViewModel>())
        {
            var isVideo = file.Type == SIPackages.CollectionNames.VideoStorageName;
            using var session = new MediaPlayerSession((await file.LoadMediaAsync())!.Uri, isVideo, _server);
            using var browser = await HeadlessBrowser.OpenAsync(session.PageUrl.AbsoluteUri, TestEnvironment.CreateFolder(), 860, 500);

            await host.WaitAsync(() => session.State == MediaPlayerState.Ready);
            Assert.That(session.Duration.TotalSeconds, Is.InRange(2, 60), file.Name);

            // Playback stops together with the session
            session.Dispose();
            var watch = Stopwatch.StartNew();

            while ((bool?)await browser.EvaluateAsync("media.paused && !media.getAttribute('src')") != true)
            {
                Assert.That(watch.Elapsed.TotalSeconds, Is.LessThan(10), "The page has not been stopped");
                await host.LayoutAsync(100);
            }

            Assert.That(browser.Log, Is.Empty);
        }
    }
}
