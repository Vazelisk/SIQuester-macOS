using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using NUnit.Framework;
using SIPackages.Core;
using SIQuester.Mac.Controls;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Tools.Films;
using SIQuester.Mac.Tools.Frames;
using SIQuester.Mac.Tools.Frames.Views;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Work with one film: everything is done by the mouse and the keyboard.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class FrameGrabberFilmTests
{
    private static double[] GetSeconds(FrameGrabberHost host) => [.. host.Film.Frames.Select(frame => frame.Frame!.Time.TotalSeconds)];

    private static double GetPosition(FrameGrabberHost host) => Math.Round(host.ViewModel.Preview.Position.TotalSeconds, 2);

    private static async Task<FrameGrabberHost> OpenFilmAsync(string name = "Рио.RIO.2011.BDRip.1080p.mkv")
    {
        var host = await FrameGrabberHost.StartAsync();
        await host.DropAsync(FrameGrabberHost.CreateFilms(name));
        await host.WaitAsync();
        return host;
    }

    [AvaloniaTest]
    public async Task DroppedFilm_BecomesAQuestion_ByOneShortcut()
    {
        using var host = await OpenFilmAsync();
        var theme = host.Document.Package.Rounds[1].Themes[1];
        host.ViewModel.Target.QuestionsPerTheme = 5;

        Assert.That(host.ViewModel.IsDetail, Is.True);
        Assert.That(host.Film.Frames, Has.Count.EqualTo(6));
        Assert.That(GetSeconds(host), Is.Ordered);
        Assert.That(GetSeconds(host), Has.All.InRange(180, 5520), "Titles at the beginning and at the end are skipped");
        Assert.That(host.FindButton("addButton").Content, Is.EqualTo("Добавить вопрос"));

        host.PressCommand(Key.Enter);
        await host.WaitAsync();

        var question = theme.Questions[^1];
        Assert.That(theme.Questions, Has.Count.EqualTo(4));
        Assert.That(question.Model.Right, Is.EqualTo(new[] { "Рио", "RIO" }));
        Assert.That(question.Model.Parameters[QuestionParameterNames.Question].ContentValue!.Select(item => (item.Value, item.Duration.TotalSeconds)),
            Is.EqualTo(Enumerable.Range(1, 6).Select(index => ($"Рио_{index}.jpg", 5.0))));

        await host.WaitAsync(() => host.Document.ActiveNode == question); // The question is shown in the main window
        Assert.That(host.Find<TextBlock>(text => text.Name == "message").Text, Is.EqualTo("Добавлено: R2T2, 800"));
        Assert.That(host.Film.IsAdded, Is.True);
        Assert.That(host.ViewModel.CanAdd, Is.False, "The same film is not added twice by accident");

        host.Click(host.FindButton("undoButton"));
        Assert.That(theme.Questions, Has.Count.EqualTo(3));
        Assert.That(host.ViewModel.CanAdd, Is.True);
    }

    [AvaloniaTest]
    public async Task Keyboard_ControlsThePreview_AndFrames()
    {
        using var host = await OpenFilmAsync();
        var start = GetPosition(host);

        async Task<double> pressAsync(Key key, KeyModifiers modifiers = KeyModifiers.None)
        {
            host.Press(key, modifiers);
            await host.WaitAsync();
            return Math.Round(GetPosition(host) - start, 2);
        }

        Assert.That(await pressAsync(Key.Right), Is.EqualTo(1));
        Assert.That(await pressAsync(Key.Right, KeyModifiers.Shift), Is.EqualTo(11));
        Assert.That(await pressAsync(Key.Left), Is.EqualTo(10));
        Assert.That(await pressAsync(Key.Right, KeyModifiers.Alt), Is.EqualTo(10.04), "The next frame");
        Assert.That(await pressAsync(Key.Left, KeyModifiers.Alt), Is.EqualTo(10));
        Assert.That(await pressAsync(Key.Left, KeyModifiers.Alt), Is.EqualTo(9.96));

        // Quick presses are not lost although pictures come later
        host.Engine.Delay = TimeSpan.FromMilliseconds(60);

        for (var i = 0; i < 5; i++)
        {
            host.Press(Key.Right, KeyModifiers.Alt);
        }

        await host.WaitAsync();
        Assert.That(GetPosition(host) - start, Is.EqualTo(10.16).Within(0.001));
        host.Engine.Delay = TimeSpan.Zero;

        // The shown frame is taken
        host.Press(Key.Space);
        await host.WaitAsync();
        Assert.That(host.Film.Frames, Has.Count.EqualTo(7));
        Assert.That(GetSeconds(host)[6], Is.EqualTo(GetPosition(host)).Within(0.001));

        // A frame is selected by its number, then replaced, moved and removed
        host.Press(Key.D3);
        await host.WaitAsync();
        var third = host.Film.Frames[2];
        Assert.That(host.Film.SelectedFrame, Is.EqualTo(third));
        Assert.That(GetPosition(host), Is.EqualTo(third.Frame!.Time.TotalSeconds).Within(0.01), "The selected frame is shown");

        host.Press(Key.R);
        await host.WaitAsync();
        Assert.That(host.Film.Frames[2].Frame!.Time, Is.Not.EqualTo(third.Frame.Time));
        Assert.That(host.Film.SelectedFrame, Is.EqualTo(host.Film.Frames[2]));
        Assert.That(GetSeconds(host)[..6], Is.Ordered, "The new frame is taken from the same part of the film");

        var moved = host.Film.SelectedFrame;
        host.Press(Key.Up, KeyModifiers.Alt);
        Assert.That(host.Film.Frames[1], Is.EqualTo(moved));
        host.Press(Key.Down, KeyModifiers.Alt);
        host.Press(Key.Down, KeyModifiers.Alt);
        Assert.That(host.Film.Frames[3], Is.EqualTo(moved));

        host.Press(Key.Back);
        Assert.That(host.Film.Frames, Has.Count.EqualTo(6).And.None.EqualTo(moved));

        // Everything can be reverted
        host.PressCommand(Key.Z);
        Assert.That(host.Film.Frames[3], Is.EqualTo(moved));
        host.PressCommand(Key.Z);
        host.PressCommand(Key.Z);
        host.PressCommand(Key.Z);
        host.PressCommand(Key.Z);
        Assert.That(host.Film.Frames[2], Is.EqualTo(third));
        Assert.That(host.Film.Frames.Select(frame => frame.Number), Is.EqualTo(Enumerable.Range(1, 7)));

        // The preview frame instead of the selected one
        host.Press(Key.D1);
        await host.WaitAsync();
        host.Press(Key.Right);
        await host.WaitAsync();
        host.Press(Key.Space, KeyModifiers.Shift);
        await host.WaitAsync();
        Assert.That(host.Film.Frames, Has.Count.EqualTo(7));
        Assert.That(GetSeconds(host)[0], Is.EqualTo(GetPosition(host)).Within(0.001));
    }

    [AvaloniaTest]
    public async Task Mouse_ControlsFrames()
    {
        using var host = await OpenFilmAsync();
        var frames = host.Film.Frames.ToArray();

        await host.DragAsync(host.FindTile(frames[5]), host.FindTile(frames[0]), -30);
        Assert.That(host.Film.Frames, Is.EqualTo(new[] { frames[5], frames[0], frames[1], frames[2], frames[3], frames[4] }), "The last frame is the first one now");

        await host.DragAsync(host.FindTile(frames[5]), host.FindTile(frames[1]), 30);
        Assert.That(host.Film.Frames, Is.EqualTo(new[] { frames[0], frames[1], frames[5], frames[2], frames[3], frames[4] }));

        host.Click(host.FindButton("reverseButton"));
        Assert.That(host.Film.Frames, Is.EqualTo(new[] { frames[4], frames[3], frames[2], frames[5], frames[1], frames[0] }));

        host.Click(host.FindButton("shuffleButton"));
        Assert.That(host.Film.Frames, Is.EquivalentTo(frames).And.Not.EqualTo(new[] { frames[4], frames[3], frames[2], frames[5], frames[1], frames[0] }));

        // "Another frame" and "remove" are shown under the pointer
        var tile = host.FindTile(host.Film.Frames[2]);
        var replaced = host.Film.Frames[2];
        host.Click(tile.anotherButton);
        await host.WaitAsync();
        Assert.That(host.Film.Frames[2], Is.Not.EqualTo(replaced));
        Assert.That(host.Film.Frames.Where((_, index) => index != 2), Has.All.Matches<FrameViewModel>(frames.Contains), "Other frames are the same");

        host.Click(host.FindTile(host.Film.Frames[0]).removeButton);
        Assert.That(host.Film.Frames, Has.Count.EqualTo(5));

        // The time line
        var timeline = host.Find<FilmTimeline>();
        host.Click(timeline);
        await host.WaitAsync();
        Assert.That(GetPosition(host), Is.EqualTo(3000).Within(10), "The middle of the film");

        host.Click(host.FindButton("takeButton"));
        await host.WaitAsync();
        Assert.That(GetSeconds(host)[^1], Is.EqualTo(GetPosition(host)).Within(0.001));

        host.Click(host.FindButton("clearButton"));
        Assert.That(host.Film.Frames, Is.Empty);
        Assert.That(host.ViewModel.CanAdd, Is.False);
    }

    [AvaloniaTest]
    public async Task Storyboard_SelectsFrames_ByClicks()
    {
        using var host = await OpenFilmAsync();
        Assert.That(host.Film.Storyboard.Pictures, Has.Count.EqualTo(24));

        Border findPicture(int index) => host.Find<Border>(border => border.DataContext == host.Film.Storyboard.Pictures[index] && border.Classes.Contains("tile"));

        host.PressCommand(Key.Back);
        Assert.That(host.Film.Frames, Is.Empty);

        // The order of clicks is the order of frames
        foreach (var index in new[] { 4, 1, 7 })
        {
            host.Click(findPicture(index));
        }

        await host.WaitAsync();
        Assert.That(GetSeconds(host), Is.EqualTo(new[] { 4, 1, 7 }.Select(index => host.Film.Storyboard.Pictures[index].Frame.Time.TotalSeconds)).Within(0.001));
        Assert.That(host.Film.Storyboard.Pictures.Select(candidate => candidate.Number).Take(8), Is.EqualTo(new[] { 0, 2, 0, 0, 1, 0, 0, 3 }));
        Assert.That(host.Film.Frames[0].Frame!.Width, Is.GreaterThan(400), "The frame is taken again in the full size");

        // The second click removes the frame
        host.Click(findPicture(1));
        Assert.That(host.Film.Storyboard.Pictures.Select(candidate => candidate.Number).Take(8), Is.EqualTo(new[] { 0, 0, 0, 0, 1, 0, 0, 2 }));

        // The selected frame is replaced
        host.Press(Key.D1);
        host.Click(findPicture(0));
        await host.WaitAsync();
        Assert.That(host.Film.Storyboard.Pictures.Select(candidate => candidate.Number).Take(8), Is.EqualTo(new[] { 1, 0, 0, 0, 0, 0, 0, 2 }));

        // A double click and a slow engine do not give the same frame twice
        host.Engine.Delay = TimeSpan.FromMilliseconds(150);
        host.Click(findPicture(5), 2);
        host.Click(findPicture(5));
        await host.WaitAsync();
        Assert.That(host.Film.Storyboard.Pictures.Count(candidate => candidate.IsUsed), Is.EqualTo(2));
        Assert.That(host.Film.Frames, Has.Count.EqualTo(2));

        host.Film.SelectedFrame = null;
        host.Press(Key.Right);
        await host.WaitAsync();
        host.Press(Key.Space);
        host.Press(Key.Space);
        await host.WaitAsync();
        Assert.That(host.Film.Frames, Has.Count.EqualTo(3), "The space has been pressed twice by accident");
        host.Engine.Delay = TimeSpan.Zero;

        var times = host.Film.Storyboard.Pictures.Select(candidate => candidate.Frame.Time).ToArray();
        host.Click(host.FindButton("otherPicturesButton"));
        await host.WaitAsync();
        Assert.That(host.Film.Storyboard.Pictures.Select(candidate => candidate.Frame.Time), Is.Ordered.And.Not.EqualTo(times));
    }

    [AvaloniaTest]
    public async Task Answer_IsTyped_AndKeysWorkAfterEnter()
    {
        using var host = await OpenFilmAsync("RIO.2011.mp4");
        var field = host.Find<TextBox>(box => box.Name == "answers");
        Assert.That(field.Text, Is.EqualTo("RIO"));

        host.Click(field);
        field.SelectAll();
        host.Type("Рио / RIO / Риу");
        host.Press(Key.Space);
        Assert.That(host.Film.Frames, Has.Count.EqualTo(6), "The space is typed");

        host.Press(Key.Enter);
        host.Press(Key.Space);
        await host.WaitAsync();
        Assert.That(host.Film.Frames, Has.Count.EqualTo(7), "The space takes a frame again");
        Assert.That(host.Film.Answers, Is.EqualTo(new[] { "Рио", "RIO", "Риу" }));

        host.Click(field);
        field.SelectAll();
        host.Type("Face/Off");
        host.PressCommand(Key.Enter);
        await host.WaitAsync();
        Assert.That(host.Document.Package.Rounds[1].Themes[^1].Questions[^1].Model.Right, Is.EqualTo(new[] { "Face/Off" }), "The text which is being typed is used too");
    }

    /// <summary>
    /// The title and the year are taken from the file name: the year helps to choose one of films with the same title.
    /// </summary>
    [AvaloniaTest]
    public async Task OtherTitles_AreFound()
    {
        using var host = await OpenFilmAsync("Муха.1958.BDRip.1080p.mkv");
        await host.ScreenshotAsync("frames-find-film");
        host.Click(host.FindButton("findFilmButton"));
        FilmSearchWindow? GetWindow() => host.Window.OwnedWindows.OfType<FilmSearchWindow>().SingleOrDefault();
        await host.WaitAsync(() => GetWindow()?.DataContext is FilmSearchViewModel { Films.Count: > 0 });
        await host.App.LayoutAsync(100);
        Assert.That(((FakeFilmDirectory)FilmSearchWindow.Directory).Requests, Is.EqualTo(new[] { ("Муха", (int?)1958, "ru") }));

        ToolInput.Press(GetWindow()!, Key.Enter);
        await host.WaitAsync(() => GetWindow() == null);
        Assert.That(host.Find<TextBox>(box => box.Name == "answers").Text, Is.EqualTo("Муха (1958) / Муха / The Fly"));
        Assert.That(host.Film.Answers, Is.EqualTo(new[] { "Муха (1958)", "Муха", "The Fly" }));
    }

    [AvaloniaTest]
    public async Task FoundTitle_CanContainASemicolon()
    {
        using var host = await OpenFilmAsync("Врата Штейна.mkv");
        host.Film.SetAnswers(["Врата Штейна", "Steins;Gate"]);
        Assert.That(host.Film.AnswersText, Is.EqualTo("Врата Штейна / Steins;Gate"));
        Assert.That(host.Film.Answers, Is.EqualTo(new[] { "Врата Штейна", "Steins;Gate" }));
        Assert.That(host.Film.HasNoAnswer, Is.False);
    }

    /// <summary>
    /// The everyday work: a folder with films is added one by one with two shortcuts.
    /// </summary>
    [AvaloniaTest]
    public async Task FilmsOfAFolder_FillThemes_OneAfterAnother()
    {
        // Two themes with two questions
        using var host = await FrameGrabberHost.StartAsync(TestPackages.CreateSimple(1, 2, 2), getNode: document => document.Package.Rounds[0].Themes[0]);
        var themes = host.Document.Package.Rounds[0].Themes;
        host.ViewModel.Target.QuestionsPerTheme = 3;

        await host.DropAsync(FrameGrabberHost.CreateFilms([.. Enumerable.Range(1, 6).Select(index => $"Фильм {index}.mp4")])[0]);
        await host.WaitAsync();

        for (var i = 1; i <= 6; i++)
        {
            // The window names the theme which really gets the question, except when the theme does not exist yet
            var place = i < 3 ? themes[i - 1] : themes[^1];
            Assert.That((host.Film.FileName, host.ViewModel.Target.Selected!.Item), Is.EqualTo(($"Фильм {i}.mp4", place)));
            host.PressCommand(Key.Enter);
            await host.WaitAsync();

            if (i < 6)
            {
                host.PressCommand(Key.OemCloseBrackets);
                await host.WaitAsync(() => host.Film.FileName == $"Фильм {i + 1}.mp4");
                await host.WaitAsync();
            }
        }

        // Full themes are left, new ones are created when they are necessary
        Assert.That(themes.Select(theme => string.Join('|', theme.Questions.Skip(theme.Questions.Count - 3).Select(question => question.Right[0]))), Is.EqualTo(new[]
        {
            "R1T1Q1|R1T1Q2|Фильм 1", "R1T2Q1|R1T2Q2|Фильм 2", "Фильм 3|Фильм 4|Фильм 5", "Фильм 6"
        }));

        // The user can still put one more question to a full theme if he selects this theme himself
        FrameGrabber.Open(host.Document, themes[0]);
        Assert.That(host.ViewModel.Target.Selected!.Item, Is.EqualTo(themes[0]));
        await host.DropAsync(FrameGrabberHost.CreateFilms("Чужой.mp4"));
        await host.WaitAsync();
        Assert.That(host.ViewModel.Target.Description, Does.StartWith("Новый вопрос: R1T1, "));

        host.PressCommand(Key.Enter);
        await host.WaitAsync();
        Assert.That(themes[0].Questions, Has.Count.EqualTo(4));
        Assert.That(host.ViewModel.Target.Selected!.Item, Is.EqualTo(themes[0]), "His choice is kept");
    }

    [AvaloniaTest]
    public async Task TypedNumbers_AreUsed_WithoutLeavingTheField()
    {
        using var host = await OpenFilmAsync();
        var options = host.ViewModel.Options;
        var count = host.Find<NumberBox>(box => box.Name == "count");

        void type(NumberBox box, string text)
        {
            host.Click(box);
            box.SelectAll();
            host.Type(text);
        }

        // Buttons do not take the focus from the field
        type(count, "8");
        host.Click(host.FindButton("selectButton"));
        await host.WaitAsync();
        Assert.That((options.Count, host.Film.Frames.Count), Is.EqualTo((8, 8)));

        type(count, "4");
        host.PressCommand(Key.R);
        await host.WaitAsync();
        Assert.That((options.Count, host.Film.Frames.Count), Is.EqualTo((4, 4)));

        // Escape reverts the typed number at first, then keys control the film again
        type(count, "7");
        host.Press(Key.Escape);
        Assert.That((count.Text, options.Count, count.IsFocused), Is.EqualTo(("4", 4, true)));
        host.Press(Key.Escape);
        Assert.That((count.IsFocused, host.Window.IsVisible), Is.EqualTo((false, true)));

        type(count, "5");
        host.Press(Key.Enter);
        Assert.That((options.Count, count.IsFocused), Is.EqualTo((5, false)));
        host.Press(Key.Space);
        await host.WaitAsync();
        Assert.That(host.Film.Frames, Has.Count.EqualTo(5), "The space takes a frame");

        // The limit is typed right before adding: the theme with 3 questions has a place for the new one
        type(host.Find<NumberBox>(box => box.Name == "questionsPerTheme"), "9");
        host.PressCommand(Key.Enter);
        await host.WaitAsync();
        Assert.That(host.ViewModel.Target.QuestionsPerTheme, Is.EqualTo(9));
    }

    [AvaloniaTest]
    public async Task OptionsTypedInTheFlyout_AreKept()
    {
        using var host = await OpenFilmAsync();
        host.Click(host.FindButton("optionsButton"));
        await host.App.LayoutAsync();

        host.Window.optionsView.seconds.Focus();
        host.Window.optionsView.seconds.SelectAll();
        TopLevel.GetTopLevel(host.Window.optionsView.seconds)!.KeyTextInput("9");

        host.Click(new Avalonia.Point(200, 300)); // Closes the flyout
        await host.App.LayoutAsync();
        Assert.That((host.Window.optionsButton.Flyout!.IsOpen, host.ViewModel.Options.Seconds), Is.EqualTo((false, 9)));
    }

    [AvaloniaTest]
    public async Task LastFrame_IsNotLost_WhenTheFilmIsAddedQuickly()
    {
        using var host = await OpenFilmAsync();
        host.Press(Key.Right);
        await host.WaitAsync();

        host.Engine.Delay = TimeSpan.FromMilliseconds(300);
        host.Press(Key.Space);
        Assert.That(host.Film.Frames[^1].IsWaiting, Is.True, "The frame has not been taken yet");
        host.PressCommand(Key.Enter);
        await host.WaitAsync();

        var question = host.Document.Package.Rounds[1].Themes[^1].Questions[^1];
        Assert.That(question.Model.Parameters[QuestionParameterNames.Question].ContentValue, Has.Count.EqualTo(7));
    }

    [AvaloniaTest]
    public async Task EmptyFrames_AreNotSelected()
    {
        using var host = await FrameGrabberHost.StartAsync();

        // The middle of every part of the film is black
        host.Engine.IsBlack = time => Math.Abs(time.TotalSeconds % 890 - 625) < 5;
        await host.DropAsync(FrameGrabberHost.CreateFilms("Рио.mp4"));
        await host.WaitAsync();

        Assert.That(host.Engine.Captured.Count(item => host.Engine.IsBlack(item.Time) && item.Size == 1920), Is.GreaterThan(3), "Black frames have been met");
        Assert.That(host.Film.Frames.Select(frame => frame.Frame!.Look.IsBlank), Is.All.False);
        Assert.That(host.Film.Storyboard.Pictures.Select(candidate => candidate.Frame.Look.IsBlank), Is.All.False);
    }

    [AvaloniaTest]
    public async Task DamagedPart_DoesNotStopTheWork()
    {
        using var host = await FrameGrabberHost.StartAsync();

        // The middle of the film cannot be read, so the third and the fourth frame are absent
        host.Engine.IsDamaged = time => time.TotalSeconds is > 2300 and < 3700;
        await host.DropAsync(FrameGrabberHost.CreateFilms("Рио.mp4"));
        await host.WaitAsync();
        Assert.That(GetSeconds(host), Has.Length.EqualTo(4));

        // The preview explains the problem and goes on working
        host.ViewModel.Preview.SeekTo(TimeSpan.FromSeconds(2299));
        await host.WaitAsync();
        Assert.That(host.ViewModel.PreviewError, Is.Empty);

        host.Press(Key.Right, KeyModifiers.Shift);
        await host.WaitAsync();
        Assert.That(host.ViewModel.PreviewError, Is.EqualTo("Файл повреждён или это не видео"));

        host.Press(Key.Space);
        await host.WaitAsync();
        Assert.That(GetSeconds(host), Has.Length.EqualTo(4));
        Assert.That(host.ViewModel.Message, Is.EqualTo("Не удалось сделать кадр: Файл повреждён или это не видео"));

        host.Press(Key.Left, KeyModifiers.Shift);
        await host.WaitAsync();
        Assert.That(host.ViewModel.PreviewError, Is.Empty, "The picture is shown again");

        host.Press(Key.Space);
        await host.WaitAsync();
        Assert.That(GetSeconds(host), Has.Length.EqualTo(5));
    }

    [AvaloniaTest]
    public async Task Tool_OpenedForAQuestion_FillsIt()
    {
        using var host = await FrameGrabberHost.StartAsync(getNode: document => document.Package.Rounds[0].Themes[1].Questions[1]);
        var question = host.Document.Package.Rounds[0].Themes[1].Questions[1];
        host.ViewModel.Target.QuestionsPerTheme = 5;
        await host.DropAsync(FrameGrabberHost.CreateFilms("Рио.mp4", "Фонтан.mp4")[0]);
        await host.WaitAsync();

        Assert.That(host.FindButton("addButton").Content, Is.EqualTo("Добавить в вопрос"));
        Assert.That(host.ViewModel.Target.Description, Is.EqualTo("Кадры добавятся после старого содержимого"));

        host.Click(host.Find<CheckBox>(box => box.Name == "isReplaced"));
        Assert.That(host.ViewModel.Target.Description, Is.EqualTo("Старое содержимое вопроса будет удалено"));

        host.PressCommand(Key.Enter);
        await host.WaitAsync();
        Assert.That(question.Model.Parameters[QuestionParameterNames.Question].ContentValue!.Select(item => item.Type), Is.EqualTo(Enumerable.Repeat(ContentTypes.Image, 6)));
        Assert.That(question.Model.Right, Is.EqualTo(new[] { "R1T2Q2", "Рио" }));

        // The next film of the same folder goes to the same theme
        Assert.That(host.FindButton("nextFileButton").IsVisible, Is.True);
        host.PressCommand(Key.OemCloseBrackets);
        await host.WaitAsync(() => host.Film.FileName == "Фонтан.mp4");
        await host.WaitAsync();
        Assert.That(host.ViewModel.Target.Selected!.Item, Is.EqualTo(question.OwnerTheme));

        host.PressCommand(Key.Enter);
        await host.WaitAsync();
        Assert.That(question.OwnerTheme!.Questions[^1].Right[0], Is.EqualTo("Фонтан"));
    }
}
