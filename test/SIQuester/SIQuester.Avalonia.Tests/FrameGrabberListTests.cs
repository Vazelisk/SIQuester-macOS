using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.Input.Platform;
using NUnit.Framework;
using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Tools.Frames;
using SIQuester.Mac.Tools.Frames.Views;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Work with many films at once.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class FrameGrabberListTests
{
    private static string[] CreateSeries(int count) => FrameGrabberHost.CreateFilms([.. Enumerable.Range(1, count).Select(index => $"Фильм {index}.mp4")]);

    private static TextBox FindAnswers(FrameGrabberHost host, FilmViewModel film) => host.Find<TextBox>(box => box.Name == "answers" && box.DataContext == film);

    [AvaloniaTest]
    public async Task Folder_BecomesAPackage_LikeTheOneOfTheAuthor()
    {
        using var host = await FrameGrabberHost.StartAsync(TestPackages.CreateSimple(0));
        var files = CreateSeries(22);
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(files[0])!, "readme.txt"), "");
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(files[0])!, "sample.mp4"), "");

        await host.DropAsync(Path.GetDirectoryName(files[0])!);
        await host.WaitAsync();

        Assert.That(host.ViewModel.IsList, Is.True);
        Assert.That(host.ViewModel.Films.Select(film => film.Answers[0]), Is.EqualTo(Enumerable.Range(1, 22).Select(index => $"Фильм {index}")), "The natural order of files, extra files are skipped");
        Assert.That(host.ViewModel.Films, Has.All.Matches<FilmViewModel>(film => film.Frames.Count == 6));
        Assert.That(host.FindButton("addButton").Content, Is.EqualTo("Добавить 22 вопроса"));
        Assert.That(host.ViewModel.Target.Description, Is.EqualTo("1 раунд · 5 тем · 22 вопроса"));

        host.ViewModel.Target.Structure.QuestionsPerTheme = 4;
        Assert.That(host.ViewModel.Target.Description, Is.EqualTo("1 раунд · 6 тем · 22 вопроса"));

        host.PressCommand(Key.Enter);
        await host.WaitAsync();

        var rounds = host.Document.Package.Rounds;
        Assert.That(rounds.Single().Themes.Select(theme => theme.Questions.Count), Is.EqualTo(new[] { 4, 4, 4, 4, 4, 2 }));
        Assert.That(rounds[0].Themes[0].Questions.Select(question => question.Model.Price), Is.EqualTo(new[] { 100, 200, 300, 400 }));
        Assert.That(host.Document.Images.Files, Has.Count.EqualTo(22 * 6));
        Assert.That(host.ViewModel.Films, Has.All.Matches<FilmViewModel>(film => film.IsAdded));
        Assert.That(host.ViewModel.Message, Is.EqualTo("Добавлено вопросов: 22"));

        host.Document.Save.Execute(null);
        await host.WaitAsync(() => !host.Document.IsSaving && !host.Document.Changed);

        using (var saved = SIDocument.Load(File.OpenRead(host.Document.Path)))
        {
            Assert.That(saved.Images.Count(), Is.EqualTo(22 * 6));
        }

        host.Click(host.FindButton("undoButton"));
        Assert.That(rounds, Is.Empty);
        Assert.That(host.FindButton("addButton").Content, Is.EqualTo("Добавить 22 вопроса"), "Films can be added again");
    }

    [AvaloniaTest]
    public async Task Films_AreLookedThrough_WithTheKeyboard()
    {
        using var host = await FrameGrabberHost.StartAsync();
        await host.DropAsync(CreateSeries(4));
        await host.WaitAsync();
        var films = host.ViewModel.Films;
        var view = host.Find<FilmListView>();

        // Frames are selected by arrows. The number of the frame is kept in the next film
        host.Press(Key.Right);
        host.Press(Key.Right);
        host.Press(Key.Down);
        await host.App.LayoutAsync();
        Assert.That(host.Film, Is.EqualTo(films[1]));
        Assert.That((films[0].SelectedFrame, films[1].SelectedFrame), Is.EqualTo(((FrameViewModel?)null, films[1].Frames[1])));

        // The big picture
        host.Press(Key.Space);
        Assert.That(view.enlarged.IsVisible, Is.True);
        Assert.That(view.enlargedText.Text, Does.StartWith("Фильм 2: кадр 2 из 6"));

        host.Press(Key.Right);
        Assert.That(view.enlargedPicture.Path, Is.EqualTo(films[1].Frames[2].Path));

        var old = films[1].Frames[2].Path;
        host.Press(Key.R);
        await host.WaitAsync();
        await host.WaitAsync(() => view.enlargedPicture.Path == films[1].Frames[2].Path);
        Assert.That(films[1].Frames[2].Path, Is.Not.EqualTo(old), "The bad frame has been replaced by one key");

        host.Press(Key.Down);
        await host.App.LayoutAsync();
        Assert.That(view.enlargedText.Text, Does.StartWith("Фильм 3: кадр 3 из 6"));

        host.Press(Key.Back);
        Assert.That(films[2].Frames, Has.Count.EqualTo(5));
        Assert.That(view.enlarged.IsVisible, Is.True, "The next frame is shown");

        host.Press(Key.Escape);
        Assert.That(view.enlarged.IsVisible, Is.False);

        // One film in detail and back
        host.Press(Key.Enter);
        await host.WaitAsync();
        Assert.That((host.ViewModel.IsDetail, host.Film), Is.EqualTo((true, films[2])));
        host.PressCommand(Key.OemCloseBrackets);
        await host.WaitAsync();
        Assert.That(host.Film, Is.EqualTo(films[3]));

        host.Press(Key.Escape);
        Assert.That(host.ViewModel.IsList, Is.True);

        await host.App.LayoutAsync();
        host.PressCommand(Key.Back);
        Assert.That(films, Has.Count.EqualTo(3));
        Assert.That(host.Film, Is.EqualTo(films[2]));
    }

    [AvaloniaTest]
    public async Task Frame_IsReplaced_ByOneClick()
    {
        using var host = await FrameGrabberHost.StartAsync();
        await host.DropAsync(CreateSeries(3));
        await host.WaitAsync();

        var frames = host.ViewModel.Films[1].Frames.ToArray();
        host.Click(host.FindTile(frames[4]).anotherButton);
        await host.WaitAsync();

        Assert.That(host.ViewModel.Films[1].Frames.Select((frame, index) => frame == frames[index]), Is.EqualTo(new[] { true, true, true, true, false, true }));

        // Frames are dragged only inside their film
        await host.DragAsync(host.FindTile(host.ViewModel.Films[1].Frames[0]), host.FindTile(host.ViewModel.Films[0].Frames[3]));
        Assert.That(host.ViewModel.Films.Select(film => film.Frames.Count), Is.All.EqualTo(6));
        Assert.That(host.ViewModel.Films[1].Frames[0], Is.EqualTo(frames[0]));

        await host.DragAsync(host.FindTile(host.ViewModel.Films[1].Frames[0]), host.FindTile(host.ViewModel.Films[1].Frames[2]), 20);
        Assert.That(host.ViewModel.Films[1].Frames.Take(3), Is.EqualTo(new[] { frames[1], frames[2], frames[0] }));
    }

    [AvaloniaTest]
    public async Task Titles_AreTyped_LikeInATable()
    {
        using var host = await FrameGrabberHost.StartAsync();
        await host.DropAsync(CreateSeries(12));
        await host.WaitAsync();
        var films = host.ViewModel.Films;

        host.Click(FindAnswers(host, films[0]));
        FindAnswers(host, films[0]).SelectAll();

        // Rows below the edge of the list are created when they are reached
        for (var i = 0; i < films.Count; i++)
        {
            host.Type($"Название {i + 1} / Title {i + 1}");
            host.Press(Key.Enter);
            await host.App.LayoutAsync();
        }

        Assert.That(films.Select(film => string.Join('|', film.Answers)), Is.EqualTo(Enumerable.Range(1, 12).Select(index => $"Название {index}|Title {index}")));
        Assert.That(host.Window.FocusManager!.GetFocusedElement(), Is.Not.InstanceOf<TextBox>(), "After the last title keys control frames");

        host.Click(FindAnswers(host, films[^1]));
        host.Press(Key.Up);
        await host.App.LayoutAsync();
        Assert.That(FindAnswers(host, films[^2]).IsFocused, Is.True);
    }

    [AvaloniaTest]
    public async Task CopiedList_SetsTitles()
    {
        using var host = await FrameGrabberHost.StartAsync();
        await host.DropAsync(FrameGrabberHost.CreateFilms("Man.of.Steel.2013.mp4", "RIO.2011.BDRip.mp4", "Самолёты.mp4"));
        await host.WaitAsync();
        var films = host.ViewModel.Films;

        // Cells of a spreadsheet in another order
        await host.Window.Clipboard!.SetTextAsync("Рио\tRIO\nСамолеты\tPlanes\nЧеловек из стали\tMan of Steel\nОлдбой\tOldboy");
        host.Click(host.FindButton("titlesButton"));
        await host.WaitAsync(() => host.ViewModel.Message.Length > 0);

        Assert.That(films.Select(film => string.Join('|', film.Answers)), Is.EqualTo(new[] { "Человек из стали|Man of Steel", "Рио|RIO", "Самолеты|Planes" }));
        Assert.That(host.ViewModel.Message, Does.StartWith("Названия найдены для 3 из 3"));

        // Names of files say nothing, but there is a line for every film
        host.ViewModel.SetTitles("Один\nДва\nТри");
        Assert.That(films.Select(film => film.Answers.Single()), Is.EqualTo(new[] { "Один", "Два", "Три" }));
        Assert.That(host.ViewModel.Message, Is.EqualTo("Названия вставлены по порядку: 3"));

        host.ViewModel.SetTitles("Один\nДва");
        Assert.That(host.ViewModel.Message, Does.StartWith("Названия найдены для 0 из 3"));
        Assert.That(films[0].Answers.Single(), Is.EqualTo("Один"), "Wrong lists do not spoil titles");
    }

    [AvaloniaTest]
    public async Task Posters_AreDropped_AndPasted()
    {
        using var host = await FrameGrabberHost.StartAsync();
        await host.DropAsync(FrameGrabberHost.CreateFilms("RIO.2011.mp4", "Самолёты.mp4", "Олдбой.mp4"));
        await host.WaitAsync();
        var films = host.ViewModel.Films;
        var folder = TestPictures.CreateFolder(["Самолеты.jpg", "rio.png", "другое.jpg", "poster.jpg"], 60, 90);

        await host.DropAsync([.. new[] { "Самолеты.jpg", "rio.png", "другое.jpg" }.Select(name => Path.Combine(folder, name))]);
        Assert.That(films.Select(film => Path.GetFileName(film.Poster)), Is.EqualTo(new[] { "rio.png", "Самолеты.jpg", null }));
        Assert.That(host.ViewModel.Message, Is.EqualTo("Постеры добавлены: 2 из 3. Не подошли: другое.jpg"));

        // One picture is dropped on the place of the poster
        var place = host.Find<PosterView>(view => view.DataContext == films[2]);
        await host.DropAsync(Avalonia.VisualExtensions.TranslatePoint(place, new Avalonia.Point(20, 30), host.Window)!.Value, Path.Combine(folder, "poster.jpg"));
        Assert.That(Path.GetFileName(films[2].Poster), Is.EqualTo("poster.jpg"));
        await host.ScreenshotAsync("list-posters");

        // A picture copied in a browser
        host.ViewModel.CurrentFilm = films[0];
        using var bitmap = new Avalonia.Media.Imaging.Bitmap(Path.Combine(folder, "poster.jpg"));
        await host.Window.Clipboard!.SetBitmapAsync(bitmap);
        host.PressCommand(Key.V);
        await host.WaitAsync(() => films[0].Poster != Path.Combine(folder, "rio.png"));
        Assert.That(File.Exists(films[0].Poster), Is.True);

        host.PressCommand(Key.Enter);
        await host.WaitAsync();
        var questions = host.Document.Package.Rounds[^1].Themes.SelectMany(theme => theme.Questions).ToArray();
        Assert.That(questions.Select(question => question.Model.Parameters[QuestionParameterNames.Answer].ContentValue!.Select(item => item.Value)), Is.EqualTo(new[]
        {
            new[] { "RIO_poster.png", "RIO" }, ["Самолёты_poster.jpg", "Самолёты"], ["Олдбой_poster.jpg", "Олдбой"]
        }));
    }

    [AvaloniaTest]
    public async Task Work_IsStopped_AndContinued()
    {
        using var host = await FrameGrabberHost.StartAsync();
        var gate = new TaskCompletionSource();
        await host.DropAsync(CreateSeries(3));
        await host.WaitAsync();
        host.Engine.Gate = gate.Task;

        await host.DropAsync(CreateSeries(5));
        await host.WaitAsync(() => host.ViewModel.Films.Any(film => film.IsWorking));
        Assert.That(host.ViewModel.Queue.ProgressText, Is.EqualTo("Выбираются кадры: фильм 4 из 8"));
        await host.ScreenshotAsync("list-progress");

        // The window answers while films are being processed
        host.Press(Key.Down);
        Assert.That(host.Film, Is.EqualTo(host.ViewModel.Films[4]));

        host.Click(host.FindButton("stopButton"));
        await host.WaitAsync(() => !host.ViewModel.Queue.IsWorking);
        Assert.That(host.ViewModel.Films.Select(film => film.State), Is.EqualTo(Enumerable.Repeat(FilmState.Ready, 3).Concat(Enumerable.Repeat(FilmState.Waiting, 5))));
        Assert.That(host.FindButton("addButton").Content, Is.EqualTo("Добавить 3 вопроса"), "Ready films can be added at once");

        gate.SetResult();
        host.Click(host.FindButton("continueButton"));
        await host.WaitAsync();
        Assert.That(host.ViewModel.Films, Has.All.Matches<FilmViewModel>(film => film.State == FilmState.Ready));
        Assert.That(host.Engine.Current.Values.Sum(), Is.LessThanOrEqualTo(2), "Only the last videos are kept opened");
    }

    /// <summary>
    /// One wrong click must not destroy the work with many films.
    /// </summary>
    [AvaloniaTest]
    public async Task OperationsWithAllFilms_AreReverted()
    {
        using var host = await FrameGrabberHost.StartAsync();
        await host.DropAsync(CreateSeries(4));
        await host.WaitAsync();
        var films = host.ViewModel.Films;

        FrameViewModel[][] getFrames() => [.. films.Select(film => film.Frames.ToArray())];
        string message() => host.Find<TextBlock>(text => text.Name == "message").Text!;

        // The user has changed something in the first film
        host.Click(host.FindTile(films[0].Frames[2]).removeButton);
        var frames = getFrames();

        // All frames are selected again, and they are really different
        host.Click(host.FindButton("selectAllButton"));
        await host.WaitAsync();
        Assert.That(films.Zip(frames, (film, old) => film.Frames.Select(frame => frame.Frame!.Time).Intersect(old.Select(frame => frame.Frame!.Time)).Count()), Is.All.Zero);
        Assert.That(films[1].Frames.Zip(films[1].Frames.Skip(1), (first, second) => Math.Round((second.Frame!.Time - first.Frame!.Time).TotalSeconds)).Distinct().Count(), Is.EqualTo(1), "Distances are still equal");

        host.Click(host.FindButton("undoButton"));
        Assert.That(getFrames(), Is.EqualTo(frames));
        Assert.That(message(), Is.EqualTo("Прежние кадры возвращены"));

        // A wrong list of titles
        host.ViewModel.SetTitles("Один\nДва\nТри\nЧетыре");
        Assert.That(films[3].AnswersText, Is.EqualTo("Четыре"));
        host.PressCommand(Key.Z);
        Assert.That(films.Select(film => film.AnswersText), Is.EqualTo(Enumerable.Range(1, 4).Select(index => $"Фильм {index}")));

        // A film has been removed by accident
        host.ViewModel.CurrentFilm = films[1];
        await host.App.LayoutAsync();
        var removed = films[1];
        host.PressCommand(Key.Back);
        Assert.That((films.Count, message()), Is.EqualTo((3, "Убран из списка: Фильм 2.mp4")));

        host.PressCommand(Key.Z);
        Assert.That((films.Count, films[1], host.Film), Is.EqualTo((4, removed, removed)));
        Assert.That(films[1].Frames.Select(frame => File.Exists(frame.Path)), Is.All.True);

        // Changes are reverted from the last one to the first one
        host.PressCommand(Key.Enter);
        await host.WaitAsync();
        var count = host.Document.Package.Rounds.Count;
        host.Click(host.FindTile(films[1].Frames[0]).removeButton);
        Assert.That(films[1].Frames, Has.Count.EqualTo(5));

        host.PressCommand(Key.Z);
        Assert.That((films[1].Frames.Count, host.Document.Package.Rounds.Count), Is.EqualTo((6, count)), "At first, the frame is returned");
        host.PressCommand(Key.Z);
        Assert.That(host.Document.Package.Rounds, Has.Count.EqualTo(count - 1), "Then questions are removed from the package");
    }

    [AvaloniaTest]
    public async Task TextPastedIntoATitle_DoesNotChangeOtherFilms()
    {
        using var host = await FrameGrabberHost.StartAsync();
        await host.DropAsync(CreateSeries(2));
        await host.WaitAsync();
        var films = host.ViewModel.Films;

        // It could be a list for two films
        await host.Window.Clipboard!.SetTextAsync("Фильм 2\tRIO\nФильм 1\tOldboy");
        host.Click(FindAnswers(host, films[0]));
        FindAnswers(host, films[0]).SelectAll();
        host.PressCommand(Key.V);
        await host.App.LayoutAsync(100);

        Assert.That(films[1].AnswersText, Is.EqualTo("Фильм 2"));
        Assert.That(films[0].AnswersText, Does.StartWith("Фильм 2"));
    }

    [AvaloniaTest]
    public async Task StoppedSelection_KeepsOldFrames()
    {
        using var host = await FrameGrabberHost.StartAsync();
        await host.DropAsync(CreateSeries(4));
        await host.WaitAsync();
        var frames = host.ViewModel.Films.Select(film => film.Frames.ToArray()).ToArray();

        host.Engine.Gate = new TaskCompletionSource().Task;
        host.ViewModel.Options.Count = 3;
        host.Click(host.FindButton("selectAllButton"));
        await host.WaitAsync(() => host.ViewModel.Films[0].IsWorking);
        Assert.That(host.ViewModel.CanAdd, Is.False);

        host.Click(host.FindButton("stopButton"));
        await host.WaitAsync(() => !host.ViewModel.Queue.IsWorking);

        // The user has changed his mind: all films can be added at once
        Assert.That(host.ViewModel.Films.Select(film => film.Frames), Is.EqualTo(frames));
        Assert.That(host.ViewModel.Queue.CanContinue, Is.False);
        Assert.That(host.FindButton("addButton").Content, Is.EqualTo("Добавить 4 вопроса"));
    }

    [AvaloniaTest]
    public async Task RemovedFilm_DoesNotStopOthers()
    {
        using var host = await FrameGrabberHost.StartAsync();
        var gate = new TaskCompletionSource();
        host.Engine.Gate = gate.Task;
        await host.DropAsync(CreateSeries(3));
        await host.WaitAsync(() => host.ViewModel.Films[0].IsWorking);

        // The film is removed while its frames are being taken
        host.PressCommand(Key.Back);
        Assert.That(host.ViewModel.Films, Has.Count.EqualTo(2));

        gate.SetResult();
        await host.WaitAsync();
        Assert.That(host.ViewModel.Films.Select(film => film.Frames.Count), Is.All.EqualTo(6));
    }

    [AvaloniaTest]
    public async Task FailedFilms_AreOpenedAgain_WithoutChangingOthers()
    {
        using var host = await FrameGrabberHost.StartAsync();
        host.Engine.KnowsMkv = false;
        await host.DropAsync(FrameGrabberHost.CreateFilms("Рио.mp4", "Олдбой.mkv"));
        await host.WaitAsync();
        var frames = host.ViewModel.Films[0].Frames.ToArray();

        host.Engine.KnowsMkv = true;
        Assert.That(host.FindButton("retryButton").Content, Is.EqualTo("Повторить для неоткрывшихся: 1"));
        host.Click(host.Find<Button>(button => button.Name == "retryButton" && button.Classes.Contains("link")));
        await host.WaitAsync();

        Assert.That(host.ViewModel.Films[1].Frames, Has.Count.EqualTo(6));
        Assert.That(host.ViewModel.Films[0].Frames, Is.EqualTo(frames));
    }

    [AvaloniaTest]
    public async Task PreparedQuestions_AreFilled()
    {
        // Answers have been taken from a list by the wizard, frames are absent
        var path = TestPackages.CreateSimple(1, 1, 3);

        using (var document = SIDocument.Load(File.Open(path, FileMode.Open, FileAccess.ReadWrite), false))
        {
            foreach (var (question, answer) in document.Package.Rounds[0].Themes[0].Questions.Zip(["Самолёты", "РИО", "Олдбой"]))
            {
                question.Right[0] = answer;
                question.Parameters[QuestionParameterNames.Question].ContentValue![0].Value = Tools.Wizards.MediaPackageOptions.DefaultMissingFilesText;
            }

            document.Save();
        }

        using var host = await FrameGrabberHost.StartAsync(path);
        await host.DropAsync(FrameGrabberHost.CreateFilms("Рио.RIO.2011.mp4", "Самолёты.mp4", "Лишний.mp4"));
        await host.WaitAsync();

        Assert.That(host.ViewModel.Target.Selected!.Kind, Is.EqualTo(FrameTargetKind.Titles), "The place is found without help of the user");
        Assert.That(host.ViewModel.Target.Description, Is.EqualTo("Найдено вопросов: 2 из 3"));

        host.PressCommand(Key.Enter);
        await host.WaitAsync();

        var questions = host.Document.Package.Rounds[0].Themes[0].Questions;
        Assert.That(questions.Select(question => question.Model.Parameters[QuestionParameterNames.Question].ContentValue!.Count(item => item.Type == ContentTypes.Image)), Is.EqualTo(new[] { 6, 6, 0 }));
        Assert.That(questions[1].Model.Right, Is.EqualTo(new[] { "РИО", "RIO" }));
        Assert.That(host.ViewModel.Films.Select(film => film.IsAdded), Is.EqualTo(new[] { true, true, false }));
    }
}
