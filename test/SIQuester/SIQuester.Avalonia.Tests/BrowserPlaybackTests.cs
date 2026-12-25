using Avalonia.Headless.NUnit;
using NUnit.Framework;
using SIPackages.Core;
using SIQuester.Mac.Views.Player;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Sound, video and keys on the original player page in a real browser.
/// </summary>
internal sealed class BrowserPlaybackTests
{
    [AvaloniaTest]
    public async Task Page_PlaysVideo_AndReportsItsLength()
    {
        using var host = await DialogHost.StartWithDemoAsync();
        using var preview = await BrowserPreview.OpenAsync(host, 17);
        var player = preview.Player;

        await host.App.WaitAsync(() => player.Remaining != null);
        Assert.That(player.Remaining!.Value.TotalSeconds, Is.EqualTo(10).Within(1));

        player.TogglePlay();
        await preview.WaitAsync("document.querySelector('video').currentTime > 0.3");
        player.TogglePlay();
        await preview.WaitAsync("document.querySelector('video').paused");
        preview.AssertNoErrors();
    }

    [AvaloniaTest]
    public async Task Sound_GoesOn_WhilePlayersPressTheButton()
    {
        using var host = await DialogHost.StartWithDemoAsync();

        // The file is longer than its time in the question
        host.Questions[15].Model.GetContent().First(item => item.Type == ContentTypes.Audio).Duration = TimeSpan.FromSeconds(1);
        using var preview = await BrowserPreview.OpenAsync(host, 16);
        var player = preview.Player;

        await preview.EvaluateAsync("""
            window.reports = [];
            const send = window.fetch;
            window.fetch = (address, options) => {
                if (options?.body) { window.reports.push(JSON.parse(options.body).type); }
                return send(address, options);
            };
            """);

        const string isEnded = "window.reports.includes('mediaEnded')";

        player.Start();
        await host.App.WaitAsync(() => player.Step!.Kind == PlayStepKind.Answering);
        Assert.That((bool?)await preview.EvaluateAsync(isEnded), Is.False);
        await preview.WaitAsync(isEnded);
        Assert.That(player.Step!.Kind, Is.EqualTo(PlayStepKind.Answering), "The sound has ended before the answer");

        // A pause stops the sound. Then it goes on together with the frame around the board
        player.Start();
        await host.App.WaitAsync(() => player.Step!.Kind == PlayStepKind.Answering);
        await preview.EvaluateAsync("window.reports = []");
        player.TogglePlay();
        await host.App.LayoutAsync(2500);
        Assert.That((bool?)await preview.EvaluateAsync(isEnded), Is.False);

        player.TogglePlay();
        await preview.WaitAsync($"{isEnded} && document.querySelector('.topBorder') !== null");
        preview.AssertNoErrors();
    }

    [AvaloniaTest]
    public async Task Page_SendsKeys_AndNoticesTheEndOfThePreview()
    {
        using var host = await DialogHost.StartWithDemoAsync();
        using var preview = await BrowserPreview.OpenAsync(host, 13);

        // The next question is shown in the same window
        await preview.PressAsync("ArrowDown", "ArrowDown", 40);
        await host.App.WaitAsync(() => preview.Player.Question == host.Questions[13] && preview.Player.CanPlayMedia);
        preview.Player.TogglePlay();
        await preview.WaitAsync($"{BrowserPreview.TableText}.startsWith('Контент вопросов, 200')");

        await preview.PressAsync(" ", "Space", 32);
        await host.App.WaitAsync(() => preview.Player.StepIndex == 1);
        await preview.WaitAsync($"{BrowserPreview.TableText}.includes('второй фрагмент')");

        await preview.PressAsync("Escape", "Escape", 27);
        await host.App.WaitAsync(() => host.Document.Dialog == null);
        await preview.WaitAsync("document.body.innerText.includes('Просмотр закрыт в SIQuester')");
    }
}
