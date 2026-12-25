using Avalonia.Headless.NUnit;
using NUnit.Framework;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Tools.Frames.Sources;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Works instead of a browser: loads the page, receives commands and sends answers. What the page does is decided by a test.
/// </summary>
internal sealed partial class FakeFramePage : IWebFrameHost, IDisposable
{
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(30) };
    private CancellationTokenSource _loading = new();
    private string _postUrl = "";
    private string _pageId = "";

    [GeneratedRegex(@"\}\)\((\{.*?\})\);", RegexOptions.Singleline)]
    private static partial Regex OptionsRegex();

    /// <summary>
    /// Page text.
    /// </summary>
    public string Html { get; private set; } = "";

    public int ShowCount { get; private set; }

    public bool CanShow { get; init; } = true;

    /// <summary>
    /// Commands in the order of receiving.
    /// </summary>
    public ConcurrentQueue<JsonNode> Commands { get; } = [];

    /// <summary>
    /// Processes a command. By default, there is no answer.
    /// </summary>
    public Func<FakeFramePage, JsonNode, Task> OnCommand { get; set; } = (_, _) => Task.CompletedTask;

    public bool Show(Uri address)
    {
        if (!CanShow)
        {
            return false;
        }

        ShowCount++;
        _loading.Cancel();
        _loading = new CancellationTokenSource();
        _ = Task.Run(() => LoadAsync(address, _loading.Token));
        return true;
    }

    private async Task LoadAsync(Uri address, CancellationToken cancellationToken)
    {
        try
        {
            Html = await _http.GetStringAsync(address, cancellationToken);
            var options = JsonNode.Parse(OptionsRegex().Matches(Html).Last().Groups[1].Value)!;
            _postUrl = (string)options["postUrl"]!;
            _pageId = Guid.NewGuid().ToString("N");

            using var response = await _http.GetAsync((string)options["eventsUrl"]!, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            await PostAsync(new { type = "ready", page = _pageId, isHidden = false, userAgent = "Test" });
            using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(cancellationToken), Encoding.UTF8);

            while (await reader.ReadLineAsync(cancellationToken) is { } line)
            {
                if (line.StartsWith("data: ", StringComparison.Ordinal))
                {
                    var command = JsonNode.Parse(line["data: ".Length..])!;

                    if ((string?)command["page"] == _pageId)
                    {
                        Commands.Enqueue(command);
                        _ = Task.Run(() => OnCommand(this, command), cancellationToken);
                    }
                }
            }
        }
        catch (Exception exc) when (exc is OperationCanceledException or IOException or HttpRequestException)
        {
            // The page has been closed
        }
    }

    public async Task<HttpStatusCode> PostAsync(object message)
    {
        using var content = new StringContent(JsonSerializer.Serialize(message), Encoding.UTF8, "application/json");
        using var response = await _http.PostAsync(_postUrl, content);
        return response.StatusCode;
    }

    public Task CloseAsync() => PostAsync(new { type = "closed", page = _pageId });

    /// <summary>
    /// Answers as the real page does. A picture is divided into parts which come in the reverse order.
    /// </summary>
    public static async Task AnswerAsync(FakeFramePage page, JsonNode command, byte[] picture, int partCount = 1)
    {
        var request = (int)command["request"]!;

        switch ((string?)command["type"])
        {
            case "open":
                await page.PostAsync(new { type = "opened", request, duration = 60.5, width = 640, height = 360, frameRate = 25.0 });
                break;

            case "capture":
                var data = Convert.ToBase64String(picture);
                var length = (data.Length + partCount - 1) / partCount;

                for (var part = partCount - 1; part >= 0; part--)
                {
                    var text = data.Substring(part * length, Math.Min(length, data.Length - part * length));
                    await page.PostAsync(new { type = "frame", request, part, count = partCount, time = (double)command["time"]! - 0.01, width = 640, height = 360, data = text });
                }

                break;
        }
    }

    public Task<HttpResponseMessage> GetFileAsync(string url, long from, long to)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Range = new RangeHeaderValue(from, to);
        return _http.SendAsync(request);
    }

    public void OnActivated() => IsActivated = true;

    /// <summary>
    /// The user has clicked the page.
    /// </summary>
    public bool IsActivated { get; private set; }

    public void Dispose()
    {
        _loading.Cancel();
        _http.Dispose();
    }
}

/// <summary>
/// Checks messages between the application and the page which takes frames.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class FrameGrabberPageTests
{
    private static readonly WebFrameLimits ShortLimits = new() { Connection = TimeSpan.FromSeconds(20), Opening = TimeSpan.FromMilliseconds(700), Capture = TimeSpan.FromMilliseconds(700) };

    private static readonly byte[] Picture = [.. Enumerable.Range(0, 5000).Select(index => (byte)(index * 7))];

    private static string CreateFile(int length = 100_000)
    {
        var path = Path.Combine(TestEnvironment.CreateFolder(), "Рио & RIO.mp4");
        File.WriteAllBytes(path, [.. Enumerable.Range(0, length).Select(index => (byte)index)]);
        return path;
    }

    [AvaloniaTest]
    public async Task Video_IsOpened_AndFramesAreReceived()
    {
        using var client = new FakeFramePage { OnCommand = (page, command) => FakeFramePage.AnswerAsync(page, command, Picture, 3) };
        using var page = new WebFramePage(client);
        using var source = await new WebFrameEngine(page).OpenAsync(CreateFile(), CancellationToken.None);

        Assert.That(source.Info, Is.EqualTo(new VideoInfo(TimeSpan.FromSeconds(60.5), 640, 360, 25)));

        var frame = await source.CaptureAsync(TimeSpan.FromSeconds(12.25), 1280, CancellationToken.None);
        Assert.That(frame.Data, Is.EqualTo(Picture), "Parts are joined in the right order");
        Assert.That(frame.Time.TotalSeconds, Is.EqualTo(12.24).Within(0.0001), "The page returns the exact time of the frame");

        var commands = client.Commands.ToArray();
        Assert.That(commands.Select(command => (string?)command["type"]), Is.EqualTo(new[] { "open", "capture" }));
        Assert.That(((double)commands[1]["time"]!, (int)commands[1]["maxSize"]!), Is.EqualTo((12.25, 1280)));

        // Big files are read by parts
        using var response = await client.GetFileAsync((string)commands[0]["url"]!, 1000, 1009);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.PartialContent));
        Assert.That(response.Content.Headers.ContentRange!.Length, Is.EqualTo(100_000));
        Assert.That(await response.Content.ReadAsByteArrayAsync(), Is.EqualTo(Enumerable.Range(1000, 10).Select(index => (byte)index)));
    }

    [AvaloniaTest]
    public async Task Page_IsProtected_AndTranslated()
    {
        using var client = new FakeFramePage();
        using var page = new WebFramePage(client);
        await page.ConnectAsync(CancellationToken.None);

        Assert.That(client.Html, Does.Contain("default-src 'none'"));
        Assert.That(client.Html, Does.Contain("<html lang=\"ru\">").And.Contain("Не закрывайте вкладку"));
        Assert.That(client.Html, Does.Not.Contain("{{").And.Not.Contain("/*options*/"));

        await client.PostAsync(new { type = "activated" });
        Assert.That(() => client.IsActivated, Is.True.After(5000, 20), "The window must take the keyboard back");
    }

    [AvaloniaTest]
    public async Task SilentPage_IsLoadedAgain_AndOtherVideosWork()
    {
        var isStuck = true;

        using var client = new FakeFramePage
        {
            OnCommand = (page, command) => isStuck && (string?)command["type"] == "capture" ? Task.CompletedTask : FakeFramePage.AnswerAsync(page, command, Picture)
        };

        using var page = new WebFramePage(client, ShortLimits);
        var engine = new WebFrameEngine(page);
        using var source = await engine.OpenAsync(CreateFile(), CancellationToken.None);

        var watch = Stopwatch.StartNew();
        var error = await FramePageSession.GetErrorAsync(() => source.CaptureAsync(TimeSpan.FromSeconds(5), 1280, CancellationToken.None));
        Assert.That(error.Problem, Is.EqualTo(FrameSourceProblem.NoAnswer));
        Assert.That(watch.Elapsed, Is.LessThan(TimeSpan.FromSeconds(10)));

        isStuck = false;
        Assert.That((await source.CaptureAsync(TimeSpan.FromSeconds(5), 1280, CancellationToken.None)).Data, Is.EqualTo(Picture), "The video is opened again in the new page");
        Assert.That(client.ShowCount, Is.EqualTo(2));

        using var other = await engine.OpenAsync(CreateFile(), CancellationToken.None);
        Assert.That(client.ShowCount, Is.EqualTo(2));
    }

    [AvaloniaTest]
    public async Task ClosedPage_IsOpenedAgain_WithoutAnError()
    {
        var isClosed = false;

        using var client = new FakeFramePage
        {
            OnCommand = async (page, command) =>
            {
                if ((string?)command["type"] == "capture" && !isClosed)
                {
                    isClosed = true;
                    await page.CloseAsync(); // The user has closed the tab of the browser
                    return;
                }

                await FakeFramePage.AnswerAsync(page, command, Picture);
            }
        };

        using var page = new WebFramePage(client);
        using var source = await new WebFrameEngine(page).OpenAsync(CreateFile(), CancellationToken.None);

        Assert.That((await source.CaptureAsync(TimeSpan.FromSeconds(5), 1280, CancellationToken.None)).Data, Is.EqualTo(Picture));
        Assert.That(client.ShowCount, Is.EqualTo(2));
    }

    [AvaloniaTest]
    public async Task Waiting_IsCancelled_AtOnce()
    {
        using var client = new FakeFramePage();
        using var page = new WebFramePage(client);
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));
        var watch = Stopwatch.StartNew();

        try
        {
            await new WebFrameEngine(page).OpenAsync(CreateFile(), cancellation.Token);
            Assert.Fail("The operation has not been cancelled");
        }
        catch (OperationCanceledException)
        {
            Assert.That(watch.Elapsed, Is.LessThan(TimeSpan.FromSeconds(8)));
        }
    }

    [AvaloniaTest]
    public async Task Problems_AreReported()
    {
        using var client = new FakeFramePage
        {
            OnCommand = (page, command) => page.PostAsync(new { type = "failed", request = (int)command["request"]!, code = 4, message = "unknown format" })
        };

        using var page = new WebFramePage(client);
        var error = await FramePageSession.GetErrorAsync(() => new WebFrameEngine(page).OpenAsync(CreateFile(), CancellationToken.None));
        Assert.That((error.Problem, error.Message), Is.EqualTo((FrameSourceProblem.UnknownFormat, "unknown format")));

        using var absent = new FakeFramePage { CanShow = false };
        using var other = new WebFramePage(absent);
        error = await FramePageSession.GetErrorAsync(() => new WebFrameEngine(other).OpenAsync(CreateFile(), CancellationToken.None));
        Assert.That(error.Problem, Is.EqualTo(FrameSourceProblem.NoEngine));
    }
}
