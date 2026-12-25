using Avalonia.Headless.NUnit;
using Avalonia.Input;
using NUnit.Framework;
using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views.Dialogs;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Question preview: exchange with the original player page through the local server.
/// </summary>
internal sealed class QuestionPreviewTests
{
    /// <summary>
    /// Opens the preview and the page of the question. The automatic playback is paused: steps are changed by the test.
    /// </summary>
    private static async Task<(QuestionPlayView view, PlayerPageClient page)> OpenAsync(DialogHost host, int number)
    {
        var view = await host.OpenPreviewAsync(number);
        await host.User.ClickAsync(view.browserButton);
        return (view, await PlayerPageClient.OpenAsync(host.App, host.OpenedAddress!));
    }

    [AvaloniaTest]
    public async Task Media_IsPublished_WithRightBytes()
    {
        using var host = await DialogHost.StartWithDemoAsync();

        foreach (var (number, type) in new[] { (15, ContentTypes.Image), (16, ContentTypes.Audio), (17, ContentTypes.Video), (30, ContentTypes.Html) })
        {
            var item = host.Questions[number - 1].Model.GetContent().First(content => content.Type == type);
            var expected = await ReadAsync(host.Document.GetCollectionByMediaType(type).TryGetStreamInfo(item.Value)!.Stream);
            var (_, page) = await OpenAsync(host, number);

            using (page)
            {
                await host.App.WaitAsync(() => page.Rest.Any(IsContent));
                var address = (string)page.Rest.First(IsContent)["content"]![0]!["value"]!;

                Assert.That(address, Does.StartWith("http://127.0.0.1:"));
                Assert.That(await page.Http.GetByteArrayAsync(address), Is.EqualTo(expected), type);

                // Web engines do not play video without byte ranges
                using var request = new HttpRequestMessage(HttpMethod.Get, address) { Headers = { Range = new RangeHeaderValue(10, 19) } };
                using var response = await page.Http.SendAsync(request);
                Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.PartialContent));
                Assert.That(await response.Content.ReadAsByteArrayAsync(), Is.EqualTo(expected[10..20]));

                // Scripts of package pages must not have access to the player page
                Assert.That(new Uri(address).Port == new Uri(host.OpenedAddress!).Port, Is.EqualTo(type != ContentTypes.Html));
            }

            await host.User.PressAsync(Key.Escape);
        }
    }

    private static bool IsContent(JsonNode message) => (string?)message["type"] == "content" && message["content"]!.AsArray().Count > 0;

    private static async Task<byte[]> ReadAsync(Stream stream)
    {
        using var buffer = new MemoryStream();

        await using (stream)
        {
            await stream.CopyToAsync(buffer);
        }

        return buffer.ToArray();
    }

    [AvaloniaTest]
    public async Task Frames_AreSentOneAfterAnother()
    {
        using var host = await DialogHost.StartAsync(TestPackages.CreateSimple());
        var body = host.Questions[0].Model.Parameters[QuestionParameterNames.Question].ContentValue!;
        var files = Enumerable.Range(1, 6).Select(number => TestPictures.Create(Path.Combine(TestEnvironment.CreateFolder(), $"film01_{number}.jpg"), seed: number)).ToArray();
        body.Clear();

        foreach (var file in files)
        {
            host.Document.Images.AddFile(file);
            body.Add(new ContentItem { Type = ContentTypes.Image, IsRef = true, Value = Path.GetFileName(file), Duration = TimeSpan.FromSeconds(5) });
        }

        var (view, page) = await OpenAsync(host, 1);

        using (page)
        {
            await page.ReadAsync(8);

            for (var i = 0; i < files.Length; i++)
            {
                var message = (await page.ReadAsync(1)).Single();
                Assert.That(PlayerPageClient.GetCode(message), Is.EqualTo("C(image)"));
                Assert.That(await page.Http.GetByteArrayAsync((string)message["content"]![0]!["value"]!), Is.EqualTo(await File.ReadAllBytesAsync(files[i])));
                Assert.That(view.Player!.Remaining, Is.EqualTo(TimeSpan.FromSeconds(5)).Within(TimeSpan.FromSeconds(1)));

                await page.PressAsync("Space");
            }

            Assert.That(PlayerPageClient.GetCodes(await page.ReadAsync(1)), Is.EqualTo("B"));
        }
    }

    [AvaloniaTest]
    public async Task Page_WorksOffline_AndHasStrictPolicy()
    {
        using var host = await DialogHost.StartWithDemoAsync();
        var (_, page) = await OpenAsync(host, 15);

        using (page)
        {
            var policy = Regex.Match(page.Html, "Content-Security-Policy\" content=\"([^\"]+)\"").Groups[1].Value;
            Assert.That(policy, Does.StartWith("default-src 'none'; script-src 'self' 'nonce-"));
            Assert.That(policy, Does.Not.Contain("http").And.Not.Contain("*").And.Not.Contain("eval"));

            // Everything except the server itself is available without the internet
            foreach (Match match in Regex.Matches(page.Html, "https?://[^\"' ]+"))
            {
                Assert.That(new Uri(match.Value).Host, Is.EqualTo("127.0.0.1"));
            }

            var folder = Regex.Match(page.Html, "<base href=\"([^\"]+)\"").Groups[1].Value;

            foreach (Match match in Regex.Matches(page.Html, "<script defer=\"defer\" src=\"([^\"]+)\""))
            {
                using var response = await page.Http.GetAsync(folder + match.Groups[1].Value);
                Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
                Assert.That(response.Content.Headers.ContentType!.MediaType, Is.EqualTo("text/javascript"));
            }

            using var foreignFile = await page.Http.GetAsync(folder + "..%2Fappsettings.json");
            Assert.That(foreignFile.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        }
    }

    [AvaloniaTest]
    public async Task ReloadedPage_ShowsTheSameState_AndDoesNotLoseMessages()
    {
        using var host = await DialogHost.StartWithDemoAsync();
        var (_, page) = await OpenAsync(host, 14);

        using (page)
        {
            await page.ReadAsync(9);
            await page.PressAsync("Space");
            await page.ReadAsync(1);
        }

        // The user reloads the page: the old connection is closed and a new one is opened
        using var reloaded = await PlayerPageClient.OpenAsync(host.App, host.OpenedAddress!);
        Assert.That(PlayerPageClient.GetCodes(await reloaded.ReadAsync(10)), Is.EqualTo("LN(ru) E Q R T S C() S R(…) C(text)"));

        await reloaded.PressAsync("ArrowRight");
        Assert.That(PlayerPageClient.GetCodes(await reloaded.ReadAsync(1)), Is.EqualTo("B"));
    }

    [AvaloniaTest]
    public async Task NextQuestion_IsShownInTheSameWindowOfTheBrowser()
    {
        using var host = await DialogHost.StartWithDemoAsync();
        var (view, page) = await OpenAsync(host, 14);

        using (page)
        {
            await page.ReadAsync(9);
            await page.PressAsync("ArrowDown");

            // The page is loaded again: it may use only links of its question
            Assert.That(PlayerPageClient.GetCodes(await page.ReadAsync(1)), Is.EqualTo("?reload"));
            Assert.That(page.Rest, Is.Empty);
            Assert.That(view.Player!.Question, Is.EqualTo(host.Questions[14]));
        }

        using var nextPage = await PlayerPageClient.OpenAsync(host.App, host.OpenedAddress!);
        Assert.That(PlayerPageClient.GetCodes(await nextPage.ReadAsync(9)), Is.EqualTo("LN(ru) E Q R T S C() S C(image)"));
    }

    [AvaloniaTest]
    public async Task QuestionChangedDuringLoading_IsLoadedAgain()
    {
        using var host = await DialogHost.StartWithDemoAsync();
        var view = await host.OpenPreviewAsync(14);
        await host.User.ClickAsync(view.browserButton);

        // The page has been received but it is not ready yet
        using (var page = await PlayerPageClient.LoadAsync(host.App, host.OpenedAddress!))
        {
            await host.User.PressAsync(Key.Down);
            await host.User.PressAsync(Key.Down);
            await page.ConnectAsync();
            Assert.That(PlayerPageClient.GetCodes(await page.ReadAsync(1)), Is.EqualTo("?reload"));
            Assert.That(page.Rest, Is.Empty);
        }

        using var nextPage = await PlayerPageClient.OpenAsync(host.App, host.OpenedAddress!);
        Assert.That(PlayerPageClient.GetCodes(await nextPage.ReadAsync(9)), Is.EqualTo("LN(ru) E Q R T S C() S A(audio)"));
    }

    [AvaloniaTest]
    public async Task ClosedDialog_StopsTheServer()
    {
        using var host = await DialogHost.StartWithDemoAsync();
        var (view, page) = await OpenAsync(host, 15);

        using (page)
        {
            await page.ReadAsync(9);
            await page.PressAsync("Escape");
            await host.App.WaitAsync(() => page.IsClosed);

            Assert.That(host.Document.Dialog, Is.Null);
            Assert.That(host.TryFind<QuestionPlayView>(), Is.Null);
            Assert.That(view.Player, Is.Null);
            Assert.That(Mac.Helpers.ControlExtensions.ActiveWebViews, Is.Zero);
            Assert.That(await IsAvailableAsync(page.Http, host.OpenedAddress!), Is.False);
        }
    }

    private static async Task<bool> IsAvailableAsync(HttpClient http, string address)
    {
        try
        {
            using var response = await http.GetAsync(address);
            return true;
        }
        catch (HttpRequestException)
        {
            return false;
        }
    }

    [AvaloniaTest]
    public async Task ExternalLinks_AreAllowedOnlyForTheirSites()
    {
        using var host = await DialogHost.StartWithDemoAsync();

        host.Questions[14].Model.Parameters[QuestionParameterNames.Question].ContentValue![0] =
            new ContentItem { Type = ContentTypes.Image, Value = "https://example.com:8080/a.png?x=1" };

        var (_, page) = await OpenAsync(host, 15);

        using (page)
        {
            Assert.That(page.Html, Does.Contain("img-src 'self' data: https://example.com:8080;"));
            Assert.That(page.Html, Does.Contain("script-src 'self' 'nonce-"));
            await host.App.WaitAsync(() => page.Rest.Any(IsContent));
            Assert.That((string?)page.Rest.First(IsContent)["content"]![0]!["value"], Is.EqualTo("https://example.com:8080/a.png?x=1"));
        }
    }

    [AvaloniaTest]
    public async Task Restart_RemovesTheRightAnswer()
    {
        using var host = await DialogHost.StartWithDemoAsync();
        var (_, page) = await OpenAsync(host, 20);

        using (page)
        {
            await page.ReadAsync(9);
            await host.User.PressAsync(Key.A);
            Assert.That(PlayerPageClient.GetCodes(await page.ReadAsync(5)), Is.EqualTo("B E R RAS C(image)"));

            await host.User.PressAsync(Key.R);
            var messages = await page.ReadAsync(8);
            Assert.That(PlayerPageClient.GetCodes(messages), Is.EqualTo("E Q R T S C() S C(text)"));
            Assert.That((string?)messages[3]["caption"], Is.EqualTo("Контент вопросов, 900"));
        }
    }
}
