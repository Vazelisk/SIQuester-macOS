using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using NUnit.Framework;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Tools.Wizards;
using SIQuester.Mac.Tools.Wizards.Views;
using SIQuester.ViewModel;
using SkiaSharp;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Work with files and answers of the media wizard: dragging, correction of borders, connection of answers with questions.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class WizardInteractionTests
{
    private static async Task<(MediaFolderWizardViewModel ViewModel, MediaFolderWizardView View)> OpenAsync(AppHost host, params IEnumerable<string> names)
    {
        var (viewModel, view) = await host.OpenMediaWizardAsync();
        await viewModel.LoadAsync([TestPictures.CreateFolder(names)]);
        await host.LayoutAsync();
        return (viewModel, view);
    }

    private static FrameView GetFrame(MediaFolderWizardView view, string title) =>
        view.GetVisualDescendants().OfType<FrameView>().First(frame => frame.Classes.Contains("movable") && ((FrameItem)frame.DataContext!).File!.Title == title);

    /// <summary>
    /// "1a 1b | 2a" - files of all questions.
    /// </summary>
    private static string Describe(MediaFolderWizardViewModel viewModel) =>
        string.Join(" | ", viewModel.Preview.Rows.OfType<QuestionRow>().Select(row => string.Join(' ', row.Frames.Select(frame => frame.File!.Title))));

    [AvaloniaTest]
    public async Task Picture_IsDragged_ToAnotherQuestion()
    {
        using var dialogs = new FakeWizardDialogs();
        using var host = await AppHost.StartAsync();
        var (viewModel, view) = await OpenAsync(host, "1a.jpg", "1b.jpg", "2a.jpg", "2b.jpg", "2c.jpg", "3a.jpg");
        Assert.That(Describe(viewModel), Is.EqualTo("1a 1b | 2a 2b 2c | 3a"));

        // The right half of the picture means the place after it
        await host.DragAsync(GetFrame(view, "2c"), GetFrame(view, "3a"), 0.8, () => host.ScreenshotAsync("media-wizard-drag"));
        Assert.That(Describe(viewModel), Is.EqualTo("1a 1b | 2a 2b | 3a 2c"));
        Assert.That(viewModel.Preview.SelectedFrame!.File!.Title, Is.EqualTo("2c"));

        // The order inside a question
        await host.DragAsync(GetFrame(view, "1b"), GetFrame(view, "1a"), 0.2);
        Assert.That(Describe(viewModel), Is.EqualTo("1b 1a | 2a 2b | 3a 2c"));

        // The only picture is taken away: the question disappears
        await host.DragAsync(GetFrame(view, "1b"), GetFrame(view, "2a"), 0.2);
        await host.DragAsync(GetFrame(view, "1a"), GetFrame(view, "2a"), 0.2);
        Assert.That(Describe(viewModel), Is.EqualTo("1b 1a 2a 2b | 3a 2c"));

        // Pictures are shown in the reverse order, the place on the screen is important
        viewModel.Grouping.ReverseFrames = true;
        viewModel.UpdateNow();
        await host.LayoutAsync();
        Assert.That(Describe(viewModel), Is.EqualTo("2b 2a 1a 1b | 2c 3a"));
        await host.DragAsync(GetFrame(view, "2b"), GetFrame(view, "1b"), 0.8);
        Assert.That(Describe(viewModel), Is.EqualTo("2a 1a 1b 2b | 2c 3a"));

        host.Click(view.Get<Button>("resetMoves"));
        await host.WaitAsync(() => !viewModel.Grouping.HasMoves);
        viewModel.Grouping.ReverseFrames = false;
        viewModel.UpdateNow();
        Assert.That(Describe(viewModel), Is.EqualTo("1a 1b | 2a 2b 2c | 3a"));
    }

    /// <summary>
    /// Screenshots have no question numbers. One film has a missing frame: all next questions are shifted by one correction.
    /// </summary>
    [AvaloniaTest]
    public async Task BorderBetweenQuestions_IsCorrectedOnce()
    {
        using var dialogs = new FakeWizardDialogs { ClipboardText = WizardActions.GetAnswers(5) };
        using var host = await AppHost.StartAsync();
        var (viewModel, view) = await OpenAsync(host, Enumerable.Range(101, 19).Select(index => $"Снимок {index}.jpg"));

        host.PressCommand(Key.V);
        await host.WaitAsync(() => viewModel.Answers.IsComplete);
        Assert.That(viewModel.Grouping.Info, Is.EqualTo("Файлы идут подряд: 5 вопросов, обычно по 4 файла"));

        // The second film has three frames, so the last one belongs to the next film
        await host.LayoutAsync();
        host.Click(GetFrame(view, "Снимок 108"));
        host.Click(view.Get<Button>("moveForward"));

        Assert.That(Describe(viewModel).Replace("Снимок ", ""), Is.EqualTo("101 102 103 104 | 105 106 107 | 108 109 110 111 | 112 113 114 115 | 116 117 118 119"));
        Assert.That(viewModel.Preview.Problems.Select(problem => problem.Message), Is.EqualTo(new[] { "Вопрос 2 («Снимок 105»): 3 файла, а в остальных 4" }));
        Assert.That(viewModel.MoveForwardHint, Does.Contain("сдвинутся и все следующие вопросы"));
        await host.ScreenshotAsync("media-border");
    }

    [AvaloniaTest]
    public async Task AnswerLine_AndQuestion_AreConnected()
    {
        using var dialogs = new FakeWizardDialogs();
        using var host = await AppHost.StartAsync();
        var (viewModel, view) = await OpenAsync(host, WizardActions.GetFilmNames(40, 2));
        var answers = view.Get<TextBox>("answers");
        Assert.That(answers.IsKeyboardFocusWithin, Is.True, "The list of answers is ready for typing");

        // The question of the current line is shown while the user is typing
        host.Window.KeyTextInput("Маска");
        host.Press(Key.Enter);
        host.Window.KeyTextInput("Олдбой");
        Dispatcher.UIThread.RunJobs();
        Assert.That((viewModel.Preview.SelectedRow as QuestionRow)?.Title, Is.EqualTo("№ 2"));

        await host.WaitAsync(() => viewModel.Draft.Questions.ElementAt(1).HasAnswer);
        Assert.That(viewModel.Grouping.Result.Mode, Is.EqualTo(GroupingMode.ByName));

        // The answer of the selected question is shown too
        viewModel.Answers.SetList(WizardActions.GetAnswers(40));
        viewModel.UpdateNow();
        viewModel.Preview.ShowAnswer(35);
        await host.LayoutAsync();
        host.Click(GetFrame(view, "film34_1"));
        await host.LayoutAsync();
        Assert.That(answers.SelectedText, Is.EqualTo("Фильм номер 34 / Movie 34"));
        await host.ScreenshotAsync("media-answer-line");
    }

    /// <summary>
    /// The number of typed answers changes all the time: it must not be used to divide files.
    /// </summary>
    [AvaloniaTest]
    public async Task TypedAnswers_DoNotMixFiles()
    {
        using var dialogs = new FakeWizardDialogs();
        using var host = await AppHost.StartAsync();
        var (viewModel, _) = await OpenAsync(host, Enumerable.Range(1001, 12).Select(index => $"IMG_{index}.jpg"));

        foreach (var answer in new[] { "А", "Б", "В" })
        {
            host.Window.KeyTextInput(answer);
            host.Press(Key.Enter);
            viewModel.UpdateNow();
            Assert.That(viewModel.Draft.Questions.Count(), Is.EqualTo(12));
        }

        // A pasted list is complete
        dialogs.ClipboardText = "А\nБ\nВ\n";
        host.PressCommand(Key.A);
        host.PressCommand(Key.V);
        await host.WaitAsync(() => viewModel.Draft.Questions.Count() == 3);
        Assert.That(viewModel.Grouping.Result.FilesPerQuestion, Is.EqualTo(4));
    }

    [AvaloniaTest]
    public async Task RealNames_BecomeAnswers()
    {
        using var dialogs = new FakeWizardDialogs();
        using var host = await AppHost.StartAsync();
        var (viewModel, view) = await OpenAsync(host, "Франция.png", "Италия.png", "Южная_Корея.png");

        Assert.That(viewModel.Answers.UseNames, Is.True);
        Assert.That(viewModel.Draft.Questions.Select(question => question.Model.Right[0]), Is.EqualTo(new[] { "Италия", "Франция", "Южная Корея" }));
        Assert.That(viewModel.Preview.Problems, Is.Empty);
        await host.ScreenshotAsync("media-names");

        host.Click(view.Get<Button>("editNames"));
        await host.WaitAsync(() => viewModel.Answers.UseList);
        Assert.That(viewModel.Answers.Text, Is.EqualTo("Италия\nФранция\nЮжная Корея"));
        Assert.That(viewModel.Answers.IsComplete, Is.True);

        // Numbers are not names
        await viewModel.LoadAsync([TestPictures.CreateFolder(["кадр 01.jpg", "кадр 02.jpg", "кадр 03.jpg"])]);
        viewModel.Answers.Text = "";
        await viewModel.LoadAsync([TestPictures.CreateFolder(["film01_1.jpg", "film02_1.jpg"])]);
        Assert.That(viewModel.Answers.UseNames, Is.False);
    }

    [AvaloniaTest]
    public async Task ClosedWizard_IsRestoredCompletely()
    {
        var music = Path.Combine(TestEnvironment.CreateFolder(), "тема.mp3");
        await File.WriteAllBytesAsync(music, new byte[1000]);
        using var dialogs = new FakeWizardDialogs { Files = [music] };
        using var host = await AppHost.StartAsync();
        var (first, _) = await OpenAsync(host, WizardActions.GetFilmNames(8, 3));

        first.Answers.SetList(WizardActions.GetAnswers(8));
        first.Grouping.Move(first.Grouping.Result.Groups[1].Files[0], -1);
        first.UpdateNow();
        first.Grouping.Exclude(first.Grouping.Result.Groups[7].Files[2]);
        (first.Structure.QuestionsPerTheme, first.Structure.BasePrice, first.Structure.RoundTemplate) = (2, 50, "Тур {n}");
        first.Structure.ThemesPerRound = "3, 1";
        (first.Pictures.IsEnabled, first.Pictures.MaxSize, first.Info.Tags) = (true, 600, "Кино");
        first.SelectSound.Execute(null);
        first.UpdateNow();
        var expected = Describe(first);
        var rows = first.Preview.Rows.Select(row => row.Title).ToArray();
        await first.Close.ExecuteAsync(null);

        var (second, view) = await host.OpenMediaWizardAsync();
        host.Click(view.Get<Button>("restoreLast"));
        await host.WaitAsync(() => second.HasFiles && !second.IsBusy);

        Assert.That(Describe(second), Is.EqualTo(expected));
        Assert.That(second.Preview.Rows.Select(row => row.Title), Is.EqualTo(rows));
        Assert.That(second.Structure.ThemesPerRound, Is.EqualTo("3, 1"));
        Assert.That(second.Grouping.ExcludedFiles, Has.Count.EqualTo(1));
        Assert.That((second.Pictures.IsEnabled, second.Pictures.MaxSize, second.Info.Tags, second.Display.Sound?.Name), Is.EqualTo((true, 600, "Кино", "тема.mp3")));

        // The closed wizard must not react to changes made in the new one
        second.Structure.BasePrice = 70;
        await host.LayoutAsync();
        Assert.That(first.Draft.Questions.First().Model.Price, Is.EqualTo(50));
    }

    [AvaloniaTest]
    public async Task CopiedFolder_IsPasted()
    {
        using var dialogs = new FakeWizardDialogs { ClipboardFiles = [TestPictures.CreateFolder(WizardActions.GetFilmNames(2, 2))], ClipboardText = "Папка" };
        using var host = await AppHost.StartAsync();
        var (viewModel, _) = await host.OpenMediaWizardAsync();

        host.PressCommand(Key.V);
        await host.WaitAsync(() => viewModel.HasFiles && !viewModel.IsBusy);
        Assert.That(viewModel.Draft.Questions.Count(), Is.EqualTo(2));
        Assert.That(viewModel.Answers.Text, Is.Empty, "The name of the folder is not an answer");
    }

    [AvaloniaTest]
    public async Task CommandEnter_CreatesPackage_FromListOfAnswers()
    {
        using var dialogs = new FakeWizardDialogs();
        using var host = await AppHost.StartAsync();
        var (viewModel, _) = await OpenAsync(host, WizardActions.GetFilmNames(1, 2));

        host.Window.KeyTextInput("Маска");
        host.PressCommand(Key.Enter);
        await host.WaitAsync(() => host.Main.ActiveDocument != null);
        Assert.That(viewModel.Answers.Text, Is.EqualTo("Маска"), "No line is added");
        Assert.That(host.Document.Package.Rounds[0].Themes[0].Questions[0].Right, Is.EqualTo(new[] { "Маска" }));
    }

    /// <summary>
    /// Creates a photo which is bigger than quality control allows.
    /// </summary>
    private static void CreatePhoto(string path)
    {
        using var bitmap = new SKBitmap(1600, 1200);
        new Random(1).NextBytes(bitmap.GetPixelSpan());
        using var data = SKImage.FromBitmap(bitmap).Encode(SKEncodedImageFormat.Jpeg, 80);
        File.WriteAllBytes(path, data.ToArray());
        Assert.That(new FileInfo(path).Length, Is.GreaterThan(1024 * 1024));
    }

    [AvaloniaTest]
    public async Task BigPhotos_AreReduced_WhenQualityControlRequiresIt()
    {
        var folder = TestPictures.CreateFolder(["1.jpg", "2.jpg"]);
        CreatePhoto(Path.Combine(folder, "2.jpg"));
        using var dialogs = new FakeWizardDialogs();
        using var host = await AppHost.StartAsync();
        var (viewModel, _) = await host.OpenMediaWizardAsync();
        await viewModel.LoadAsync([folder]);
        viewModel.Answers.SetList("А\nБ");
        viewModel.UpdateNow();
        Assert.That(viewModel.Info.HasQualityControl, Is.True);
        Assert.That(viewModel.Preview.Problems.Single().Message, Does.StartWith("Больше допустимого размера 1 МБ: 1 файл: 2.jpg"));

        // One question instead of a list of errors after the work is done
        host.Answer = (_, buttons) => buttons.First(button => button.IsCancel).Result;
        viewModel.Create.Execute(null);
        Assert.That(host.Messages.Single(), Does.StartWith("Контроль качества не пропустит большие картинки: 1 файл. Уменьшить картинки при добавлении?"));
        Assert.That(viewModel.IsBusy, Is.False);

        host.Answer = null;
        viewModel.Pictures.MaxSize = 400;
        viewModel.Create.Execute(null);
        await host.WaitAsync(() => host.Main.ActiveDocument != null);
        Assert.That(host.Messages, Has.Count.EqualTo(2));
        Assert.That(host.Document.Package.HasQualityControl, Is.True);
        Assert.That(host.Document.Images.GetLength("2.jpg"), Is.InRange(1, 1024 * 1024));
    }

    [AvaloniaTest]
    public async Task ForbiddenFormat_IsExplained_BeforeWork()
    {
        var folder = TestEnvironment.CreateFolder();
        await File.WriteAllBytesAsync(Path.Combine(folder, "Песня.wav"), new byte[100]);
        using var dialogs = new FakeWizardDialogs();
        using var host = await AppHost.StartAsync();
        var (viewModel, _) = await host.OpenMediaWizardAsync();
        await viewModel.LoadAsync([folder]);

        viewModel.Create.Execute(null);
        Assert.That(host.Messages.Single(), Does.StartWith("Контроль качества не пропустит эти файлы. Замените их или отключите контроль качества").And.Contain("Песня.wav"));
        Assert.That(viewModel.IsBusy, Is.False);

        viewModel.Info.HasQualityControl = false;
        viewModel.Create.Execute(null);
        await host.WaitAsync(() => host.Main.ActiveDocument != null);
        Assert.That(host.Messages, Has.Count.EqualTo(1));
    }

    [AvaloniaTest]
    public async Task Target_FollowsChangesOfDocument()
    {
        using var dialogs = new FakeWizardDialogs();
        using var host = await AppHost.StartAsync(TestPackages.CreateSimple(3));
        var document = host.Document;
        var (viewModel, view) = await OpenAsync(host, WizardActions.GetFilmNames(2, 1));

        viewModel.Target.Selected = viewModel.Target.Options[3];
        viewModel.UpdateNow();
        Assert.That(viewModel.CreateTitle, Is.EqualTo("Добавить в пакет"));
        Assert.That(viewModel.Preview.Rows[0].Title, Is.EqualTo("R2"), "The preview shows where themes will be added");
        Assert.That(viewModel.Draft.Questions.First().Model.Price, Is.EqualTo(200));

        // Another round is removed, then the selected one
        document.Package.Rounds.RemoveAt(0);
        Assert.That(viewModel.Target.Selected.Round?.Model.Name, Is.EqualTo("R2"));
        Assert.That(view.Get<ComboBox>("target").SelectedItem, Is.EqualTo(viewModel.Target.Selected));
        viewModel.UpdateNow();
        Assert.That(viewModel.Draft.Questions.First().Model.Price, Is.EqualTo(100));

        document.Package.Rounds.RemoveAt(0);
        Assert.That(viewModel.Target.IsNew, Is.True);
        document.Package.Rounds.Add(new RoundViewModel(new SIPackages.Round()));
        Assert.That(viewModel.Target.Options.Select(option => option.Title), Is.EqualTo(new[] { "Новый пакет", "Добавить раунды в «simple»", "Добавить темы в «simple», R3", "Добавить темы в «simple», раунд 2" }));
    }
}
