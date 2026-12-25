using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using NUnit.Framework;
using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Tools.Wizards;
using SIQuester.Mac.Tools.Wizards.Table;
using SIQuester.Mac.Tools.Wizards.Views;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Lists of answers from different programs and their connection with files.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class WizardAnswersTests
{
    private static string[] Read(string text) => [.. AnswerList.Parse(MediaAnswersViewModel.Prepare(text)).Lines.Select(line => $"{line.Number}: {string.Join('|', line.Answers)}{(line.Round == null ? "" : $" [{line.Round}]")}")];

    private static MediaGroup[] CreateGroups(params string[] titles) => [.. titles.Select(title => new MediaGroup(title, null, [], [new MediaFile($"/{title}.jpg", ContentTypes.Image, 1)]))];

    private static string[] Match(MediaGroup[] groups, string answers, AnswerMatching expected)
    {
        var (questions, matching) = AnswerMatcher.Match(groups, AnswerList.Parse(answers).Lines);
        Assert.That(matching, Is.EqualTo(expected));
        return [.. questions.Select(question => $"{question.Group?.Title}={question.Answer?.Answers[0]}")];
    }

    [Test]
    public void Answers_AreMatched_ByTitles()
    {
        // Files are always sorted by names, the list has the order of the author
        var groups = CreateGroups("Гарри Поттер и узник Азкабана", "Олдбой", "Рио", "Самолеты");
        const string answers = "Рио / RIO\nСамолёты / Planes\nОлдбой / Oldboy\nГарри Поттер и узник Азкабана / Harry Potter";
        Assert.That(Match(groups, answers, AnswerMatching.ByTitle), Is.EqualTo(new[] { "Рио=Рио", "Самолеты=Самолёты", "Олдбой=Олдбой", "Гарри Поттер и узник Азкабана=Гарри Поттер и узник Азкабана" }));

        // Folders of torrents, a film without an answer and an answer without files
        groups = CreateGroups("Oldboy.2013.WEB-DL.1080p", "Mr. Nobody (2009)", "Rio (2011) [BDRip 1080p]", "лишнее");
        Assert.That(
            Match(groups, "Рио / RIO\nТитаник / Titanic\nГосподин Никто / Mr. Nobody\nОлдбой / Oldboy", AnswerMatching.ByTitle),
            Is.EqualTo(new[] { "Rio (2011) [BDRip 1080p]=Рио", "=Титаник", "Mr. Nobody (2009)=Господин Никто", "Oldboy.2013.WEB-DL.1080p=Олдбой", "лишнее=" }));
    }

    [Test]
    public void Answers_AreMatched_ByOrder_WhenNamesAreNotTitles()
    {
        Assert.That(Match(CreateGroups("а", "б", "в"), "Рио\nОлдбой\nМаска", AnswerMatching.ByOrder), Is.EqualTo(new[] { "а=Рио", "б=Олдбой", "в=Маска" }));

        // Numbers of files can be equal to answers by accident
        var groups = new GroupCorrections().Group([.. new[] { "1", "2", "3" }.Select(name => new MediaFile($"/{name}.jpg", ContentTypes.Image, 1))]).Groups;
        Assert.That(Match([.. groups], "3\n1\n2", AnswerMatching.ByNumber), Is.EqualTo(new[] { "1=3", "2=1", "3=2" }));
    }

    [TestCase("Раунд 1\n1. Рио / RIO\n2. Олдбой\n\n2-й раунд:\n\n3. Маска", new[] { "1: Рио|RIO [Раунд 1]", "2: Олдбой [Раунд 1]", "3: Маска [2-й раунд]" }, TestName = "Rounds_AreNotAnswers")]
    [TestCase("Раунд 1\nРио\nОлдбой\nРаунд 2\nМаска", new[] { ": Рио [Раунд 1]", ": Олдбой [Раунд 1]", ": Маска [Раунд 2]" }, TestName = "Rounds_AreFound_WithoutNumbers")]
    [TestCase("Ответы:\n1. Рио\n2. Олдбой\n3. Маска\n4. Чужой\n5. Титаник", new[] { "1: Рио", "2: Олдбой", "3: Маска", "4: Чужой", "5: Титаник" }, TestName = "Heading_IsNotAnAnswer")]
    [TestCase("1. Рио\n2.\n3. Маска\n4) \n5. Титаник", new[] { "1: Рио", "2: ", "3: Маска", "4: ", "5: Титаник" }, TestName = "NumberWithoutText_IsNotAnAnswer")]
    [TestCase("1. Рио\n2. Олдбой\nМаска\n4. Чужой\n5. Титаник\n6. Аватар", new[] { "1: Рио", "2: Олдбой", "3: Маска", "4: Чужой", "5: Титаник", "6: Аватар" }, TestName = "ForgottenNumber_IsRestored")]
    [TestCase("•\tРио / RIO\n•\tОлдбой / Oldboy", new[] { ": Рио|RIO", ": Олдбой|Oldboy" }, TestName = "WordBullets_AreRemoved")]
    [TestCase("\t•\tРио\n\t•\tОлдбой", new[] { ": Рио", ": Олдбой" }, TestName = "TextEditBullets_AreRemoved")]
    [TestCase("– Рио\n– Олдбой", new[] { ": Рио", ": Олдбой" }, TestName = "Dashes_AreRemoved")]
    [TestCase("Рио / RIO\rОлдбой / Oldboy\rМаска", new[] { ": Рио|RIO", ": Олдбой|Oldboy", ": Маска" }, TestName = "OldMacLineBreaks_AreRead")]
    [TestCase("Рио\u2028Олдбой\vМас\u00ADка\u200B", new[] { ": Рио", ": Олдбой", ": Маска" }, TestName = "LineBreaksOfWordProcessors_AreRead")]
    [TestCase("\"Рио\nRIO\"\r\n\"Олдбой\nOldboy\"\r\nМаска\r\n", new[] { ": Рио|RIO", ": Олдбой|Oldboy", ": Маска" }, TestName = "CellsWithLineBreaks_AreOneAnswer")]
    [TestCase("«Рио»\n\"Олдбой\"", new[] { ": «Рио»", ": \"Олдбой\"" }, TestName = "Quotes_AreKept")]
    [TestCase("film01\tРио / RIO\nfilm02\tОлдбой\nfilm03\tМаска", new[] { "1: Рио|RIO", "2: Олдбой", "3: Маска" }, TestName = "NamesOfFiles_AreNumbers_NotHeaders")]
    [TestCase("1\tРио\tRIO\t2011\n2\tОлдбой\tOldboy\t2013", new[] { "1: Рио|RIO", "2: Олдбой|Oldboy" }, TestName = "Years_AreNotAnswers")]
    [TestCase("1\t1917\n2\t300", new[] { "1: 1917", "2: 300" }, TestName = "TitlesCanBeNumbers")]
    public void List_IsRead(string text, string[] expected) => Assert.That(Read(text), Is.EqualTo(expected));

    [Test]
    public void SkippedLines_AreReported() =>
        Assert.That(AnswerList.Parse("Ответы:\n1. Рио\n2. Олдбой\n3. Маска\n4. Чужой\n5. Титаник").SkippedLines, Is.EqualTo(new[] { "Ответы:" }));

    [TestCase("Тема\tОтвет\nТема 1\tРио", 0)]
    [TestCase("film01\tРио\nfilm02\tОлдбой", -1)]
    [TestCase("Фильм\tКадр1\tКадр2\nРио\tfilm01_1.jpg\tfilm01_2.jpg", 0)]
    public void Header_IsFound(string text, int expected) => Assert.That(ColumnRecognizer.FindHeader(DelimitedText.Parse(text, '\t')), Is.EqualTo(expected));

    private static async Task<MediaFolderWizardViewModel> OpenAsync(AppHost host, TestUser user, IEnumerable<string> names)
    {
        await user.ClickAsync("Из папки с медиа");
        var view = await host.GetPageAsync<MediaFolderWizardView>();
        var viewModel = (MediaFolderWizardViewModel)view.DataContext!;
        await host.DropFilesAsync(view, TestPictures.CreateFolder(names, 64, 36));
        await host.WaitAsync(() => viewModel.HasFiles && !viewModel.IsBusy);
        await host.LayoutAsync();
        return viewModel;
    }

    [AvaloniaTest]
    public async Task ListOfTheAuthor_IsConnectedWithFilms()
    {
        using var dialogs = new FakeWizardDialogs { ClipboardText = "Раунд 1\n1. Рио / RIO\n2. Фонтан / The Fountain\n3. Человек из стали / Man of Steel\n\nРаунд 2\n4. Олдбой / Oldboy\n5. Самолёты / Planes" };
        using var host = await AppHost.StartAsync();
        var user = new TestUser(host);
        string[] films = ["Рио", "Фонтан", "Человек из стали", "Олдбой", "Самолёты"];
        var viewModel = await OpenAsync(host, user, films.SelectMany(film => Enumerable.Range(1, 3).Select(frame => $"{film}_{frame}.jpg")));

        await user.PressAsync(Key.V, command: true);
        await host.WaitAsync(() => viewModel.Answers.IsComplete);
        Assert.That(viewModel.Answers.Info, Is.EqualTo("5 ответов: по одному на каждый вопрос. Найдены по названиям в именах файлов"));
        Assert.That(viewModel.Preview.Problems, Is.Empty);
        await host.ScreenshotAsync("answers-by-titles");

        await user.ClickAsync("Создать пакет");
        await host.WaitAsync(() => host.Main.ActiveDocument != null, 30000);
        var path = await host.SaveAndCheckAsync();
        TestEnvironment.Export(path, "answers-by-titles.siq");

        using var saved = SIDocument.Load(File.OpenRead(path));
        Assert.That(saved.Package.Rounds.Select(round => round.Name), Is.EqualTo(new[] { "Раунд 1", "Раунд 2" }));

        foreach (var question in saved.Package.Rounds.SelectMany(round => round.Themes).SelectMany(theme => theme.Questions))
        {
            Assert.That(question.GetContent().Select(item => item.Value), Is.EqualTo(Enumerable.Range(1, 3).Select(frame => $"{question.Right[0]}_{frame}.jpg")));
        }
    }

    [AvaloniaTest]
    public async Task ReplacedList_IsReturned_WithUndo()
    {
        using var dialogs = new FakeWizardDialogs { ClipboardText = "совсем другой текст" };
        using var host = await AppHost.StartAsync();
        var user = new TestUser(host);
        var viewModel = await OpenAsync(host, user, WizardActions.GetFilmNames(3, 2));
        await user.TypeAsync("Рио\nОлдбой\nМаска");
        var typed = viewModel.Answers.Text;

        await user.ClickAsync("Вставить");
        Assert.That(viewModel.Answers.Text, Is.EqualTo("совсем другой текст"));

        await user.ClickAsync(host.Window.Get<TextBox>("answers"));
        await user.PressAsync(Key.Z, command: true);
        await host.LayoutAsync();
        Assert.That(viewModel.Answers.Text, Is.EqualTo(typed));
    }
}
