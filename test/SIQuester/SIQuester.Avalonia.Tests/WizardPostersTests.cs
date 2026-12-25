using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using NUnit.Framework;
using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Tools.Wizards;
using SIQuester.Mac.Tools.Wizards.Views;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Pictures shown with answers are found among other files of a folder.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class WizardPostersTests
{
    private static string Describe(params IEnumerable<string> names)
    {
        var files = names.Select(name => new MediaFile($"/{name}", ContentTypes.Image, 1, name.Split('/')[..^1])).ToList();
        files.Sort(MediaFolderScanner.Compare);
        var result = new GroupCorrections().Group(files);
        var unused = result.Unused.Count == 0 ? "" : $" unused {string.Join(", ", result.Unused)}";
        return $"{result.Mode}: {string.Join(" | ", result.Groups.Select(group => $"{group.Title} {group.Files.Count} {group.Poster}"))}{unused}";
    }

    [Test]
    public void Posters_AreFound()
    {
        var films = WizardActions.GetFilmNames(2, 3);
        const string expected = "ByName: film01 3 {0} | film02 3 {1}";
        Assert.That(Describe([.. films, "film01_poster.jpg", "film02_poster.jpg"]), Is.EqualTo(string.Format(expected, "film01_poster.jpg", "film02_poster.jpg")));
        Assert.That(Describe([.. films, "Постеры/film01.jpg", "Постеры/film2.png"]), Is.EqualTo(string.Format(expected, "Постеры/film01.jpg", "Постеры/film2.png")));
        Assert.That(Describe([.. films.Select(name => $"Кадры/{name}"), "Постеры/film01.jpg", "Постеры/film02.jpg"]), Is.EqualTo(string.Format(expected, "Постеры/film01.jpg", "Постеры/film02.jpg")));

        Assert.That(
            Describe("Рио/1.jpg", "Рио/2.jpg", "Рио/постер.jpg", "Олдбой/1.jpg", "Олдбой/2.jpg", "Олдбой/poster.png"),
            Is.EqualTo("ByFolder: Олдбой 2 Олдбой/poster.png | Рио 2 Рио/постер.jpg"));

        // One picture for a question and one for its answer
        Assert.That(Describe("Рим.jpg", "Рим (ответ).jpg", "Париж.jpg", "Париж_ответ.jpg"), Is.EqualTo("SingleFile: Париж 1 Париж_ответ.jpg | Рим 1 Рим (ответ).jpg"));
    }

    [Test]
    public void OrdinaryPictures_AreNotPosters()
    {
        // "Guess the film by its poster"
        Assert.That(Describe("Постеры/Рио.jpg", "Постеры/Олдбой.jpg", "Постеры/Маска.jpg"), Is.EqualTo("SingleFile: Маска 1  | Олдбой 1  | Рио 1 "));
        Assert.That(Describe([.. WizardActions.GetFilmNames(2, 3), "film07_poster.jpg"]), Is.EqualTo("ByName: film01 3  | film02 3  | film07_poster 1 "));
    }

    [Test]
    public void PosterName_ContainsTitle()
    {
        Assert.That(PosterFinder.GetTitle("/a/RIO_poster.jpg"), Is.EqualTo("RIO.jpg"));
        Assert.That(PosterFinder.GetTitle("/a/Олдбой (постер).png"), Is.EqualTo("Олдбой.png"));
        Assert.That(PosterFinder.GetTitle("/a/Маска.jpg"), Is.EqualTo("/a/Маска.jpg"));
    }

    [AvaloniaTest]
    public async Task FramesAndPosters_BecomePackage()
    {
        using var dialogs = new FakeWizardDialogs { ClipboardText = "1. Рио / RIO\n2. Олдбой / Oldboy\n3. Маска / The Mask\n4. Чужой / Alien" };
        using var host = await AppHost.StartAsync();
        var user = new TestUser(host);
        await user.ClickAsync("Из папки с медиа");
        var view = await host.GetPageAsync<MediaFolderWizardView>();
        var viewModel = (MediaFolderWizardViewModel)view.DataContext!;
        await host.ScreenshotAsync("posters-empty");

        await host.DropFilesAsync(view, TestPictures.CreateFolder(WizardActions.GetFilmNames(4, 6).Select(name => $"Кадры/{name}").Concat(["Постеры/film01.jpg", "Постеры/film02.jpg", "Постеры/film04.jpg"]), 160, 90));
        await host.WaitAsync(() => viewModel.HasFiles && !viewModel.IsBusy);
        await user.PressAsync(Key.V, command: true);
        await host.WaitAsync(() => viewModel.Answers.IsComplete);
        Assert.That(viewModel.Grouping.Info, Is.EqualTo("Номера вопроса и кадра — в именах файлов: 4 вопроса по 6 файлов. Постеров для ответов: 3"));
        Assert.That(viewModel.Preview.Problems.Select(problem => problem.Message), Is.EqualTo(new[] { "Нет постера: 1 вопрос (№ 3)" }));
        await host.ScreenshotAsync("posters-found");

        // A wrong poster can be excluded and returned
        await user.ClickAsync(view.GetVisualDescendants().OfType<FrameView>().First(frame => ((FrameItem)frame.DataContext!).Name == "film02.jpg"));
        await user.PressAsync(Key.Back);
        await host.LayoutAsync();
        Assert.That(viewModel.Grouping.Result.Groups.Count(group => group.Poster != null), Is.EqualTo(2));
        await user.ClickAsync("Вернуть все");
        await host.LayoutAsync();

        await user.ClickAsync("Создать пакет");
        await host.WaitAsync(() => host.Main.ActiveDocument != null, 30000);
        var path = await host.SaveAndCheckAsync();
        TestEnvironment.Export(path, "posters.siq");

        using var saved = SIDocument.Load(File.OpenRead(path));
        Assert.That(saved.Package.Rounds[0].Themes.Single().Name, Is.EqualTo("Тема 1"), "The folder with frames is not a theme");
        var questions = saved.Package.Rounds.SelectMany(round => round.Themes).SelectMany(theme => theme.Questions).ToArray();
        Assert.That(questions.Select(question => question.Parameters[QuestionParameterNames.Question].ContentValue!.Count), Is.EqualTo(new[] { 6, 6, 6, 6 }));

        Assert.That(
            questions.Select(question => question.Parameters.GetValueOrDefault(QuestionParameterNames.Answer)?.ContentValue?.Single().Value),
            Is.EqualTo(new[] { "film01.jpg", "film02.jpg", null, "film04.jpg" }));
    }
}
