using Avalonia.Headless.NUnit;
using Avalonia.Input;
using NUnit.Framework;
using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Tools.Frames;
using SIQuester.Mac.Tools.Frames.Views;

namespace SIQuester.Mac.Tests;

/// <summary>
/// The whole way from real video files to a saved package: the real window, the real page and a real browser.
/// Skipped when SIQ_BROWSER does not contain a path to a Chromium-based browser.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class FrameGrabberRealTests
{
    [AvaloniaTest]
    public async Task RealVideos_BecomeQuestions()
    {
        // The second film has a black scene in the middle, where the third frame is taken
        var files = await FrameGrabberVideo.GetAsync(
            new FrameGrabberVideo.Options { Width = 640, Height = 360, Count = 500 },
            new FrameGrabberVideo.Options { Width = 640, Height = 360, Count = 500, Black = (150, 225) });

        var folder = TestEnvironment.CreateFolder();
        var films = new[] { "Рио.RIO.2011.mp4", "Олдбой (Oldboy) 2013.mp4" }.Select(name => Path.Combine(folder, name)).ToArray();

        foreach (var (file, film) in files.Zip(films))
        {
            File.Copy(file, film);
        }

        await using var browser = new BrowserFrameHost();
        using var host = await FrameGrabberHost.StartAsync();
        FrameWebView.BrowserOpener = address => browser.Show(new Uri(address));
        FrameGrabberWindow.EngineFactory = engines => engines;
        host.Window.Close();
        await host.OpenAsync();

        // There is no built-in view in tests, so the user opens a browser
        await host.DropAsync(films);
        await host.WaitAsync();
        Assert.That(host.ViewModel.Films.Select(film => film.ErrorText), Is.All.StartsWith("Встроенный просмотр не запустился"));

        host.Click(host.Find<EngineHelp>().browserButton);
        await host.App.WaitAsync(() => host.ViewModel.Films.All(film => film.State == FilmState.Ready), 60000);
        await host.WaitAsync();

        // Every picture contains the number of its frame
        foreach (var film in host.ViewModel.Films)
        {
            Assert.That(film.Frames, Has.Count.EqualTo(6));

            foreach (var frame in film.Frames)
            {
                Assert.That(FrameGrabberVideo.ReadNumber(File.ReadAllBytes(frame.Path!)), Is.EqualTo((int)Math.Round(frame.Frame!.Time.TotalSeconds * 25)));
                Assert.That(frame.Frame.Look.IsBlank, Is.False);
            }
        }

        await host.ScreenshotAsync("real-list");

        // The preview and steps by one frame
        host.Press(Key.Enter);
        await host.WaitAsync(() => host.ViewModel.Preview.HasPicture);
        await host.WaitAsync();
        var position = host.ViewModel.Preview.Position;
        host.Press(Key.Right, KeyModifiers.Alt);
        host.Press(Key.Right, KeyModifiers.Alt);
        await host.WaitAsync();
        Assert.That((host.ViewModel.Preview.Position - position).TotalSeconds, Is.EqualTo(0.08).Within(0.001));

        // It is the first frame of the question, so it is only selected
        host.Press(Key.Space);
        await host.WaitAsync();
        Assert.That((host.Film.Frames.Count, host.Film.SelectedFrame), Is.EqualTo((6, host.Film.Frames[0])));

        host.Press(Key.Right, KeyModifiers.Alt);
        await host.WaitAsync();
        host.Press(Key.Space);
        await host.WaitAsync();
        Assert.That(FrameGrabberVideo.ReadNumber(File.ReadAllBytes(host.Film.Frames[6].Path!)), Is.EqualTo((int)Math.Round((position.TotalSeconds + 0.12) * 25)), "The shown frame has been taken");
        await host.ScreenshotAsync("real-film");

        // All films are added from the list
        host.PressCommand(Key.L);
        await host.App.LayoutAsync();
        host.PressCommand(Key.Enter);
        await host.WaitAsync();

        host.Document.Save.Execute(null);
        await host.WaitAsync(() => !host.Document.IsSaving && !host.Document.Changed);

        using var saved = SIDocument.Load(File.OpenRead(host.Document.Path));
        var questions = saved.Package.Rounds[^1].Themes[0].Questions;
        Assert.That(questions.Select(question => string.Join('|', question.Right)), Is.EqualTo(new[] { "Рио|RIO", "Олдбой|Oldboy" }));
        Assert.That(questions.Select(question => question.Parameters[QuestionParameterNames.Question].ContentValue!.Count), Is.EqualTo(new[] { 7, 6 }));
        Assert.That(saved.Images.Count(), Is.EqualTo(13));
    }
}
