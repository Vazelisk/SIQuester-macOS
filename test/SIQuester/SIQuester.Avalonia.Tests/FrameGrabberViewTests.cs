using Avalonia.Headless.NUnit;
using Avalonia.Input;
using NUnit.Framework;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Tools.Frames;
using SIQuester.Model;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Shows all states of the window. Pictures are saved when the folder for screenshots is set.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class FrameGrabberViewTests
{
    [AvaloniaTest]
    public async Task Film_IsShown_InAllThemes()
    {
        using var host = await FrameGrabberHost.StartAsync();
        PageLayout.AssertNothingIsCut(host.Window);
        await host.ScreenshotAsync("welcome");

        await host.DropAsync(FrameGrabberHost.CreateFilms("Рио.RIO.2011.BDRip.1080p.mkv", "Фонтан (2006).mp4")[0]);
        await host.WaitAsync();
        await host.ScreenshotAsync("film-light");
        PageLayout.AssertNothingIsCut(host.Window);

        host.Film.SelectedFrame = host.Film.Frames[2];
        AppSettings.Default.Theme = ThemeOption.Dark;
        await host.ScreenshotAsync("film-dark");
        AppSettings.Default.Theme = ThemeOption.DarkGray;
        await host.ScreenshotAsync("film-gray");
        AppSettings.Default.Theme = ThemeOption.Light;

        (host.Window.Width, host.Window.Height) = (host.Window.MinWidth, host.Window.MinHeight);
        await host.ScreenshotAsync("film-small");
        PageLayout.AssertNothingIsCut(host.Window);
    }

    [AvaloniaTest]
    public async Task List_IsShown()
    {
        using var host = await FrameGrabberHost.StartAsync();
        host.Engine.KnowsMkv = false;

        await host.DropAsync(FrameGrabberHost.CreateFilms(
            "Рио.RIO.2011.BDRip.1080p.mp4", "Фонтан (2006).mp4", "Человек из стали - Man of Steel (2013).mp4", "Harry.Potter.and.the.Prisoner.of.Azkaban.2004.mkv", "broken.mp4", "Самолёты.mp4", "Олдбой (Oldboy) 2013.mp4"));

        await host.WaitAsync();
        Assert.That(host.ViewModel.IsList, Is.True);
        await host.ScreenshotAsync("list-light");
        PageLayout.AssertNothingIsCut(host.Window);

        AppSettings.Default.Theme = ThemeOption.Dark;
        await host.ScreenshotAsync("list-dark");
        AppSettings.Default.Theme = ThemeOption.Light;

        host.Press(Key.Space);
        await host.ScreenshotAsync("list-enlarged");
        host.Press(Key.Escape);

        (host.Window.Width, host.Window.Height) = (host.Window.MinWidth, host.Window.MinHeight);
        await host.ScreenshotAsync("list-small");
        PageLayout.AssertNothingIsCut(host.Window);
    }

    /// <summary>
    /// English texts have another length.
    /// </summary>
    [AvaloniaTest]
    [SetUICulture("en-US")]
    public async Task English_IsShown()
    {
        using var host = await FrameGrabberHost.StartAsync(width: 820, height: 560);
        host.Engine.KnowsMkv = false;
        PageLayout.AssertNothingIsCut(host.Window);

        await host.DropAsync(FrameGrabberHost.CreateFilms("The.Fountain.2006.mp4", "Man.of.Steel.2013.mp4", "Oldboy.2013.mkv"));
        await host.WaitAsync();
        await host.ScreenshotAsync("english-list");
        PageLayout.AssertNothingIsCut(host.Window);

        host.Press(Key.Enter);
        await host.WaitAsync();
        host.Press(Key.D2);
        await host.WaitAsync();
        await host.ScreenshotAsync("english-film");
        PageLayout.AssertNothingIsCut(host.Window);

        host.PressCommand(Key.OemCloseBrackets);
        host.PressCommand(Key.OemCloseBrackets);
        await host.WaitAsync();
        await host.ScreenshotAsync("english-unknown-format");
        PageLayout.AssertNothingIsCut(host.Window);
    }

    [AvaloniaTest]
    public async Task ManyFrames_FitIntoTheSmallestWindow()
    {
        using var host = await FrameGrabberHost.StartAsync(width: 820, height: 560);
        host.ViewModel.Options.Count = FrameLimits.MaxCount;
        await host.DropAsync(FrameGrabberHost.CreateFilms("Рио.mp4"));
        await host.WaitAsync();
        await host.ScreenshotAsync("film-many-frames");

        Assert.That(host.Film.Frames, Has.Count.EqualTo(FrameLimits.MaxCount));
        Assert.That(host.Find<Avalonia.Controls.Image>(image => image.Name == "picture").Bounds.Height, Is.GreaterThan(80), "The preview is still useful");
        PageLayout.AssertNothingIsCut(host.Window);

        // The frame selected by the keyboard is scrolled into view
        bool isVisible(FrameViewModel frame) => host.FindTile(frame) is { } tile
            && host.Window.InputHitTest(Avalonia.VisualExtensions.TranslatePoint(tile, new Avalonia.Point(20, 20), host.Window)!.Value) is Avalonia.Visual visual
            && SIQuester.Mac.Helpers.ControlExtensions.FindAncestor<SIQuester.Mac.Tools.Frames.Views.FrameTile>(visual) == tile;

        Assert.That(isVisible(host.Film.Frames[29]), Is.False);
        host.Film.SelectedFrame = host.Film.Frames[29];
        await host.App.LayoutAsync();
        Assert.That(isVisible(host.Film.Frames[29]), Is.True);
    }

    [AvaloniaTest]
    public async Task AddedFilms_AreShown()
    {
        using var host = await FrameGrabberHost.StartAsync();
        await host.DropAsync(FrameGrabberHost.CreateFilms("Рио.mp4", "Олдбой.mp4", "Самолёты.mp4"));
        await host.WaitAsync();
        host.ViewModel.Films[2].AnswersText = "";
        host.Press(Key.Enter);
        await host.WaitAsync();

        host.PressCommand(Key.Enter);
        await host.WaitAsync();
        await host.ScreenshotAsync("film-added");
        PageLayout.AssertNothingIsCut(host.Window);

        host.PressCommand(Key.L);
        await host.App.LayoutAsync();
        await host.ScreenshotAsync("list-added");
        PageLayout.AssertNothingIsCut(host.Window);
    }
}
