using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using NUnit.Framework;
using SIPackages.Core;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Tools.Wizards;
using SIQuester.Mac.Tools.Wizards.Views;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Folders and files as they are in real life: spare pictures nearby, forgotten frames, wrong documents, names of torrents.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class WizardFilesTests
{
    private static MediaFile[] CreateFiles(params IEnumerable<string> names)
    {
        var files = names.Select(name => new MediaFile($"/{name}", ContentTypes.Image, 1, name.Split('/')[..^1])).ToList();
        files.Sort(MediaFolderScanner.Compare);
        return [.. files];
    }

    private static string Describe(MediaFile[] files, int expectedCount = 0)
    {
        var result = new GroupCorrections().Group(files, expectedCount: expectedCount);
        return $"{result.Mode}: {string.Join(" | ", result.Groups.Select(group => $"{group.Title} {group.Files.Count}"))}";
    }

    [Test]
    public void OneMoreFolder_DoesNotBreakDetection()
    {
        var films = WizardActions.GetFilmNames(3, 6);
        Assert.That(Describe(CreateFiles([.. films, "запасные/кадр.jpg"])), Is.EqualTo("ByName: film01 6 | film02 6 | film03 6 | кадр 1"));
        Assert.That(Describe(CreateFiles([.. films, "запасные/кадр.jpg"]), 3), Does.StartWith("ByName: film01 6 | film02 6 | film03 6"));
        Assert.That(Describe(CreateFiles(films.Select(name => $"Кадры/{name}").Append("Разное/фон.jpg"))), Does.StartWith("ByName: film01 6 | film02 6 | film03 6"));

        // Folders of questions are still found
        var folders = new[] { "Рио", "Олдбой", "Маска" }.SelectMany(film => Enumerable.Range(1, 6).Select(frame => $"{film}/{frame}.jpg"));
        Assert.That(Describe(CreateFiles([.. folders, "Чужой_1.jpg", "Чужой_2.jpg"])), Is.EqualTo("ByFolder: Маска 6 | Олдбой 6 | Рио 6"));
    }

    [Test]
    public void CopiesOfFinder_AreFramesOfOneQuestion()
    {
        var names = new[] { "Рио", "Олдбой", "Маска" }.SelectMany(film => Enumerable.Range(1, 4).Select(frame => frame == 1 ? $"{film}.jpg" : $"{film} {frame}.jpg"));
        var result = new GroupCorrections().Group(CreateFiles(names));
        Assert.That(result.Mode, Is.EqualTo(GroupingMode.ByName));
        Assert.That(result.Groups[0].Files.Select(file => file.Name), Is.EqualTo(new[] { "Маска.jpg", "Маска 2.jpg", "Маска 3.jpg", "Маска 4.jpg" }));

        // Without the first file it is unknown what other names mean
        Assert.That(FrameName.IsSequence([2, 3, 4]), Is.False);
        Assert.That(FrameName.IsSequence([null, 1, 2]), Is.False);
    }

    [TestCase("Rio.2011.BDRip.1080p", new[] { "Rio" })]
    [TestCase("Rio (2011) [BDRip 1080p]", new[] { "Rio" })]
    [TestCase("Рио _ RIO", new[] { "Рио", "RIO" })]
    [TestCase("Рио - RIO", new[] { "Рио", "RIO" })]
    [TestCase("Человек из стали (Man of Steel)", new[] { "Человек из стали", "Man of Steel" })]
    [TestCase("Группа Queen", new[] { "Группа Queen" })]
    [TestCase("Queen (группа)", new[] { "Queen (группа)" })]
    [TestCase("Человек_из_стали", new[] { "Человек из стали" })]
    [TestCase("Чемпионат мира 2018", new[] { "Чемпионат мира 2018" })]
    [TestCase("AC-DC - Back in Black", new[] { "AC-DC - Back in Black" })]
    public void Answer_IsTaken_FromName(string title, string[] expected) =>
        Assert.That(MediaPackagePlanner.GetAnswersFromNames([new MediaGroup(title, null, [], [])]).Single().Answers, Is.EqualTo(expected));

    [Test]
    public void SeparateFile_StandsNearFilesOfTheFolder()
    {
        var folder = TestPictures.CreateFolder(["кадры/film01_1.jpg", "кадры/film01_3.jpg"]);
        var separate = TestPictures.CreateFolder(["film01_2.jpg"]);
        var files = MediaFolderScanner.Scan([Path.Combine(folder, "кадры"), Path.Combine(separate, "film01_2.jpg")]).Files;
        Assert.That(files.Select(file => file.ToString()), Is.EqualTo(new[] { "film01_1.jpg", "film01_2.jpg", "film01_3.jpg" }));
    }

    private static async Task<(MediaFolderWizardViewModel ViewModel, MediaFolderWizardView View)> OpenAsync(AppHost host, TestUser user, string folder)
    {
        await user.ClickAsync("Из папки с медиа");
        var view = await host.GetPageAsync<MediaFolderWizardView>();
        var viewModel = (MediaFolderWizardViewModel)view.DataContext!;
        await host.DropFilesAsync(view, folder);
        await host.WaitAsync(() => !viewModel.IsBusy && viewModel.SourceName.Length > 0);
        await host.LayoutAsync();
        return (viewModel, view);
    }

    [AvaloniaTest]
    public async Task ForgottenFrame_IsAdded_AndCorrectionsAreKept()
    {
        using var dialogs = new FakeWizardDialogs { ClipboardText = WizardActions.GetAnswers(4) };
        using var host = await AppHost.StartAsync();
        var user = new TestUser(host);
        var (viewModel, view) = await OpenAsync(host, user, TestPictures.CreateFolder(WizardActions.GetFilmNames(4, 6).Where(name => name != "film02_3.jpg"), 64, 36));
        await user.PressAsync(Key.V, command: true);

        // The user excludes a picture and drops the forgotten one
        await user.ClickAsync(view.GetVisualDescendants().OfType<FrameView>().First(frame => ((FrameItem)frame.DataContext!).Name == "film01_6.jpg"));
        await user.PressAsync(Key.Back);
        await host.DropFilesAsync(view, TestPictures.Create(Path.Combine(TestEnvironment.CreateFolder(), "film02_3.jpg"), 64, 36, 5));
        await host.WaitAsync(() => !viewModel.IsBusy && viewModel.Draft.Media.Files.Count == 23);

        Assert.That(viewModel.Grouping.Result.Groups.Select(group => group.Files.Count), Is.EqualTo(new[] { 5, 6, 6, 6 }));
        Assert.That(viewModel.Grouping.Result.Groups[1].Files[2].Name, Is.EqualTo("film02_3.jpg"));
        Assert.That(viewModel.SourceName, Does.EndWith(" + 1 файл"));
        Assert.That(viewModel.Answers.IsComplete, Is.True);

        // A document with answers cannot be read, but nothing is lost
        var document = Path.Combine(TestEnvironment.CreateFolder(), "Ответы.docx");
        File.WriteAllText(document, "PK");
        await host.DropFilesAsync(view, document);
        Assert.That(host.Messages.Single(), Does.StartWith("Документы Word, Pages, Excel и Numbers напрямую не читаются"));

        var empty = TestEnvironment.CreateFolder();
        await host.DropFilesAsync(view, empty);
        await host.WaitAsync(() => host.Messages.Count == 2);
        Assert.That(host.Messages[1], Is.EqualTo("Здесь нет картинок, звука или видео.\n\nЗагруженные раньше файлы остались на месте."));
        Assert.That(viewModel.Draft.Media.Files, Has.Count.EqualTo(23));

        // Another folder replaces files, but the user is asked about corrections
        host.Answer = (_, buttons) => buttons.First(button => button.IsCancel).Result;
        await host.DropFilesAsync(view, TestPictures.CreateFolder(["а.jpg", "б.jpg"], 64, 36));
        await host.WaitAsync(() => host.Messages.Count == 3);
        Assert.That(host.Messages[2], Does.StartWith("Загрузить другие файлы?"));
        Assert.That(viewModel.Draft.Media.Files, Has.Count.EqualTo(23));
    }

    /// <summary>
    /// The author keeps answers in Word and selects this document with the button. Its bytes looked like hundreds of answers.
    /// </summary>
    [AvaloniaTest]
    [TestCase("Ответы.docx", "Документы Word, Pages, Excel и Numbers напрямую не читаются", "Файлы Numbers, Excel и Word напрямую не читаются")]
    [TestCase("кадр.jpg", "«кадр.jpg» — не текст и не таблица", "«кадр.jpg» — не текст и не таблица")]
    public async Task SelectedDocument_IsNotReadAsText(string name, string answersMessage, string tableMessage)
    {
        using var dialogs = new FakeWizardDialogs { Files = [TestImages.Save(name, TestImages.Create(64, 36, SkiaSharp.SKEncodedImageFormat.Jpeg))] };
        using var host = await AppHost.StartAsync();
        var user = new TestUser(host);
        var (viewModel, _) = await OpenAsync(host, user, TestPictures.CreateFolder(WizardActions.GetFilmNames(4, 6), 64, 36));
        viewModel.Answers.SetList("Рио");

        await user.ClickAsync("Из файла…");
        await host.WaitAsync(() => host.Messages.Count == 1);
        Assert.That(host.Messages[0], Does.StartWith(answersMessage));
        Assert.That(viewModel.Answers.Text, Is.EqualTo("Рио"), "The list which has been entered before is kept");

        var (table, _) = await host.OpenTableWizardAsync();
        await user.ClickAsync("Открыть CSV…");
        await host.WaitAsync(() => host.Messages.Count == 2);
        Assert.That(host.Messages[1], Does.StartWith(tableMessage));
        Assert.That(table.HasTable, Is.False);
    }

    [AvaloniaTest]
    public async Task Films_LeadToAnotherTool()
    {
        using var dialogs = new FakeWizardDialogs();
        using var host = await AppHost.StartAsync();
        var folder = TestEnvironment.CreateFolder();
        File.WriteAllBytes(Path.Combine(folder, "Rio.2011.mkv"), new byte[10]);
        var (viewModel, _) = await OpenAsync(host, new TestUser(host), folder);
        Assert.That(viewModel.SourceInfo, Is.EqualTo("Фильмы в таком формате в пакет не добавляются. Чтобы взять кадры из фильмов, откройте или создайте пакет и выберите «Инструменты → Кадры из видео»"));
        await host.ScreenshotAsync("wizard-films");
    }

    [AvaloniaTest]
    public async Task MissingPicture_IsDroppedOnTheTable()
    {
        using var dialogs = new FakeWizardDialogs { ClipboardText = "Ответ\tКартинка\nРио\tfilm01_1.jpg\nОлдбой\tfilm02_1.jpg\n" };
        using var host = await AppHost.StartAsync();
        var user = new TestUser(host);
        await user.ClickAsync("Из таблицы");
        await user.PressAsync(Key.V, command: true);
        var view = await host.GetPageAsync<TableImportView>();
        var viewModel = (TableImportViewModel)view.DataContext!;
        await host.WaitAsync(() => viewModel.HasTable);

        foreach (var name in new[] { "film01_1.jpg", "film02_1.jpg" })
        {
            await host.DropFilesAsync(view, TestPictures.Create(Path.Combine(TestEnvironment.CreateFolder(), name), 64, 36));
            await host.WaitAsync(() => !viewModel.IsBusy);
        }

        await host.WaitAsync(() => viewModel.Draft.Media.Files.Count == 2);
        Assert.That(viewModel.Draft.Questions.Select(question => question.Model.Right[0]), Is.EqualTo(new[] { "Рио", "Олдбой" }));
        Assert.That(viewModel.Draft.MissingFileCount, Is.Zero);

        var document = Path.Combine(TestEnvironment.CreateFolder(), "Таблица.docx");
        File.WriteAllText(document, "PK");
        await host.DropFilesAsync(view, document);
        Assert.That(host.Messages.Single(), Does.StartWith("Файлы Numbers, Excel и Word напрямую не читаются"));
        Assert.That(viewModel.Draft.Questions.Count(), Is.EqualTo(2));
    }
}
