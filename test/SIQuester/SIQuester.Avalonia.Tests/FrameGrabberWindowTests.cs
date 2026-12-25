using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using NUnit.Framework;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Tools.Frames;
using SIQuester.Mac.Tools.Frames.Views;
using SIQuester.Model;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Opening and closing of the window, settings and problems with files.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class FrameGrabberWindowTests
{
    [AvaloniaTest]
    public async Task MainMenu_OpensTheTool()
    {
        FrameGrabberWindow.EngineFactory = _ => new FakeFilmEngine();

        try
        {
            using var host = await AppHost.StartAsync(TestPackages.CreateSimple());
            var user = new TestUser(host);
            await user.PressAsync(Key.K, command: true, shift: true);
            Assert.That(user.Window, Is.InstanceOf<FrameGrabberWindow>());
            await user.PressAsync(Key.W, command: true);
            Assert.That(user.Window, Is.EqualTo(host.Window));
        }
        finally
        {
            FrameGrabberWindow.EngineFactory = engines => engines;
        }
    }

    [AvaloniaTest]
    public async Task Films_AreKept_WhenTheWindowIsClosed()
    {
        using var host = await FrameGrabberHost.StartAsync();
        await host.DropAsync(FrameGrabberHost.CreateFilms("Рио.mp4", "Олдбой.mp4", "Самолёты.mp4"));
        await host.WaitAsync();
        host.ViewModel.Films[1].AnswersText = "Олдбой / Oldboy";
        var frames = host.ViewModel.Films[1].Frames.ToArray();
        var viewModel = host.ViewModel;

        // The first film has been already added
        host.Press(Key.Enter);
        await host.WaitAsync();
        host.PressCommand(Key.Enter);
        await host.WaitAsync();
        Assert.That(host.Film.FileName, Is.EqualTo("Олдбой.mp4"), "The next film is shown after adding");

        host.PressCommand(Key.W);
        Assert.That(host.App.Window.OwnedWindows.OfType<FrameGrabberWindow>(), Is.Empty);
        await host.WaitAsync(() => host.Engine.Current.Values.Sum() == 0); // All videos are closed

        await host.OpenAsync();
        await host.WaitAsync();
        Assert.That(host.ViewModel, Is.EqualTo(viewModel));
        Assert.That(host.ViewModel.Films.Select(film => film.AnswersText), Is.EqualTo(new[] { "Олдбой / Oldboy", "Самолёты" }));
        Assert.That(host.ViewModel.Films[0].Frames, Is.EqualTo(frames));
        Assert.That(frames.Select(frame => File.Exists(frame.Path)), Is.All.True);

        // The second call activates the same window and selects the place
        var theme = host.Document.Package.Rounds[0].Themes[1];
        FrameGrabber.Open(host.Document, theme);
        Assert.That(host.App.Window.OwnedWindows.OfType<FrameGrabberWindow>().Count(), Is.EqualTo(1));
        Assert.That(host.ViewModel.Target.Selected!.Item, Is.EqualTo(theme));
    }

    [AvaloniaTest]
    public async Task Window_IsClosed_DuringTheWork()
    {
        using var host = await FrameGrabberHost.StartAsync();
        host.Engine.Delay = TimeSpan.FromMilliseconds(100);
        await host.DropAsync(FrameGrabberHost.CreateFilms("Рио.mp4", "Олдбой.mp4"));
        await host.WaitAsync(() => host.ViewModel.Films.Any(film => film.Frames.Any(frame => frame.Frame != null)));

        host.Window.Close();
        await host.WaitAsync(() => host.Engine.Current.Values.Sum() == 0);
        Assert.That(host.App.Messages, Is.Empty);

        host.Engine.Delay = TimeSpan.Zero;
        await host.OpenAsync();
        await host.WaitAsync();
        Assert.That(host.ViewModel.Films.Select(film => film.Frames.Count), Is.All.EqualTo(6), "The work goes on after opening");
    }

    [AvaloniaTest]
    public async Task Window_IsOpenedAgain_BeforeTheWorkStops()
    {
        using var host = await FrameGrabberHost.StartAsync();
        host.Engine.Delay = TimeSpan.FromMilliseconds(100);
        await host.DropAsync(FrameGrabberHost.CreateFilms("Рио.mp4", "Олдбой.mp4"));
        await host.WaitAsync(() => host.ViewModel.Films.Any(film => film.IsWorking));

        // The cancelled operation has not finished yet at this moment
        host.Window.Close();
        await host.OpenAsync();
        await host.WaitAsync();
        Assert.That(host.ViewModel.Films.Select(film => (film.State, film.Frames.Count)), Is.All.EqualTo((FilmState.Ready, 6)));
        Assert.That(host.App.Messages, Is.Empty);
    }

    [AvaloniaTest]
    public async Task WrongFiles_AreExplained_InTheEmptyWindow()
    {
        using var host = await FrameGrabberHost.StartAsync();
        var path = Path.Combine(TestEnvironment.CreateFolder(), "readme.txt");
        File.WriteAllText(path, "");

        await host.DropAsync(path);
        await host.WaitAsync(() => host.ViewModel.Message.Length > 0);
        await host.App.LayoutAsync();
        Assert.That(host.Find<TextBlock>(text => text.Name == "welcomeMessage").Text, Is.EqualTo("Здесь нет видеофайлов"));

        // Pictures are posters only when there is a film
        await host.DropAsync(TestPictures.Create(Path.Combine(TestEnvironment.CreateFolder(), "poster.jpg")));
        Assert.That(host.ViewModel.HasFilms, Is.False);
        Assert.That(host.Find<TextBlock>(text => text.Name == "welcomeMessage").Text, Does.StartWith("Сначала откройте фильм"));
    }

    [AvaloniaTest]
    public async Task FullDisk_IsShown_AndOtherFilmsAreProcessed()
    {
        using var host = await FrameGrabberHost.StartAsync();
        host.Engine.GetFailure = film => film == "Рио" ? new IOException("There is not enough space on the disk") : null;
        await host.DropAsync(FrameGrabberHost.CreateFilms("Рио.mp4", "Олдбой.mp4"));
        await host.WaitAsync();

        Assert.That(host.ViewModel.Films.Select(film => film.State), Is.EqualTo(new[] { FilmState.Failed, FilmState.Ready }));
        Assert.That(host.ViewModel.Films[0].ErrorText, Is.EqualTo("There is not enough space on the disk"));

        host.Press(Key.Enter);
        await host.App.LayoutAsync();
        Assert.That(host.ViewModel.PreviewError, Is.EqualTo("There is not enough space on the disk"));

        host.Engine.GetFailure = _ => null;
        host.Click(host.FindButton("retryButton"));
        await host.WaitAsync();
        Assert.That(host.ViewModel.PreviewError, Is.Empty);
        Assert.That(host.Film.Frames, Has.Count.EqualTo(6));
    }

    [AvaloniaTest]
    public async Task Package_IsNamedAndSaved()
    {
        using var host = await FrameGrabberHost.StartAsync();
        Assert.That(host.Window.Title, Is.EqualTo($"Кадры из видео — {host.Document.FileName}"));

        await host.DropAsync(FrameGrabberHost.CreateFilms("Рио.mp4"));
        await host.WaitAsync();
        host.PressCommand(Key.Enter);
        await host.WaitAsync();
        Assert.That(host.Document.Changed, Is.True);

        host.PressCommand(Key.S);
        await host.WaitAsync(() => !host.Document.Changed && !host.Document.IsSaving);
    }

    [AvaloniaTest]
    public async Task ClosedDocument_ClosesTheWindow()
    {
        using var host = await FrameGrabberHost.StartAsync();
        await host.DropAsync(FrameGrabberHost.CreateFilms("Рио.mp4"));
        await host.WaitAsync();

        host.App.Main.DocList.Remove(host.Document);
        await host.WaitAsync(() => !host.App.Window.OwnedWindows.OfType<FrameGrabberWindow>().Any());
    }

    [AvaloniaTest]
    public async Task ChangesOfThePackage_AreTakenIntoAccount()
    {
        using var host = await FrameGrabberHost.StartAsync(getNode: document => document.Package.Rounds[0].Themes[1]);
        host.ViewModel.Target.QuestionsPerTheme = 5;
        await host.DropAsync(FrameGrabberHost.CreateFilms("Рио.mp4"));
        await host.WaitAsync();
        var target = host.ViewModel.Target;

        // The theme is renamed and removed in the main window
        var theme = host.Document.Package.Rounds[0].Themes[1];
        theme.Model.Name = "Боевики";
        Assert.That(target.Selected!.Title, Is.EqualTo("В тему «Боевики», R1"));

        theme.Remove!.Execute(null);
        Assert.That(target.Options.Select(option => option.Item), Has.None.EqualTo(theme));
        Assert.That(target.Selected!.Item, Is.EqualTo(host.Document.Package.Rounds[1].Themes[1]));

        host.PressCommand(Key.Enter);
        await host.WaitAsync();
        Assert.That(host.Document.Package.Rounds[1].Themes[1].Questions, Has.Count.EqualTo(4));

        // "Undo" of the tool must not revert changes of the main window
        Assert.That(host.ViewModel.LastOperation.CanUndo, Is.True);
        host.Document.Package.Rounds[0].Model.Name = "Разминка";
        Assert.That(host.ViewModel.LastOperation.CanUndo, Is.False);
    }

    /// <summary>
    /// The place depends on what the user does: nothing has to be selected in usual cases.
    /// </summary>
    [AvaloniaTest]
    public async Task Place_IsSelectedAutomatically()
    {
        using var host = await FrameGrabberHost.StartAsync(TestPackages.CreateSimple(2, 3, 4));
        var rounds = host.Document.Package.Rounds;
        (FrameTargetKind, object?) getPlace() => (host.ViewModel.Target.Selected!.Kind, host.ViewModel.Target.Selected.Item);

        // An ordinary question is active in the main window, and the tool is opened from the main menu
        host.Document.ActiveNode = rounds[0].Themes[1].Questions[2];
        FrameGrabber.Open(host.Document);
        await host.DropAsync(FrameGrabberHost.CreateFilms("Рио.mp4"));
        await host.WaitAsync();
        Assert.That(getPlace(), Is.EqualTo((FrameTargetKind.Theme, rounds[0].Themes[1])), "One film: the question is not changed, but its theme is used");

        await host.DropAsync(FrameGrabberHost.CreateFilms("Олдбой.mp4", "Самолёты.mp4", "Чужой.mp4"));
        await host.WaitAsync();
        Assert.That(getPlace(), Is.EqualTo((FrameTargetKind.NewRounds, (object?)null)), "Many films do not go to one round only because its question is active");

        // The user has selected the theme himself
        FrameGrabber.Open(host.Document, rounds[0].Themes[1]);
        Assert.That(getPlace(), Is.EqualTo((FrameTargetKind.Theme, rounds[0].Themes[1])));
        host.Press(Key.Enter);
        await host.WaitAsync();
        Assert.That(getPlace(), Is.EqualTo((FrameTargetKind.Theme, rounds[0].Themes[1])), "The choice is kept");

        // Blank questions are filled one after another
        rounds[1].Themes[0].AddQuestion.Execute(null);
        var blank = rounds[1].Themes[0].Questions[^1];
        host.Document.ActiveNode = blank;
        FrameGrabber.Open(host.Document);
        Assert.That(getPlace(), Is.EqualTo((FrameTargetKind.Question, blank)));

        host.PressCommand(Key.L);
        Assert.That(getPlace(), Is.EqualTo((FrameTargetKind.Theme, rounds[1].Themes[0])), "All films start with the theme of the blank question");

        // Existing rounds are never replaced by default
        while (rounds.Count > 0)
        {
            rounds[0].Remove!.Execute(null);
        }

        Assert.That(getPlace(), Is.EqualTo((FrameTargetKind.NewRounds, (object?)null)));
    }

    /// <summary>
    /// A real package with 88 questions which have been made by hand.
    /// </summary>
    [AvaloniaTest]
    public async Task RealPackage_GetsQuestionsLikeItsOwn()
    {
        var sample = Path.Combine(TestEnvironment.SampleFolder, "full.siq");

        if (!File.Exists(sample))
        {
            Assert.Ignore("The package is not available");
        }

        using var host = await FrameGrabberHost.StartAsync(TestEnvironment.CopyPackage(sample), 1100, 700);
        var rounds = host.Document.Package.Rounds;
        var (themeCount, lastPrice) = (rounds[^1].Themes.Count, rounds[^1].Themes[0].Questions[0].Model.Price);

        await host.DropAsync(FrameGrabberHost.CreateFilms("Чужой.Alien.1979.mp4"));
        await host.WaitAsync();
        Assert.That(host.ViewModel.Target.QuestionsPerTheme, Is.EqualTo(4), "As in other themes of the package");
        Assert.That(host.ViewModel.Target.Description, Is.EqualTo("Темы заполнены: вопрос попадёт в новую тему"));
        PageLayout.AssertNothingIsCut(host.Window);
        await host.ScreenshotAsync("real-package");

        // Everything except names of files is the same
        static string describe(SIPackages.Question question) => string.Join('\n', question.Parameters.SelectMany(parameter =>
            (parameter.Value.ContentValue ?? []).Select(item => $"{parameter.Key}: {item.Type}, {item.IsRef}, {item.Placement}, {item.Duration}, {item.WaitForFinish}")));

        host.PressCommand(Key.Enter);
        await host.WaitAsync();
        await host.WaitAsync(() => host.Document.ActiveNode is SIQuester.ViewModel.QuestionViewModel);
        var added = rounds[^1].Themes[^1].Questions.Single().Model;
        Assert.That((rounds[^1].Themes.Count, added.Price), Is.EqualTo((themeCount + 1, lastPrice)));
        Assert.That(describe(added), Is.EqualTo(describe(rounds[0].Themes[0].Questions[0].Model)));
        Assert.That(added.Right, Is.EqualTo(new[] { "Чужой", "Alien" }));
        await host.App.ScreenshotAsync("real-package-question", host.App.Window);

        // The next film goes to the same theme
        await host.DropAsync(FrameGrabberHost.CreateFilms("Олдбой.mp4"));
        await host.WaitAsync();
        host.ViewModel.CurrentFilm = host.ViewModel.Films[1];
        host.ViewModel.IsList = false;
        await host.WaitAsync();
        Assert.That(host.ViewModel.Target.Description, Does.StartWith("Новый вопрос: Тема 23, "));
    }

    [AvaloniaTest]
    public async Task Settings_AreRemembered()
    {
        using var host = await FrameGrabberHost.StartAsync();
        AppSettings.Default.UseImageDuration = true;
        AppSettings.Default.ImageDurationSeconds = 7;
        var options = host.ViewModel.Options;
        Assert.That(options.Seconds, Is.EqualTo(7), "The default value is taken from settings of the editor");

        (options.Count, options.Distribution, options.MaxSize, options.Quality, options.Seconds, options.SkipEnd, options.CutBars) = (4, 1, 1280, 80, 3, 10, false);
        await host.DropAsync(FrameGrabberHost.CreateFilms("Рио.mp4"));
        await host.WaitAsync();
        Assert.That(host.Film.Frames, Has.Count.EqualTo(4));

        var content = host.Film.CreateContent();
        Assert.That(content.FrameDuration, Is.EqualTo(TimeSpan.FromSeconds(3)));

        host.Window.Close();
        var saved = FrameSettings.Load();
        Assert.That((saved.Count, saved.Distribution, saved.MaxSize, saved.Quality, saved.Seconds, saved.SkipEnd, saved.CutBars), Is.EqualTo((4, FrameDistribution.Random, 1280, 80, (int?)3, 10, false)));
        await host.OpenAsync();
    }

    [Test]
    public void DamagedSettings_AreReplaced()
    {
        Directory.CreateDirectory(TestEnvironment.DataFolder);
        Services.AppEnvironment.Initialize();
        var path = Path.Combine(TestEnvironment.DataFolder, "frames.json");

        File.WriteAllText(path, "{ wrong");
        Assert.That(FrameSettings.Load(), Is.EqualTo(new FrameSettings()));

        File.WriteAllText(path, """{ "Count": 100000, "MaxSize": 1, "Quality": 0, "SkipStart": -5 }""");
        var settings = FrameSettings.Load();
        Assert.That((settings.Count, settings.MaxSize, settings.Quality, settings.SkipStart), Is.EqualTo((FrameLimits.MaxCount, FrameLimits.MinSize, FrameLimits.MinQuality, 0)));
        File.Delete(path);
    }

    [AvaloniaTest]
    public async Task UnknownFormat_OffersHelp()
    {
        using var host = await FrameGrabberHost.StartAsync();
        host.Engine.KnowsMkv = false;
        await host.DropAsync(FrameGrabberHost.CreateFilms("Рио.mkv"));
        await host.WaitAsync();

        Assert.That(host.Film.HasError, Is.True);
        Assert.That(host.ViewModel.PreviewError, Is.EqualTo("Система не открывает этот файл (MKV). Поможет бесплатная программа ffmpeg"));
        Assert.That(host.ViewModel.CanAdd, Is.False);
        PageLayout.AssertNothingIsCut(host.Window);
        await host.ScreenshotAsync("film-unknown-format");

        var help = host.Find<EngineHelp>();
        host.Click(help.copyButton);
        await host.App.LayoutAsync();
        Assert.That(await Avalonia.Input.Platform.ClipboardExtensions.TryGetTextAsync(host.Window.Clipboard!), Is.EqualTo("brew install ffmpeg"));

        // The user has installed the program
        host.Engine.KnowsMkv = true;
        host.Click(help.retryButton);
        await host.WaitAsync();
        Assert.That(host.Film.Frames, Has.Count.EqualTo(6));
        Assert.That(host.ViewModel.PreviewError, Is.Empty);
        Assert.That(host.ViewModel.Preview.HasPicture, Is.True);
    }

    [AvaloniaTest]
    public async Task Ffmpeg_IsSelectedByTheUser()
    {
        using var host = await FrameGrabberHost.StartAsync();
        var program = Path.Combine(TestEnvironment.CreateFolder(), "ffmpeg.exe");
        File.WriteAllText(program, "");
        host.Engine.KnowsMkv = false;
        await host.DropAsync(FrameGrabberHost.CreateFilms("Рио.mkv"));
        await host.WaitAsync();

        host.Engine.KnowsMkv = true;
        host.Window.FilePicker = _ => Task.FromResult<IReadOnlyList<string>>([program]);
        host.Click(host.Find<EngineHelp>().selectButton);
        await host.WaitAsync(() => host.Film.State == FilmState.Ready);
        await host.WaitAsync();
        Assert.That((host.ViewModel.Options.HasFfmpeg, host.ViewModel.Options.FfmpegText), Is.EqualTo((true, program)));
    }

    [AvaloniaTest]
    public async Task Files_AreSelectedInADialog()
    {
        using var host = await FrameGrabberHost.StartAsync();
        var files = FrameGrabberHost.CreateFilms("Рио.mp4", "Олдбой.mp4");
        host.Window.FilePicker = options => Task.FromResult<IReadOnlyList<string>>(options.AllowMultiple ? files : []);

        host.PressCommand(Key.O);
        await host.WaitAsync(() => host.ViewModel.HasFilms);
        await host.WaitAsync();
        Assert.That(host.ViewModel.Films.Select(film => film.Path), Is.EqualTo(files));

        // The same films are not added twice
        host.PressCommand(Key.O);
        await host.App.LayoutAsync(200);
        Assert.That(host.ViewModel.Films, Has.Count.EqualTo(2));
    }

    [AvaloniaTest]
    public async Task Options_AreShown()
    {
        using var host = await FrameGrabberHost.StartAsync();
        await host.DropAsync(FrameGrabberHost.CreateFilms("Рио.mp4", "Олдбой.mp4"));
        await host.WaitAsync();

        // Flyouts are separate windows, so they are shown inside the window for a screenshot
        var options = new FrameOptionsView { DataContext = host.ViewModel.Options };
        var window = new Window { Content = options, SizeToContent = SizeToContent.WidthAndHeight };
        window.Styles.Add(new Avalonia.Markup.Xaml.Styling.StyleInclude((Uri?)null) { Source = new Uri("avares://SIQuester/Tools/Bulk/ToolStyles.axaml") });
        window.Styles.Add(new Avalonia.Markup.Xaml.Styling.StyleInclude((Uri?)null) { Source = new Uri("avares://SIQuester/Tools/Frames/Views/FrameStyles.axaml") });
        window.Show();
        await host.App.ScreenshotAsync("options", window);
        PageLayout.AssertNothingIsCut(options);
        window.Close();

        host.Click(host.FindButton("optionsButton"));
        await host.App.LayoutAsync();
        await host.ScreenshotAsync("list-options");
        host.Press(Key.Escape);

        host.Click(host.FindButton("structureButton"));
        await host.App.LayoutAsync();
        await host.ScreenshotAsync("list-structure");
    }
}
