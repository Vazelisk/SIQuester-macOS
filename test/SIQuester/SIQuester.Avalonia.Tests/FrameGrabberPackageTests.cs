using Avalonia.Headless.NUnit;
using NUnit.Framework;
using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Tools.Frames;
using SIQuester.Mac.Tools.Wizards;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Checks how films are added to a package.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class FrameGrabberPackageTests
{
    private static readonly TimeSpan FiveSeconds = TimeSpan.FromSeconds(5);

    private static readonly FrameFormat Format = new(1920, 85);

    /// <summary>
    /// Creates files for a document. The interface does not wait for it in the application, but tests do.
    /// </summary>
    private static FilmContent Prepare(FilmContent film) => Task.Run(() => FilmContent.PrepareAsync([film], Format)).GetAwaiter().GetResult()[0];

    /// <summary>
    /// Creates content of a film with real picture files.
    /// </summary>
    private static FilmContent CreateFilm(string answers, int pictureCount = 6, bool hasPoster = false)
    {
        var folder = TestPictures.CreateFolder(Enumerable.Range(1, pictureCount).Select(index => $"{index}.jpg").Append("poster.png"));

        return new FilmContent(answers.Split('|'), [.. Enumerable.Range(1, pictureCount).Select(index => Path.Combine(folder, $"{index}.jpg"))], FiveSeconds)
        {
            Poster = hasPoster ? Path.Combine(folder, "poster.png") : null,
            HasTitle = true
        };
    }

    private static ContentItem[] GetContent(QuestionViewModel question, string parameter = QuestionParameterNames.Question) =>
        question.Model.Parameters.TryGetValue(parameter, out var value) ? [.. value.ContentValue!] : [];

    private static ThemeViewModel GetTheme(AppHost host, int round, int theme) => host.Document.Package.Rounds[round].Themes[theme];

    /// <summary>
    /// Saves the package and reads the file.
    /// </summary>
    private static async Task<(Package Package, string[] Images)> SaveAsync(AppHost host)
    {
        host.Document.Save.Execute(null);
        await host.WaitAsync(() => !host.Document.IsSaving && !host.Document.Changed);

        using var document = SIDocument.Load(File.OpenRead(host.Document.Path));
        return (document.Package, [.. document.Images]);
    }

    [AvaloniaTest]
    public async Task NewQuestion_LooksLikeTheOnesOfTheAuthor()
    {
        using var host = await AppHost.StartAsync(TestPackages.CreateSimple(1, 1, 2));
        var theme = GetTheme(host, 0, 0);

        var question = FrameInstaller.Add(host.Document, [(Prepare(CreateFilm("Рио|RIO")), new FramePlace(theme))]).Single();

        Assert.That(theme.Questions.Last(), Is.EqualTo(question));
        Assert.That(question.Model.Price, Is.EqualTo(300), "The price continues the progression");
        Assert.That(question.Model.Right, Is.EqualTo(new[] { "Рио", "RIO" }));
        Assert.That(question.Model.Parameters.Keys, Is.EqualTo(new[] { QuestionParameterNames.Question }));

        var items = GetContent(question);
        Assert.That(items.Select(item => item.Value), Is.EqualTo(Enumerable.Range(1, 6).Select(index => $"Рио_{index}.jpg")));
        Assert.That(items, Has.All.Matches<ContentItem>(item => item is { Type: ContentTypes.Image, IsRef: true, WaitForFinish: true } && item.Duration == FiveSeconds));

        var (package, images) = await SaveAsync(host);
        Assert.That(images, Is.EquivalentTo(items.Select(item => item.Value)));
        Assert.That(package.Rounds[0].Themes[0].Questions[2].Right, Is.EqualTo(new[] { "Рио", "RIO" }));

        // Everything is one undo step
        host.Document.OperationsManager.Undo.Execute(null);
        Assert.That(theme.Questions, Has.Count.EqualTo(2));
        Assert.That(host.Document.Images.Files, Is.Empty);

        host.Document.OperationsManager.Redo.Execute(null);
        (package, images) = await SaveAsync(host);
        Assert.That((package.Rounds[0].Themes[0].Questions.Count, images.Length), Is.EqualTo((3, 6)));
    }

    [AvaloniaTest]
    public async Task Poster_IsShownWithTheTitle()
    {
        using var host = await AppHost.StartAsync(TestPackages.CreateSimple());
        var film = CreateFilm("Человек из стали (2013)|Человек из стали|Man of Steel", 2, true);

        var question = FrameInstaller.Add(host.Document, [(Prepare(film), new FramePlace(GetTheme(host, 0, 0)))]).Single();
        var answer = GetContent(question, QuestionParameterNames.Answer);

        Assert.That(answer.Select(item => (item.Type, item.Value, item.WaitForFinish)), Is.EqualTo(new[]
        {
            (ContentTypes.Image, "Человек из стали (2013)_poster.png", false),
            (ContentTypes.Text, "Человек из стали (2013) / Man of Steel", true)
        }));

        question = FrameInstaller.Add(host.Document, [(Prepare(film with { HasTitle = false }), new FramePlace(GetTheme(host, 0, 0)))]).Single();
        Assert.That(GetContent(question, QuestionParameterNames.Answer).Select(item => item.Type), Is.EqualTo(new[] { ContentTypes.Image }));
        Assert.That(GetContent(question).Select(item => item.Value), Is.Unique.And.None.EqualTo("Человек из стали (2013)_1.jpg"), "The name is already used");
    }

    [AvaloniaTest]
    public async Task ExistingQuestion_GetsPictures()
    {
        using var host = await AppHost.StartAsync(TestPackages.CreateSimple());
        var question = GetTheme(host, 0, 0).Questions[1];

        FrameInstaller.Add(host.Document, [(Prepare(CreateFilm("Рио|r1t1q2", 2)), new FramePlace(question.OwnerTheme, question))]);
        Assert.That(GetContent(question).Select(item => item.Value), Is.EqualTo(new[] { "Вопрос 1-1-2", "Рио_1.jpg", "Рио_2.jpg" }), "The text of the author is kept");
        Assert.That(question.Model.Right, Is.EqualTo(new[] { "R1T1Q2", "Рио" }), "A repeated answer is not added");

        FrameInstaller.Add(host.Document, [(Prepare(CreateFilm("Олдбой", 1)), new FramePlace(question.OwnerTheme, question))], true);
        Assert.That(GetContent(question).Select(item => item.Value), Is.EqualTo(new[] { "Олдбой_1.jpg" }));
        Assert.That(host.Document.Images.Files.Select(file => file.Model.Name), Is.EqualTo(new[] { "Олдбой_1.jpg" }), "Replaced pictures do not stay in the package");

        host.Document.OperationsManager.Undo.Execute(null);
        Assert.That(GetContent(question).Select(item => item.Value), Is.EqualTo(new[] { "Вопрос 1-1-2", "Рио_1.jpg", "Рио_2.jpg" }));
        Assert.That((await SaveAsync(host)).Images, Is.EquivalentTo(new[] { "Рио_1.jpg", "Рио_2.jpg" }));
    }

    /// <summary>
    /// Creates a package with blank questions.
    /// </summary>
    private static string CreateBlank(int themes, int questions, params (int Theme, int Question, string Answer, string Text)[] filled)
    {
        var path = TestPackages.CreateSimple(1, themes, questions);

        using var document = SIDocument.Load(File.Open(path, FileMode.Open, FileAccess.ReadWrite), false);

        foreach (var (themeIndex, theme) in document.Package.Rounds[0].Themes.Index())
        {
            foreach (var (questionIndex, question) in theme.Questions.Index())
            {
                var (_, _, answer, text) = filled.FirstOrDefault(item => item.Theme == themeIndex && item.Question == questionIndex);
                question.Right[0] = answer ?? "";
                question.Parameters[QuestionParameterNames.Question].ContentValue![0].Value = text ?? "";
            }
        }

        document.Save();
        return path;
    }

    [AvaloniaTest]
    public async Task BlankQuestions_AreFilledOneAfterAnother()
    {
        using var host = await AppHost.StartAsync(CreateBlank(2, 3, (0, 1, "Занято", "Текст")));
        var package = host.Document.Package;
        var themes = package.Rounds[0].Themes;

        Assert.That(FramePlaces.FindBlankTheme(package), Is.EqualTo(themes[0]));
        Assert.That(FramePlaces.GetUsualQuestionCount(package), Is.EqualTo(3));

        // 2 blank questions of the first theme, 3 of the second one, then new themes
        var places = FramePlaces.Select(package, themes[0], 3, 10);
        Assert.That(places.Take(5).Select(place => place.Question), Is.EqualTo(themes[1].Questions.Prepend(themes[0].Questions[2]).Prepend(themes[0].Questions[0])));
        Assert.That(places.Skip(5).Select(place => (place.Theme, place.NewTheme)), Is.EqualTo(new (ThemeViewModel?, int)[] { (null, 0), (null, 0), (null, 0), (null, 1), (null, 1) }));

        var films = Enumerable.Range(1, 10).Select(index => Prepare(CreateFilm($"Фильм {index}", 1))).Zip(places).ToArray();
        FrameInstaller.Add(host.Document, films);

        Assert.That(themes.Select(theme => theme.Model.Name), Is.EqualTo(new[] { "R1T1", "R1T2", "Тема 3", "Тема 4" }));
        Assert.That(themes.Select(theme => string.Join(',', theme.Questions.Select(question => question.Right[0]))), Is.EqualTo(new[]
        {
            "Фильм 1,Занято,Фильм 2", "Фильм 3,Фильм 4,Фильм 5", "Фильм 6,Фильм 7,Фильм 8", "Фильм 9,Фильм 10"
        }));

        Assert.That(themes[2].Questions.Select(question => question.Model.Price), Is.EqualTo(new[] { 100, 200, 300 }));
        Assert.That(GetContent(themes[1].Questions[0]).Select(item => item.Type), Is.EqualTo(new[] { ContentTypes.Image }), "The empty text has been replaced");

        host.Document.OperationsManager.Undo.Execute(null);
        Assert.That(themes, Has.Count.EqualTo(2));
        Assert.That(FramePlaces.Select(package, themes[0], 3, 5).Select(place => place.Question), Has.None.Null, "Questions are blank again");
    }

    [AvaloniaTest]
    public async Task FullThemes_AreSkipped()
    {
        using var host = await AppHost.StartAsync(TestPackages.CreateSimple(1, 3, 3));
        var themes = host.Document.Package.Rounds[0].Themes;

        Assert.That(FramePlaces.Select(host.Document.Package, themes[1], 3, 2).Select(place => place.Theme), Is.All.Null, "All next themes are full, so a new one is necessary");
        Assert.That(FramePlaces.Select(host.Document.Package, themes[1], 4, 3).Select(place => place.Theme), Is.EqualTo(new[] { themes[1], themes[2], null }));
        Assert.That(FramePlaces.Select(host.Document.Package, themes[1], 0, 3).Select(place => place.Theme), Is.All.EqualTo(themes[1]), "There is no limit");
    }

    [AvaloniaTest]
    public async Task Films_FindQuestionsWithTheirTitles()
    {
        // Answers have been taken from a list, pictures have not been added yet
        var note = MediaPackageOptions.DefaultMissingFilesText;
        using var host = await AppHost.StartAsync(CreateBlank(1, 3, (0, 0, "Олдбой", note), (0, 1, "РИО", note), (0, 2, "Фонтан", "Назовите фильм")));
        var questions = GetTheme(host, 0, 0).Questions;

        var places = FramePlaces.Match(host.Document.Package, [["Рио", "RIO"], ["Неизвестный"], ["Фонтан"]]);
        Assert.That(places.Select(place => place?.Question), Is.EqualTo(new[] { questions[1], null, questions[2] }));

        FrameInstaller.Add(host.Document, [(Prepare(CreateFilm("Рио|RIO", 2)), places[0]!), (Prepare(CreateFilm("Фонтан", 1)), places[2]!)]);

        Assert.That(GetContent(questions[1]).Select(item => item.Value), Is.EqualTo(new[] { "Рио_1.jpg", "Рио_2.jpg" }), "The note is not necessary any more");
        Assert.That(questions[1].Model.Right, Is.EqualTo(new[] { "РИО", "RIO" }));
        Assert.That(GetContent(questions[2]).Select(item => item.Value), Is.EqualTo(new[] { "Назовите фильм", "Фонтан_1.jpg" }));
    }

    [AvaloniaTest]
    public async Task NewRounds_AreCreated_LikeInTheWizard()
    {
        using var host = await AppHost.StartAsync(TestPackages.CreateSimple(1, 2, 2));
        var package = host.Document.Package;
        var films = Enumerable.Range(1, 9).Select(index => Prepare(CreateFilm($"Фильм {index}", 1))).ToArray();

        var options = FramePlaces.AdjustNumbers(new StructureOptions { QuestionsPerTheme = 4, RoundCount = 2, ShuffleSeed = 5 }, package, null, DraftPlacement.NewRounds);
        var questions = FrameInstaller.AddThemes(host.Document, films, options, DraftPlacement.NewRounds, null);

        Assert.That(package.Rounds.Select(round => round.Model.Name), Is.EqualTo(new[] { "R1", "2-й раунд", "3-й раунд" }));
        Assert.That(package.Rounds.Skip(1).SelectMany(round => round.Themes).Select(theme => (theme.Model.Name, theme.Questions.Count)), Is.EqualTo(new[] { ("Тема 3", 4), ("Тема 4", 4), ("Тема 5", 1) }));
        Assert.That(questions.Select(question => question.Right[0]), Is.EqualTo(films.Select(film => film.Answers[0])), "Questions are returned in the order of films");
        Assert.That(package.Rounds[1].Themes[0].Questions.Select(question => question.Model.Price), Is.EqualTo(new[] { 200, 400, 600, 800 }));

        host.Document.OperationsManager.Undo.Execute(null);
        Assert.That(package.Rounds, Has.Count.EqualTo(1));
        Assert.That(host.Document.Images.Files, Is.Empty);
    }

    [AvaloniaTest]
    public async Task EmptyPackage_GetsARoundAndATheme()
    {
        using var host = await AppHost.StartAsync(TestPackages.CreateSimple(0));
        FrameInstaller.Add(host.Document, [(Prepare(CreateFilm("Рио", 1)), new FramePlace(null))]);

        var round = host.Document.Package.Rounds.Single();
        Assert.That((round.Model.Name, round.Themes.Single().Model.Name, round.Themes[0].Questions.Single().Model.Price), Is.EqualTo(("1-й раунд", "Тема 1", 100)));
    }

    /// <summary>
    /// 88 films make up 22 themes in 4 rounds without any settings.
    /// </summary>
    [Test]
    public void Structure_IsSelectedAutomatically()
    {
        var draft = FrameInstaller.CreateDraft([.. Enumerable.Range(0, 88).Select(_ => new Question())], new StructureOptions());

        Assert.That(draft.Rounds.Select(round => round.Themes.Count), Is.EqualTo(new[] { 6, 6, 5, 5 }));
        Assert.That(draft.Themes.Select(theme => theme.Questions.Count), Is.All.EqualTo(4));
        Assert.That(draft.Rounds[1].Themes[0].Questions.Select(question => question.Model.Price), Is.EqualTo(new[] { 200, 400, 600, 800 }));
    }

    /// <summary>
    /// Posters from the internet are often huge and would make the package several times bigger.
    /// </summary>
    [Test]
    public async Task Posters_AreMadeSuitable()
    {
        var folder = TestPictures.CreateFolder(["small.png", "small.jpg"], 400, 600);
        TestPictures.Create(Path.Combine(folder, "huge.png"), 3000, 4500);
        TestPictures.CreateBmp(Path.Combine(folder, "old.bmp"));
        File.WriteAllText(Path.Combine(folder, "broken.jpg"), "This is not a picture");

        async Task<string> prepareAsync(string name) =>
            (await FilmContent.PrepareAsync([new FilmContent(["Рио"], [], FiveSeconds) { Poster = Path.Combine(folder, name) }], Format))[0].Poster!;

        foreach (var name in new[] { "small.png", "small.jpg" })
        {
            var copy = await prepareAsync(name);
            Assert.That(copy, Is.Not.EqualTo(Path.Combine(folder, name)), "The document will delete its own file");
            Assert.That(File.ReadAllBytes(copy), Is.EqualTo(File.ReadAllBytes(Path.Combine(folder, name))), "Suitable pictures are not compressed again");
        }

        var huge = await prepareAsync("huge.png");
        using (var picture = SkiaSharp.SKBitmap.Decode(huge))
        {
            Assert.That((picture.Width, picture.Height, Path.GetExtension(huge)), Is.EqualTo((1280, 1920, ".jpg")));
            Assert.That(new FileInfo(huge).Length, Is.LessThan(1024 * 1024));
        }

        Assert.That(Path.GetExtension(await prepareAsync("old.bmp")), Is.EqualTo(".jpg"), "The game does not know this format");
        Assert.That(File.Exists(Path.Combine(folder, "huge.png")), Is.True);

        var error = Assert.ThrowsAsync<InvalidDataException>(() => prepareAsync("broken.jpg"));
        Assert.That(error!.Message, Is.EqualTo("Постер не читается, выберите другую картинку: broken.jpg"));
    }
}
