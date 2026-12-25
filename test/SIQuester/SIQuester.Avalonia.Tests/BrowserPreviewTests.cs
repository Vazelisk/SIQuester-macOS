using Avalonia.Headless.NUnit;
using Avalonia.Input;
using NUnit.Framework;
using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Tests.Helpers;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Pictures, answer options and HTML on the original player page in a real browser.
/// </summary>
internal sealed class BrowserPreviewTests
{
    /// <summary>
    /// Pictures appear gradually, so they are counted when they are completely visible.
    /// </summary>
    private const string VisibleImages = "[...document.querySelectorAll('#table img.inGameImg')].filter(i => i.naturalWidth > 0 && getComputedStyle(i).opacity > 0.99).length";

    [AvaloniaTest]
    public async Task Page_ShowsPictures_Options_AndAnswers()
    {
        using var host = await DialogHost.StartWithDemoAsync();
        using var preview = await BrowserPreview.OpenAsync(host, 23);

        await preview.WaitAsync($"{VisibleImages} === 4");
        await preview.WaitAsync("[...document.fonts].some(font => font.family.includes('Standard') && font.status === 'loaded')");
        Assert.That((string?)await preview.EvaluateAsync(BrowserPreview.TableText), Does.StartWith("Контент вопросов, 1200"));
        await preview.ScreenshotAsync("page-pictures");

        preview.Player.ShowAnswer();
        await preview.WaitAsync($"{BrowserPreview.TableText}.startsWith('Правильный ответ')");

        // Next questions are shown in the same window, even if they are changed faster than the page is loaded
        foreach (var _ in Enumerable.Range(0, 3))
        {
            await host.User.PressAsync(Key.Down);
        }

        await host.App.WaitAsync(() => preview.Player.CanPlayMedia);
        preview.Player.ShowAnswer();
        await preview.WaitAsync("document.querySelector('.answerOption.right')?.innerText.includes('Вариант 3') === true");
        Assert.That((string?)await preview.EvaluateAsync(BrowserPreview.TableText), Does.StartWith("Дополнительно, 100"));
        preview.AssertNoErrors();
    }

    [AvaloniaTest]
    public async Task Frames_AppearOneAfterAnother()
    {
        using var host = await DialogHost.StartAsync(TestPackages.CreateSimple());
        var body = host.Questions[0].Model.Parameters[QuestionParameterNames.Question].ContentValue!;
        body.Clear();

        for (var i = 1; i <= 6; i++)
        {
            var name = $"film01_{i}.jpg";
            host.Document.Images.AddFile(TestPictures.Create(Path.Combine(TestEnvironment.CreateFolder(), name), 1280, 640, i));
            body.Add(new ContentItem { Type = ContentTypes.Image, IsRef = true, Value = name, Duration = TimeSpan.FromSeconds(5) });
        }

        using var preview = await BrowserPreview.OpenAsync(host, 1);
        const string address = "document.querySelector('#table img.inGameImg').currentSrc";
        var addresses = new List<string> { "" };

        for (var i = 0; i < 12; i++)
        {
            preview.Player.MoveTo(i % 6);
            await preview.WaitAsync($"!['', '{addresses[^1]}'].includes({address}) && {VisibleImages} === 1");
            addresses.Add((string)(await preview.EvaluateAsync(address))!);
        }

        Assert.That(addresses[1..7].Distinct().Count(), Is.EqualTo(6));
        Assert.That(addresses[7..13], Is.EqualTo(addresses[1..7]));
        preview.AssertNoErrors();
    }

    [AvaloniaTest]
    public async Task PackageHtml_IsShown_ButHasNoAccessToThePage()
    {
        using var host = await DialogHost.StartWithDemoAsync();
        using var preview = await BrowserPreview.OpenAsync(host, 30);

        await preview.WaitAsync("document.querySelector('iframe') !== null");
        await host.App.LayoutAsync(500);
        await preview.ScreenshotAsync("page-html");
        Assert.That((bool?)await preview.EvaluateAsync("document.querySelector('iframe').contentDocument === null"), Is.True, "The page is loaded from a foreign origin");
    }
}
