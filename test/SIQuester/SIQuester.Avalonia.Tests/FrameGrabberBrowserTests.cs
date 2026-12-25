using Avalonia.Headless.NUnit;
using NUnit.Framework;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Tools.Frames.Sources;

namespace SIQuester.Mac.Tests;


/// <summary>
/// Shows the page which takes frames in a real browser.
/// </summary>
internal sealed class BrowserFrameHost : IWebFrameHost, IAsyncDisposable
{
    private readonly List<Uri> _addresses = [];

    public HeadlessBrowser? Browser { get; private set; }

    /// <summary>
    /// Number of loadings of the page.
    /// </summary>
    public int ShowCount => _addresses.Count;

    public bool Show(Uri address)
    {
        _addresses.Add(address);
        _ = OpenAsync(address);
        return true;
    }

    private async Task OpenAsync(Uri address)
    {
        try
        {
            if (Browser == null)
            {
                Browser = await HeadlessBrowser.OpenAsync(address.ToString(), TestEnvironment.CreateFolder(), 800, 600);
            }
            else
            {
                await Browser.SendAsync("Page.navigate", new { url = address.ToString() });
            }
        }
        catch (Exception exc)
        {
            TestContext.Out.WriteLine($"The browser has not been opened: {exc}");
        }
    }

    public void OnActivated() { }

    /// <summary>
    /// Opens another tab over the page.
    /// </summary>
    public async Task HideAsync()
    {
        await Browser!.SendAsync("Runtime.evaluate", new { expression = "window.open('about:blank')", userGesture = true });

        for (var i = 0; i < 50 && (string?)await Browser.EvaluateAsync("document.visibilityState") != "hidden"; i++)
        {
            await Task.Delay(50);
        }

        Assert.That((string?)await Browser.EvaluateAsync("document.visibilityState"), Is.EqualTo("hidden"));
    }

    public async ValueTask DisposeAsync()
    {
        if (Browser != null)
        {
            await FrameGrabberVideo.CloseAsync(Browser);
        }
    }
}

/// <summary>
/// Page opened in a browser.
/// </summary>
/// <remarks>
/// It is closed by the test itself: methods marked with TearDown are not called after a failure.
/// </remarks>
internal sealed class FramePageSession : IAsyncDisposable
{
    public BrowserFrameHost Host { get; } = new();

    public WebFramePage Page { get; }

    public WebFrameEngine Engine { get; }

    public FramePageSession()
    {
        // Time limits are long: tests are often executed on a loaded computer
        var limit = TimeSpan.FromSeconds(50);
        Page = new WebFramePage(Host, new WebFrameLimits { Connection = limit, Opening = limit, Capture = limit });
        Engine = new WebFrameEngine(Page);
    }

    public Task<IFrameSource> OpenAsync(string file) => Engine.OpenAsync(file, CancellationToken.None);

    /// <summary>
    /// Gets the number written on the frame which is shown at the given moment.
    /// </summary>
    public async Task<int> GetNumberAsync(IFrameSource source, double seconds, int maxSize = 1920)
    {
        var picture = await source.CaptureAsync(TimeSpan.FromSeconds(seconds), maxSize, CancellationToken.None);
        return FrameGrabberVideo.ReadNumber(picture.Data);
    }

    /// <remarks>
    /// Assertions of NUnit block the UI thread while they are waiting, and the tested code needs it.
    /// </remarks>
    public static async Task<FrameSourceException> GetErrorAsync(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (FrameSourceException exc)
        {
            TestContext.Out.WriteLine($"{exc.Problem}: {exc.Message}");
            return exc;
        }

        throw new AssertionException("There is no error");
    }

    public ValueTask DisposeAsync()
    {
        Page.Dispose();
        return Host.DisposeAsync();
    }
}

/// <summary>
/// Checks that the real page gives exactly the required frames. Skipped when SIQ_BROWSER does not contain a path to a Chromium-based browser.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class FrameGrabberBrowserTests
{
    [AvaloniaTest]
    public async Task EveryPosition_GivesExactlyItsFrame()
    {
        var options = new FrameGrabberVideo.Options[]
        {
            new(),
            new() { TimeScale = 24000, FrameLength = 1001, KeyInterval = 240, IsHeaderFirst = false }
        };
        var files = await FrameGrabberVideo.GetAsync(options);
        await using var session = new FramePageSession();
        var random = new Random(5);

        foreach (var (file, item) in files.Zip(options))
        {
            using var source = await session.OpenAsync(file);
            Assert.That(source.Info.Duration.TotalSeconds, Is.EqualTo(item.Count / item.Rate).Within(0.05));
            Assert.That((source.Info.Width, source.Info.Height), Is.EqualTo((item.Width, item.Height)));
            Assert.That(source.Info.FrameRate, Is.EqualTo(item.Rate).Within(0.05));

            // Random places, the beginning, the end, neighbour frames forward and back
            int[] frames = [.. Enumerable.Range(0, 12).Select(_ => random.Next(item.Count)), 0, item.Count - 1, 100, 101, 102, 101, 100, 99];

            foreach (var frame in frames)
            {
                var picture = await source.CaptureAsync(TimeSpan.FromSeconds((frame + random.NextDouble() * 0.9 + 0.05) / item.Rate), 1920, CancellationToken.None);
                Assert.That(FrameGrabberVideo.ReadNumber(picture.Data), Is.EqualTo(frame));
                Assert.That(picture.Time.TotalSeconds, Is.EqualTo(frame / item.Rate).Within(0.001), "The exact time of the frame is returned");
            }
        }
    }

    [AvaloniaTest]
    public async Task HiddenPage_GoesOnWorking()
    {
        var files = await FrameGrabberVideo.GetAsync(new FrameGrabberVideo.Options(), new FrameGrabberVideo.Options { Count = 150 });
        await using var session = new FramePageSession();

        using var first = await session.OpenAsync(files[0]);
        Assert.That(await session.GetNumberAsync(first, 2.02), Is.EqualTo(50));

        await session.Host.HideAsync();

        foreach (var frame in new[] { 10, 200, 201, 30, 249 })
        {
            Assert.That(await session.GetNumberAsync(first, (frame + 0.5) / 25), Is.EqualTo(frame));
        }

        // Browsers do not load files in a hidden tab until something has been played in it
        using var second = await session.OpenAsync(files[1]);
        Assert.That(await session.GetNumberAsync(second, 4.02), Is.EqualTo(100));
        Assert.That(session.Host.ShowCount, Is.EqualTo(1));
    }

    [AvaloniaTest]
    public async Task Page_IsLoadedAgain_WhenItHasBeenClosed()
    {
        var files = await FrameGrabberVideo.GetAsync(new FrameGrabberVideo.Options());
        await using var session = new FramePageSession();

        using var source = await session.OpenAsync(files[0]);
        Assert.That(await session.GetNumberAsync(source, 2.02), Is.EqualTo(50));

        await session.Host.Browser!.SendAsync("Page.navigate", new { url = "about:blank" });
        Assert.That(await session.GetNumberAsync(source, 6.02), Is.EqualTo(150));
        Assert.That(session.Host.ShowCount, Is.EqualTo(2));
    }
}

/// <summary>
/// Checks how the real page works with unusual files. Skipped when SIQ_BROWSER does not contain a path to a Chromium-based browser.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class FrameGrabberFilesTests
{
    [AvaloniaTest]
    public async Task BrokenFiles_AreReported_AndDoNotDisturbOthers()
    {
        var good = (await FrameGrabberVideo.GetAsync(new FrameGrabberVideo.Options()))[0];
        var folder = TestEnvironment.CreateFolder();

        var text = Path.Combine(folder, "text.mp4");
        File.WriteAllText(text, string.Concat(Enumerable.Repeat("It is not a video. ", 1000)));

        var empty = Path.Combine(folder, "empty.mp4");
        File.WriteAllBytes(empty, []);

        // Loading of the file has been interrupted: the description exists but the most part of data does not
        var cut = Path.Combine(folder, "cut.mp4");
        var data = await File.ReadAllBytesAsync(good);
        File.WriteAllBytes(cut, data[..(data.Length / 3)]);

        await using var session = new FramePageSession();

        Assert.That((await FramePageSession.GetErrorAsync(() => session.OpenAsync(text))).Problem, Is.EqualTo(FrameSourceProblem.UnknownFormat));
        Assert.That((await FramePageSession.GetErrorAsync(() => session.OpenAsync(empty))).Problem, Is.EqualTo(FrameSourceProblem.UnknownFormat));

        using (var source = await session.OpenAsync(cut))
        {
            Assert.That(await session.GetNumberAsync(source, 1.02), Is.EqualTo(25), "The existing part is available");
            var error = await FramePageSession.GetErrorAsync(() => session.GetNumberAsync(source, 9));
            Assert.That(error.Problem, Is.EqualTo(FrameSourceProblem.Broken), "The old picture must not be returned instead of the absent one");
            Assert.That(await session.GetNumberAsync(source, 2.02), Is.EqualTo(50));
        }

        using var next = await session.OpenAsync(good);
        Assert.That(await session.GetNumberAsync(next, 5.02), Is.EqualTo(125));
        Assert.That(session.Host.ShowCount, Is.EqualTo(1), "The page has not been loaded again");
    }

    [AvaloniaTest]
    public async Task RecordedVideo_WithoutDuration_IsMeasured()
    {
        string file;

        await using (var encoder = await FrameGrabberVideo.OpenAsync())
        {
            file = await encoder.RecordAsync("record.webm", 1500);
        }

        await using var session = new FramePageSession();
        using var source = await session.OpenAsync(file);

        Assert.That(source.Info.Duration.TotalSeconds, Is.InRange(1, 2.5));
        Assert.That((await source.CaptureAsync(TimeSpan.FromSeconds(1), 320, CancellationToken.None)).Data, Is.Not.Empty);
    }

    [AvaloniaTest]
    public async Task Pictures_AreReduced_AndBigOnes_ComeInParts()
    {
        var files = await FrameGrabberVideo.GetAsync(new FrameGrabberVideo.Options { Width = 1920, Height = 1080, Count = 30 }, new FrameGrabberVideo.Options());
        await using var session = new FramePageSession();

        using var big = await session.OpenAsync(files[0]);
        using var small = await session.OpenAsync(files[1]);

        // Noise over the video makes the picture bigger than one message can contain
        await session.Host.Browser!.EvaluateAsync("""
            {
                const draw = CanvasRenderingContext2D.prototype.drawImage;
                CanvasRenderingContext2D.prototype.drawImage = function (...args) {
                    draw.apply(this, args);
                    if (this.canvas.width === 1920) {
                        const image = this.getImageData(0, 0, 1920, 520);
                        for (let i = 0; i < image.data.length; i += 4) { image.data[i] = Math.random() * 256; image.data[i + 1] = Math.random() * 256; }
                        this.putImageData(image, 0, 0);
                    }
                };
            }
            """);

        var picture = await big.CaptureAsync(TimeSpan.FromSeconds(0.5), 1920, CancellationToken.None);
        Assert.That(picture.Data, Has.Length.GreaterThan(1024 * 1024));
        Assert.That(FrameGrabberVideo.ReadNumber(picture.Data), Is.EqualTo(12));

        var reduced = await big.CaptureAsync(TimeSpan.FromSeconds(0.5), 480, CancellationToken.None);
        using var bitmap = SkiaSharp.SKBitmap.Decode(reduced.Data);
        Assert.That((bitmap.Width, bitmap.Height), Is.EqualTo((480, 270)));

        // Two videos are used at the same time
        var numbers = await Task.WhenAll(Enumerable.Range(0, 6).Select(index => session.GetNumberAsync(index % 2 == 0 ? big : small, (index * 4 + 0.5) / 25, 480)));
        Assert.That(numbers, Is.EqualTo(new[] { 0, 4, 8, 12, 16, 20 }));
    }

    [AvaloniaTest]
    public async Task Page_HasNoErrors()
    {
        var files = await FrameGrabberVideo.GetAsync(new FrameGrabberVideo.Options());
        await using var session = new FramePageSession();

        using var source = await session.OpenAsync(files[0]);
        await session.GetNumberAsync(source, 2.02);
        await session.Host.Browser!.EvaluateAsync("1");

        Assert.That(session.Host.Browser.Log, Is.Empty);

        if (TestEnvironment.ScreenshotFolder is { Length: > 0 } folder)
        {
            Directory.CreateDirectory(folder);
            await session.Host.Browser.ScreenshotAsync(Path.Combine(folder, "browser-page.png"));
        }

        session.Page.Dispose();
        await Task.Delay(200);

        Assert.That((string?)await session.Host.Browser.EvaluateAsync("document.getElementById('hint').textContent"), Does.Contain("закрыто в SIQuester"));
    }
}
