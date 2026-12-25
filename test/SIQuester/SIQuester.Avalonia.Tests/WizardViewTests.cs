using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using NUnit.Framework;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Tools.Wizards;
using SIQuester.Mac.Tools.Wizards.Table;
using SIQuester.Mac.Tools.Wizards.Views;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Pages of the media wizard.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class WizardViewTests
{
    private static async Task LoadAsync(AppHost host, MediaFolderWizardViewModel viewModel, string folder)
    {
        await viewModel.LoadAsync([folder]);
        await host.LayoutAsync();
    }

    [AvaloniaTest]
    public async Task EmptyWizard_ExplainsWhatToDo()
    {
        using var dialogs = new FakeWizardDialogs();
        using var host = await AppHost.StartAsync();
        var (viewModel, view) = await host.OpenMediaWizardAsync();

        Assert.That(viewModel.Create.CanExecute(null), Is.False);
        Assert.That(viewModel.Target.HasOptions, Is.False);
        Assert.That(view.Get<Button>("restoreLast").IsVisible, Is.False);
        PageLayout.AssertNothingIsCut(view);
        await host.ScreenshotAsync("media-empty");
    }

    /// <summary>
    /// Two clicks are enough for the user's package: select a folder and paste answers.
    /// </summary>
    [AvaloniaTest]
    public async Task FolderAndAnswers_AreEnough()
    {
        var folder = TestPictures.CreateFolder(WizardActions.GetFilmNames(88, 6), 64, 36);
        using var dialogs = new FakeWizardDialogs { Folder = folder, ClipboardText = WizardActions.GetAnswers(88) };
        using var host = await AppHost.StartAsync();
        var (viewModel, view) = await host.OpenMediaWizardAsync();

        host.Click(view.Get<Button>("selectFolder"));
        await host.WaitAsync(() => viewModel.HasFiles && !viewModel.IsBusy);
        Assert.That(viewModel.Grouping.Info, Is.EqualTo("Номера вопроса и кадра — в именах файлов: 88 вопросов по 6 файлов"));
        Assert.That(viewModel.Answers.Info, Is.EqualTo("Нужно ответов: 88"));

        await host.LayoutAsync();
        host.Click(view.Get<Button>("pasteAnswers"));
        await host.WaitAsync(() => viewModel.Answers.IsComplete);

        Assert.That(viewModel.Preview.Summary, Does.StartWith("4 раунда · 22 темы · 88 вопросов · 528 файлов"));
        Assert.That(viewModel.Structure.ThemesPerRound, Is.EqualTo("6, 6, 5, 5"));
        Assert.That(viewModel.Structure.QuestionsPerTheme, Is.EqualTo(4));
        Assert.That(viewModel.Structure.PriceSample, Does.Contain("4-й раунд: 400, 800, 1200, 1600"));
        Assert.That(viewModel.Info.Name, Is.EqualTo(Path.GetFileName(folder)), "The package is named after the folder");
        Assert.That(viewModel.Preview.Problems, Is.Empty);
        Assert.That(viewModel.Create.CanExecute(null), Is.True);
        Assert.That(view.GetVisualDescendants().OfType<ListBoxItem>().Count(), Is.LessThan(40), "The list must be virtualized");
    }

    [AvaloniaTest]
    public async Task MissingAnswers_AreCounted()
    {
        using var dialogs = new FakeWizardDialogs();
        using var host = await AppHost.StartAsync();
        var (viewModel, _) = await host.OpenMediaWizardAsync();
        await LoadAsync(host, viewModel, TestPictures.CreateFolder([.. WizardActions.GetFilmNames(12, 2), "описание.txt"]));

        viewModel.Answers.Text = WizardActions.GetAnswers(10);
        viewModel.UpdateNow();
        Assert.That(viewModel.Answers.HasMismatch, Is.True);
        Assert.That(viewModel.Answers.Info, Is.EqualTo("10 ответов на 12 вопросов: не хватает 2"));

        Assert.That(viewModel.Preview.Problems.Select(problem => problem.Message), Is.EqualTo(new[]
        {
            "Нет ответа: 2 вопроса (№ 11, 12)",
            "Пропущено, формат не поддерживается: описание.txt",
        }));
    }

    [AvaloniaTest]
    public async Task Files_AreCorrected_WithMouseAndKeyboard()
    {
        using var dialogs = new FakeWizardDialogs();
        using var host = await AppHost.StartAsync();
        var (viewModel, view) = await host.OpenMediaWizardAsync();
        await LoadAsync(host, viewModel, TestPictures.CreateFolder(WizardActions.GetFilmNames(4, 3)));

        FrameView GetFrame(string name) => view.GetVisualDescendants().OfType<FrameView>().First(frame => ((FrameItem)frame.DataContext!).Name == name);
        string Describe(int index) => string.Join(",", viewModel.Preview.Rows.OfType<QuestionRow>().ElementAt(index).Frames.Select(frame => frame.Name[4..8]));

        host.Click(GetFrame("film02_1.jpg"));
        Assert.That(viewModel.Preview.SelectedFrame!.Name, Is.EqualTo("film02_1.jpg"));
        await host.ScreenshotAsync("media-selected");

        host.Click(view.Get<Button>("moveBack"));
        await host.LayoutAsync();
        Assert.That(Describe(0), Is.EqualTo("01_1,01_2,01_3,02_1"));
        Assert.That(viewModel.Preview.SelectedFrame!.Name, Is.EqualTo("film02_1.jpg"), "The moved file stays selected");

        host.Click(view.Get<Button>("moveForward"));
        await host.LayoutAsync();
        Assert.That(Describe(1), Is.EqualTo("02_1,02_2,02_3"));

        host.Click(view.Get<Button>("exclude"));
        await host.LayoutAsync();
        Assert.That(Describe(1), Is.EqualTo("02_2,02_3"));
        Assert.That(viewModel.Grouping.ExcludedFiles.Select(file => file.Name), Is.EqualTo(new[] { "film02_1.jpg" }));
        await host.ScreenshotAsync("media-excluded");

        // The same from the keyboard
        host.Click(GetFrame("film03_1.jpg"));
        host.Window.KeyPress(Key.Right, RawInputModifiers.None, PhysicalKey.None, null);
        Assert.That(viewModel.Preview.SelectedFrame!.Name, Is.EqualTo("film03_2.jpg"));
        host.Window.KeyPress(Key.Delete, RawInputModifiers.None, PhysicalKey.None, null);
        Assert.That(viewModel.Grouping.ExcludedFiles, Has.Count.EqualTo(2));

        viewModel.Grouping.Restore.Execute(viewModel.Grouping.ExcludedFiles[0]);
        await host.LayoutAsync();
        Assert.That(Describe(1), Is.EqualTo("02_1,02_2,02_3"));
        viewModel.Grouping.Restore.Execute(null);
        await host.WaitAsync(() => !viewModel.Grouping.HasExcludedFiles);
        Assert.That(Describe(2), Is.EqualTo("03_1,03_2,03_3"));
    }

    [AvaloniaTest]
    public async Task UnsuitableGrouping_IsExplained()
    {
        using var dialogs = new FakeWizardDialogs();
        using var host = await AppHost.StartAsync();
        var (viewModel, _) = await host.OpenMediaWizardAsync();
        await LoadAsync(host, viewModel, TestPictures.CreateFolder(WizardActions.GetFilmNames(2, 2)));

        viewModel.Grouping.Mode = nameof(GroupingMode.ByFolder);
        viewModel.UpdateNow();
        Assert.That(viewModel.HasNoQuestions, Is.True);
        Assert.That(viewModel.Create.CanExecute(null), Is.False);
        await host.ScreenshotAsync("media-no-questions");

        viewModel.Grouping.Mode = nameof(GroupingMode.FixedCount);
        viewModel.Grouping.FilesPerQuestion = 4;
        viewModel.UpdateNow();
        Assert.That(viewModel.HasNoQuestions, Is.False);
        Assert.That(viewModel.Draft.Questions.Count(), Is.EqualTo(1));
    }

    [AvaloniaTest]
    public async Task Problem_LeadsToQuestion()
    {
        using var dialogs = new FakeWizardDialogs();
        using var host = await AppHost.StartAsync();
        var (viewModel, view) = await host.OpenMediaWizardAsync();
        await LoadAsync(host, viewModel, TestPictures.CreateFolder(WizardActions.GetFilmNames(40, 2), 80, 45));
        viewModel.Answers.Text = WizardActions.GetAnswers(39);
        viewModel.UpdateNow();
        await host.LayoutAsync();

        host.Click(view.FindDescendant<Button>(button => button.Classes.Contains("problem"))!);
        await host.LayoutAsync();

        var row = (QuestionRow)view.Get<ListBox>("rows").SelectedItem!;
        Assert.That(row.Title, Is.EqualTo("№ 40"));
        Assert.That(view.GetVisualDescendants().OfType<ListBoxItem>().Select(item => item.DataContext), Has.Some.SameAs(row), "The question must be scrolled into view");
    }

    [AvaloniaTest]
    public async Task AnswerTable_ShowsColumns()
    {
        using var dialogs = new FakeWizardDialogs();
        using var host = await AppHost.StartAsync();
        var (viewModel, view) = await host.OpenMediaWizardAsync();
        await LoadAsync(host, viewModel, TestPictures.CreateFolder(WizardActions.GetFilmNames(3, 2)));

        dialogs.ClipboardText = "Название\tEnglish title\tТема\tГод\nМаска\tThe Mask\tКомедии\t1994\nПолицейская академия\tPolice Academy\tКомедии\t1984\nОлдбой\tOldboy\tДрамы\t2013\n";
        viewModel.PasteAnswers.Execute(null);
        await host.LayoutAsync();

        Assert.That(viewModel.Answers.Columns.Select(column => column.KindValue), Is.EqualTo(new[] { TableColumnKind.Answer, TableColumnKind.Answer, TableColumnKind.Theme, TableColumnKind.Ignore }));
        Assert.That(viewModel.Draft.Themes.Select(theme => theme.Model.Name), Is.EqualTo(new[] { "Комедии", "Драмы" }));
        Assert.That(view.Get<CheckBox>("useSourceThemes").IsVisible, Is.True);

        viewModel.Answers.Columns[3].Kind = nameof(TableColumnKind.Comment);
        viewModel.UpdateNow();
        Assert.That(viewModel.Draft.Questions.First().Model.Info.Comments.Text, Is.EqualTo("1994"));

        view.Get<ScrollViewer>("options").Offset = new Vector(0, 260);
        await host.ScreenshotAsync("media-columns");

        viewModel.Structure.UseSourceThemes = false;
        viewModel.UpdateNow();
        Assert.That(viewModel.Draft.Themes.Select(theme => theme.Model.Name), Is.EqualTo(new[] { "Тема 1" }));
    }

    [AvaloniaTest]
    public async Task Questions_AreAdded_ToOpenedPackage()
    {
        using var dialogs = new FakeWizardDialogs();
        using var host = await AppHost.StartAsync(TestPackages.CreateSimple(rounds: 2, themes: 2, questions: 2));
        var document = host.Document;
        var (viewModel, view) = await host.OpenMediaWizardAsync();
        await LoadAsync(host, viewModel, TestPictures.CreateFolder(WizardActions.GetFilmNames(8, 2)));
        viewModel.Answers.Text = WizardActions.GetAnswers(8);

        Assert.That(viewModel.Target.Options.Select(option => option.Title), Is.EqualTo(new[]
        {
            "Новый пакет", "Добавить раунды в «simple»", "Добавить темы в «simple», R1", "Добавить темы в «simple», R2",
        }));

        Assert.That(viewModel.Target.IsNew, Is.True, "Nothing is added to the opened package without a choice of the user");
        viewModel.Target.Selected = viewModel.Target.Options[1];
        viewModel.UpdateNow();
        Assert.That(viewModel.CreateTitle, Is.EqualTo("Добавить в пакет"));
        Assert.That(viewModel.Draft.Rounds[0].Model.Name, Is.EqualTo("3-й раунд"));
        Assert.That(viewModel.Draft.Themes.First().Model.Name, Is.EqualTo("Тема 5"));
        Assert.That(viewModel.Draft.Questions.First().Model.Price, Is.EqualTo(300));

        viewModel.Create.Execute(null);
        await host.WaitAsync(() => host.Main.ActiveDocument == document && host.Main.DocList.Count == 1);
        Assert.That(document.Package.Rounds, Has.Count.EqualTo(3));

        document.OperationsManager.Undo.Execute(null);
        Assert.That(document.Package.Rounds, Has.Count.EqualTo(2));
        Assert.That(document.Images.Files, Is.Empty);
        Assert.That(document.OperationsManager.Undo.CanExecute(null), Is.False);
    }

    [AvaloniaTest]
    public async Task ClosedDocument_IsNotOffered()
    {
        using var dialogs = new FakeWizardDialogs();
        using var host = await AppHost.StartAsync(TestPackages.CreateSimple());
        var document = host.Document;
        var (viewModel, _) = await host.OpenMediaWizardAsync();
        viewModel.Target.Selected = viewModel.Target.Options[1];

        document.Changed = false;
        await document.Close.ExecuteAsync(null);

        Assert.That(viewModel.Target.HasOptions, Is.False);
        Assert.That(viewModel.Target.IsNew, Is.True);
    }

    [AvaloniaTest]
    public async Task LastState_IsRestored()
    {
        using var dialogs = new FakeWizardDialogs();
        using var host = await AppHost.StartAsync();
        var (first, _) = await host.OpenMediaWizardAsync();
        var folder = TestPictures.CreateFolder(WizardActions.GetFilmNames(2, 2));
        await LoadAsync(host, first, folder);
        (first.Answers.Text, first.Display.QuestionText, first.Display.Seconds) = ("А\nБ", "Что это?", 7);
        await first.Close.ExecuteAsync(null);

        var (second, view) = await host.OpenMediaWizardAsync();
        Assert.That(second.CanRestoreLast, Is.True);
        await host.LayoutAsync();
        host.Click(view.Get<Button>("restoreLast"));
        await host.WaitAsync(() => second.HasFiles && !second.IsBusy);

        Assert.That((second.Answers.Text, second.Display.QuestionText, second.Display.Seconds, second.SourceName), Is.EqualTo(("А\nБ", "Что это?", 7, folder)));
        Assert.That(second.CanRestoreLast, Is.False);
        Assert.That(second.Draft.Questions.Count(), Is.EqualTo(2));
    }

    [AvaloniaTest]
    public async Task FailedCreation_KeepsWizard()
    {
        using var dialogs = new FakeWizardDialogs();
        using var host = await AppHost.StartAsync();
        var (viewModel, _) = await host.OpenMediaWizardAsync();
        var folder = TestPictures.CreateFolder(WizardActions.GetFilmNames(2, 1));
        await LoadAsync(host, viewModel, folder);
        viewModel.Answers.Text = "А\nБ";
        File.Delete(Path.Combine(folder, "film02_1.jpg"));

        viewModel.Create.Execute(null);
        await host.WaitAsync(() => host.Messages.Count > 0);

        Assert.That(host.Messages[0], Does.Contain("film02_1.jpg: файл не найден"));
        Assert.That(host.Main.DocList.Single(), Is.SameAs(viewModel), "Entered data must not be lost");
        Assert.That(viewModel.IsBusy, Is.False);
        Assert.That(viewModel.Create.CanExecute(null), Is.True);
    }

    [AvaloniaTest]
    public async Task Creation_CanBeCancelled()
    {
        using var dialogs = new FakeWizardDialogs();
        using var host = await AppHost.StartAsync();
        var (viewModel, view) = await host.OpenMediaWizardAsync();
        await LoadAsync(host, viewModel, TestPictures.CreateFolder(WizardActions.GetFilmNames(4, 6), 6000, 3400)); // It takes time to reduce them
        viewModel.Answers.Text = WizardActions.GetAnswers(4);
        viewModel.Pictures.IsEnabled = true;
        viewModel.Pictures.MaxSize = 400;

        viewModel.Create.Execute(null);
        Assert.That(viewModel.IsBusy, Is.True);
        Assert.That(viewModel.Create.CanExecute(null), Is.False);
        Dispatcher.UIThread.RunJobs();
        Assert.That(view.Get<Button>("cancel").IsEffectivelyVisible, Is.True);
        host.Click(view.Get<Button>("cancel"));

        await host.WaitAsync(() => !viewModel.IsBusy);
        Assert.That(host.Main.DocList.Single(), Is.SameAs(viewModel));
        Assert.That(host.Messages, Is.Empty, "Cancelling is not an error");
        Assert.That(viewModel.Create.CanExecute(null), Is.True);
    }

    [AvaloniaTest]
    public async Task BackgroundMusic_IsAdded()
    {
        var music = Path.Combine(TestEnvironment.CreateFolder(), "тема.mp3");
        await File.WriteAllBytesAsync(music, new byte[1000]);
        using var dialogs = new FakeWizardDialogs { Files = [music] };
        using var host = await AppHost.StartAsync();
        var (viewModel, view) = await host.OpenMediaWizardAsync();
        await LoadAsync(host, viewModel, TestPictures.CreateFolder(WizardActions.GetFilmNames(2, 2)));
        viewModel.Answers.Text = WizardActions.GetAnswers(2);

        view.Get<Button>("selectSound").Command!.Execute(null);
        viewModel.UpdateNow();
        Assert.That(viewModel.Display.Sound?.Name, Is.EqualTo("тема.mp3"));
        Assert.That(viewModel.Draft.Media.Files, Has.Count.EqualTo(5), "The same sound is added once for all questions");

        viewModel.Create.Execute(null);
        await host.WaitAsync(() => host.Main.ActiveDocument != null);
        Assert.That(host.Document.Audio.Files.Single().Model.Name, Is.EqualTo("тема.mp3"));
    }

    [AvaloniaTest]
    public async Task EnglishInterface_FitsToo()
    {
        using var dialogs = new FakeWizardDialogs();
        using var host = await AppHost.StartAsync();
        System.Globalization.CultureInfo.CurrentUICulture = System.Globalization.CultureInfo.GetCultureInfo("en-US");
        var (viewModel, view) = await host.OpenMediaWizardAsync();
        host.Window.Width = 760;
        await LoadAsync(host, viewModel, TestPictures.CreateFolder(WizardActions.GetFilmNames(6, 3)));
        viewModel.Answers.Text = "RIO\nOldboy\nJaws";
        viewModel.Display.QuestionText = "Name the movie";
        viewModel.UpdateNow();
        await host.ScreenshotAsync("media-english");

        PageLayout.AssertNothingIsCut(view);
        Assert.That(viewModel.Answers.Info, Is.EqualTo("3 answers for 6 questions: 3 missing"));

        // Names of question types are created once: the application changes the language only after a restart
        var texts = view.GetVisualDescendants().OfType<TextBlock>()
            .Select(block => block.Text ?? "")
            .Where(text => text.Any(c => c is >= 'а' and <= 'я'))
            .Except(Services.OptionLists.QuestionTypes.Values);

        Assert.That(texts, Is.Empty, "There must be no Russian texts");
    }

    [AvaloniaTest]
    public async Task DroppedFiles_AreAccepted()
    {
        using var dialogs = new FakeWizardDialogs();
        using var host = await AppHost.StartAsync();
        var (viewModel, view) = await host.OpenMediaWizardAsync();
        var folder = TestPictures.CreateFolder(WizardActions.GetFilmNames(2, 2));
        var answers = Path.Combine(TestEnvironment.CreateFolder(), "ответы.csv");
        await File.WriteAllBytesAsync(answers, TextDecoder.Encodings["windows-1251"].GetBytes("Ответ;Комментарий\r\nМаска;1994\r\nОлдбой;\"2013;\nдрама\"\r\n"));

        await host.DropFilesAsync(view, folder, answers);

        await host.WaitAsync(() => viewModel.HasFiles && viewModel.Answers.IsComplete);
        Assert.That(viewModel.Draft.Questions.Select(question => question.Model.Right[0]), Is.EqualTo(new[] { "Маска", "Олдбой" }));
        Assert.That(viewModel.Draft.Questions.Last().Model.Info.Comments.Text, Is.EqualTo("2013;; драма"));

        // Packages are opened by the main window as usual
        await host.DropFilesAsync(view, TestPackages.CreateSimple());
        await host.WaitAsync(() => host.Main.ActiveDocument != null);
    }
}
