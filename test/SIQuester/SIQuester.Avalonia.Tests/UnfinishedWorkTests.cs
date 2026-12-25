using Avalonia.Headless.NUnit;
using Avalonia.Input;
using NUnit.Framework;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Tools.Frames;
using SIQuester.Mac.Tools.Wizards.Views;

namespace SIQuester.Mac.Tests;

/// <summary>
/// The application is closed while a wizard is filled or frames are selected but nothing is added to a package.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class UnfinishedWorkTests
{
    /// <summary>
    /// Cancels closing, then confirms it.
    /// </summary>
    private static async Task CheckClosingAsync(AppHost host, string message)
    {
        host.Answer = (_, buttons) => buttons.First(button => button.IsCancel).Result;
        host.Window.Close();
        await host.WaitAsync(() => host.Messages.Count == 1);
        await host.LayoutAsync();
        Assert.That(host.Messages[0], Does.StartWith(message));
        Assert.That(host.Window.IsVisible, Is.True);

        host.Answer = (_, buttons) => buttons.First(button => button.IsDefault).Result;
        host.Window.Close();
        await host.WaitAsync(() => !host.Window.IsVisible);
        Assert.That(host.Messages, Has.Count.EqualTo(2));
    }

    [AvaloniaTest]
    public async Task TypedAnswers_AreNotLost()
    {
        using var dialogs = new FakeWizardDialogs();
        using var host = await AppHost.StartAsync();
        var user = new TestUser(host);
        await user.ClickAsync("Из папки с медиа");
        await host.GetPageAsync<MediaFolderWizardView>();
        await user.TypeAsync("Рио / RIO\nОлдбой / Oldboy");
        await CheckClosingAsync(host, "Пакет в мастере «Пакет из папки с медиа» ещё не создан. Закрыть программу?");
    }

    [AvaloniaTest]
    public async Task EmptyWizard_DoesNotAsk()
    {
        using var dialogs = new FakeWizardDialogs();
        using var host = await AppHost.StartAsync();
        var user = new TestUser(host);
        await user.ClickAsync("Из таблицы");
        await host.GetPageAsync<TableImportView>();
        host.Window.Close();
        await host.WaitAsync(() => !host.Window.IsVisible);
        Assert.That(host.Messages, Is.Empty);
    }

    [AvaloniaTest]
    public async Task SelectedFrames_AreNotLost()
    {
        using var host = await FrameGrabberHost.StartAsync();
        await host.DropAsync(FrameGrabberHost.CreateFilms("Рио.mkv", "Олдбой.mkv"));
        await host.WaitAsync();
        Assert.That(FrameGrabber.UnusedFilmCount, Is.EqualTo(2));
        await CheckClosingAsync(host.App, "В окне «Кадры из видео» есть кадры, которые не добавлены в пакет: 2 фильма.");
    }
}
