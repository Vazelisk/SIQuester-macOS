using NUnit.Framework;
using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Tools.Wizards;
using SIQuester.Mac.Tools.Wizards.Table;
using SIQuester.ViewModel.Helpers;

namespace SIQuester.Mac.Tests;

/// <summary>
/// A package written to a table and read back is the same, and the user is told about everything that a table cannot hold.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class TableRoundTripTests
{
    /// <summary>
    /// Writes the package to a text and reads it. All media files of the package are available.
    /// </summary>
    private static PackageDraft Read(SIDocument document)
    {
        var text = DelimitedText.Write(TableWriter.Write(document), TableFile.Delimiter);
        Assert.That(DelimitedText.DetectDelimiter(text), Is.EqualTo(TableFile.Delimiter));

        var files = document.Package.Rounds
            .SelectMany(round => round.Themes)
            .SelectMany(theme => theme.Questions)
            .SelectMany(question => question.GetContent())
            .Append(document.Package.LogoItem)
            .Where(item => item is { IsRef: true })
            .Select(item => (item!.Type, item.Value))
            .Distinct()
            .Select(item => new MediaFile($"C:/media/{item.Value}", item.Type, 1000, name: item.Value));

        var rows = DelimitedText.Parse(text, TableFile.Delimiter);
        Assert.That(ColumnRecognizer.FindHeader(rows), Is.Zero);
        return TableImporter.Import(rows, ColumnRecognizer.RecognizeHeader(rows[0]), new TableImportOptions(), new MediaLibrary([.. files]));
    }

    private static void AssertNothingIsLost(SIDocument document, string message = "")
    {
        var package = new Package();
        package.Rounds.AddRange(Read(document).Rounds.Select(round => round.Model));

        Assert.That(PackageComparer.Describe(package), Is.EqualTo(PackageComparer.Describe(document.Package)), message);
        Assert.That(FindLosses(document), Is.Empty, message);
    }

    private static IReadOnlyList<string> FindLosses(SIDocument document) => TableVerifier.FindLosses(document, TableWriter.Write(document));

    private static SIDocument CreateDocument(params IEnumerable<Question> questions)
    {
        var document = SIDocument.Create("Пакет", "Автор");
        var theme = new Theme { Name = "Тема" };
        theme.Questions.AddRange(questions);
        document.Package.Rounds.Add(new Round { Name = "Раунд", Themes = { theme } });
        return document;
    }

    private static Question CreateQuestion(string answerType, string answer, string? deviation = null)
    {
        var question = TestPackages.CreateQuestion(100, "Вопрос", answer);
        question.Parameters[QuestionParameterNames.AnswerType] = QuestionFactory.CreateSimple(answerType);

        if (deviation != null)
        {
            question.Parameters[QuestionParameterNames.AnswerDeviation] = QuestionFactory.CreateSimple(deviation);
        }

        return question;
    }

    private static ContentItem CreateFile(string type, string name) => new() { Type = type, Value = name, IsRef = true };

    private static StepParameter CreateOptions(params string[] options)
    {
        var group = new StepParameters();

        foreach (var (index, option) in options.Index())
        {
            group[IndexLabelHelper.GetIndexLabel(index)] = QuestionFactory.CreateContent([QuestionFactory.CreateText(option)]);
        }

        return new StepParameter { Type = StepParameterTypes.Group, GroupValue = group };
    }

    [Test]
    public void DemoPackage_IsNotChanged() => CheckDemoPackage();

    [Test]
    [SetUICulture("en-US")]
    public void DemoPackage_IsNotChanged_InEnglish() => CheckDemoPackage();

    private static void CheckDemoPackage()
    {
        using var document = SIDocument.Load(File.OpenRead(TestEnvironment.DemoPackage));
        AssertNothingIsLost(document);
    }

    [TestCase("full.siq")]
    [TestCase("draft.siq")]
    public void UserPackage_IsNotChanged(string name)
    {
        var sample = Path.Combine(TestEnvironment.SampleFolder, name);

        if (!File.Exists(sample))
        {
            Assert.Ignore("The package is not available. Set the SIQ_SAMPLES environment variable to the folder with it");
        }

        using var document = SIDocument.Load(File.OpenRead(TestEnvironment.CopyPackage(sample)));
        AssertNothingIsLost(document);
    }

    /// <summary>
    /// The example contains all usual kinds of questions, so it is checked in the opposite direction: table, package, table.
    /// </summary>
    [Test]
    public void ExampleTable_IsWrittenAgain()
    {
        using var document = ReadPackage(TableTemplate.Create());
        var table = TableWriter.Write(document);
        var questionCount = document.Package.Rounds.Sum(round => round.Themes.Sum(theme => theme.Questions.Count));
        Assert.That(table, Has.Count.EqualTo(questionCount + 2), "The header, the description of the package and questions");

        using var copy = ReadPackage(table);
        Assert.That(TableWriter.Write(copy), Is.EqualTo(table));
        AssertNothingIsLost(document);

        static SIDocument ReadPackage(IReadOnlyList<IReadOnlyList<string>> rows)
        {
            var cells = rows.Select(row => row.ToArray()).ToList();
            var draft = TableImporter.Import(cells, ColumnRecognizer.RecognizeHeader(cells[0]), new TableImportOptions());
            var result = SIDocument.Create("Пример", "Автор");
            result.Package.Rounds.AddRange(draft.Rounds.Select(round => round.Model));
            return result;
        }
    }

    [Test]
    public void QuestionTypes_AreKept()
    {
        string[] types =
        [
            QuestionTypes.Default, QuestionTypes.Simple, QuestionTypes.Stake, QuestionTypes.StakeAll, QuestionTypes.Secret,
            QuestionTypes.SecretPublicPrice, QuestionTypes.SecretNoQuestion, QuestionTypes.NoRisk, QuestionTypes.ForAll, "myType", "?"
        ];

        var questions = types.Select((type, index) =>
        {
            var question = TestPackages.CreateQuestion(100 * (index + 1), $"Вопрос {index}", $"Ответ {index}");
            QuestionFactory.SetType(question, type);
            return question;
        }).ToArray();

        questions[4].Parameters[QuestionParameterNames.Theme].SimpleValue = "Секретная тема";
        questions[4].Parameters[QuestionParameterNames.Price].NumberSetValue = new NumberSet { Minimum = 100, Maximum = 500, Step = 200 };
        questions[5].Parameters[QuestionParameterNames.SelectionMode].SimpleValue = StepParameterValues.SetAnswererSelect_Any;
        questions[6].Parameters.Remove(QuestionParameterNames.Price); // The own price of the question is not the same as "minimum or maximum of the round"
        questions[8].Parameters[QuestionParameterNames.CompletionMode] = QuestionFactory.CreateSimple("firstCorrect");
        questions[8].Parameters[QuestionParameterNames.AnswerDuration] = QuestionFactory.CreateSimple(30);

        using var document = CreateDocument(questions);
        AssertNothingIsLost(document);
    }

    [Test]
    public void AnswerTypes_AreKept()
    {
        var select = CreateQuestion(StepParameterValues.SetAnswerTypeType_Select, "B");
        select.Parameters[QuestionParameterNames.AnswerOptions] = CreateOptions("B", "", "кот.png");
        select.Parameters[QuestionParameterNames.AnswerOptions].GroupValue!["C"] = QuestionFactory.CreateContent([CreateFile(ContentTypes.Image, "кот.png")]);

        var client = CreateQuestion(StepParameterValues.SetAnswerTypeType_ManagedByClient, "");
        client.Right.Clear();
        client.Parameters[QuestionParameterNames.Question].ContentValue = [CreateFile(ContentTypes.Html, "game.html")];

        // Options are left after the type has been changed back to a text
        var text = TestPackages.CreateQuestion(200, "Вопрос", "Да");
        text.Parameters[QuestionParameterNames.AnswerOptions] = CreateOptions("Да", "Нет");

        using var document = CreateDocument(
            CreateQuestion(StepParameterValues.SetAnswerTypeType_Number, "-5", "2"),
            CreateQuestion(StepParameterValues.SetAnswerTypeType_Point, "0.5,0.25,1.78", "0.05"),
            CreateQuestion("custom", "Ответ"),
            select,
            client,
            text);

        AssertNothingIsLost(document);
    }

    [Test]
    public void Answers_AreKept()
    {
        string[][] lists =
        [
            ["РИО", "RIO", "Rio"],
            ["Он; она"],
            ["Без лица / Face/Off", "a; b"],
            ["Две\nстроки", "Одна"],
            ["[[]]", "[[скобки]]", "\\[[]]"],
        ];

        using var document = CreateDocument(lists.Select(list =>
        {
            var question = TestPackages.CreateQuestion(100, "Вопрос", list[0]);
            question.Right.AddRange(list[1..]);
            question.Wrong.AddRange(list);
            question.Info.Authors.AddRange(list);
            question.Info.Sources.AddRange(list);
            return question;
        }));

        AssertNothingIsLost(document);
    }

    [Test]
    public void FileNames_WithSpecialCharacters_AreKept()
    {
        string[] names = ["a|b.jpg", "скобки]].jpg", "[1].jpg", "photo [1]]", "точка; запятая.jpg", "[[тег]].jpg", "что?.jpg", "A.jpg", "без расширения", "\\.jpg"];
        var question = TestPackages.CreateQuestion(100, "Вопрос", "Ответ");
        question.Parameters[QuestionParameterNames.Question].ContentValue!.AddRange(names.Select(name => CreateFile(ContentTypes.Image, name)));

        // The same name in different folders of the package
        question.Parameters[QuestionParameterNames.Answer] = QuestionFactory.CreateContent([CreateFile(ContentTypes.Audio, "A.jpg"), CreateFile(ContentTypes.Image, "A.jpg")]);

        using var document = CreateDocument(question);
        AssertNothingIsLost(document);
    }

    [Test]
    public void RoundsAndThemes_WithRepeatedNames_AreNotMerged()
    {
        using var document = SIDocument.Create("Пакет", "Автор");

        for (var r = 0; r < 2; r++)
        {
            var round = new Round { Name = "Раунд", Type = r == 1 ? RoundTypes.Final : RoundTypes.Standart };

            for (var t = 0; t < 3; t++)
            {
                var theme = new Theme { Name = t == 2 ? "Тема" : "" };
                theme.Questions.Add(TestPackages.CreateQuestion(100 * (t + 1), $"Вопрос {r} {t}", "Ответ"));
                round.Themes.Add(theme);
            }

            document.Package.Rounds.Add(round);
        }

        document.Package.Rounds[0].Themes[1].Questions.Clear();
        document.Package.Rounds[0].Themes[2].Info.Comments.Text = "Комментарий к теме";
        AssertNothingIsLost(document);
    }

    /// <summary>
    /// Without a column with types a round called "Финал" is considered to be final.
    /// </summary>
    [Test]
    public void StandardRound_CalledFinal_KeepsItsType()
    {
        using var document = CreateDocument(TestPackages.CreateQuestion(100, "Вопрос", "Ответ"));
        document.Package.Rounds[0].Name = "Финал";
        AssertNothingIsLost(document);
    }

    [Test]
    public void EmptyQuestion_KeepsItsContent()
    {
        var empty = new Question { Price = Question.InvalidPrice };
        empty.Info.Comments.Text = "Почему пусто";

        var hidden = TestPackages.CreateQuestion(Question.InvalidPrice, "Скрытый вопрос", "Ответ");

        using var document = CreateDocument(empty, hidden);
        AssertNothingIsLost(document);
        Assert.That(Read(document).Problems, Is.Empty);
    }

    [Test]
    public void PackageProperties_AreKept()
    {
        using var document = CreateDocument(TestPackages.CreateQuestion(100, "Вопрос", "Ответ"));
        var package = document.Package;
        (package.Name, package.Date, package.Publisher, package.Restriction) = ("Угадай = фильм", "23.12.2026", "Клуб", "12+");
        (package.Difficulty, package.ContactUri, package.Language, package.HasQualityControl, package.Logo) = (7, "https://example.com", "ru-RU", true, "@логотип.png");
        package.Tags.AddRange(["Кино", "Музыка"]);
        package.Info.Comments.Text = "Две\nстроки";
        package.Info.ShowmanComments = new Comments { Text = "Ведущему" };

        var info = Read(document).Info!;
        Assert.That((info.Name, info.Date, info.Publisher, info.Restriction), Is.EqualTo((package.Name, package.Date, package.Publisher, package.Restriction)));
        Assert.That((info.Difficulty, info.ContactUri, info.Language, info.HasQualityControl, info.Logo), Is.EqualTo((7, package.ContactUri, "ru-RU", true, "@логотип.png")));
        Assert.That(info.Tags, Is.EqualTo(package.Tags));
        Assert.That(info.Info, Is.EqualTo(package.Info));
        Assert.That(FindLosses(document), Is.Empty);

        // The description is not used when questions are added to another package, so its logo is not needed
        var rows = TableWriter.Write(document).Select(row => row.ToArray()).ToList();
        var draft = TableImporter.Import(rows, ColumnRecognizer.RecognizeHeader(rows[0]), new TableImportOptions { UseDescription = false });
        Assert.That(draft.MissingFileCount, Is.Zero);
    }

    [Test]
    public void Losses_AreReported()
    {
        var question = TestPackages.CreateQuestion(100, "Вопрос", "Ответ");
        question.Script = new Script();
        question.Parameters["custom"] = QuestionFactory.CreateContent([QuestionFactory.CreateText("x")]);
        question.Parameters["list"] = QuestionFactory.CreateSimple("a\nb");

        using var document = CreateDocument(question, TestPackages.CreateQuestion(-300, "Вопрос", "Ответ"));
        document.Package.Global.Authors.Add(new AuthorInfo { Id = "1", Name = "Иван", City = "Казань" });

        Assert.That(FindLosses(document), Is.EquivalentTo(new[]
        {
            "Сценарии вопросов: Раунд › Тема › 100",
            "Параметр «custom»: Раунд › Тема › 100",
            "Параметр «list»: Раунд › Тема › 100",
            "Цены: Раунд › Тема › -300",
            "Карточки авторов и источников: записаны только их подписи",
        }));
    }

    #region Random packages

    private static readonly string[] Names = ["Кино", "кино", "", "A/B", "#1", "Кавычки \"раз\"", "Точка; запятая", "-1", "Финал", "№ 1", "2", "=1+1"];

    private static readonly string[] Texts =
        ["Текст", "Две\nстроки", "[[тег]]", "\\[[", "]]", "a|b", "film01_1.jpg", "a.jpg; b.png", "http://site.ru/a.jpg", "\"Кавычки\"", "точка; запятая", "=1+1", "x [[|устно]] y"];

    private static readonly string[] Answers = ["Ответ", "ответ", "а; б", "a / b", "a/b", "Две\nстроки", "\"кавычки\"", "A", "1", "-5", "[[тег]]"];

    private static readonly string[] Files = ["film01_1.jpg", "a b.PNG", "точка;запятая.jpg", "труба|.jpg", "скобки]].jpg", "звук.mp3", "видео.mp4", "игра.html", "без расширения"];

    private static T Pick<T>(Random random, params IReadOnlyList<T> items) => items[random.Next(items.Count)];

    private static List<string> PickAnswers(Random random) => [.. Enumerable.Range(0, random.Next(3)).Select(_ => Pick(random, Answers)).Distinct()];

    private static void Fill(Random random, Info info)
    {
        if (random.Next(3) > 0)
        {
            return;
        }

        info.Authors.AddRange(PickAnswers(random));
        info.Sources.AddRange(PickAnswers(random));
        info.Comments.Text = random.Next(2) == 0 ? Pick(random, Texts) : "";
        info.ShowmanComments = random.Next(3) == 0 ? new Comments { Text = Pick(random, Texts) } : null;
    }

    private static ContentItem CreateItem(Random random)
    {
        var item = new ContentItem { Type = Pick(random, ContentTypes.Text, ContentTypes.Image, ContentTypes.Audio, ContentTypes.Video, ContentTypes.Html) };
        item.IsRef = item.Type != ContentTypes.Text && random.Next(5) > 0;

        item.Value = item.Type == ContentTypes.Text
            ? Pick(random, Texts)
            : item.IsRef ? $"{item.Type} {Pick(random, Files)}" : Pick(random, "https://site.ru/a.jpg?x=1", "http://site.ru/видео", "ftp://x/a.mp3", "//site/a.png");

        item.Duration = random.Next(3) == 0 ? Pick(random, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(1.5), TimeSpan.FromMilliseconds(1), TimeSpan.FromMinutes(3)) : TimeSpan.Zero;
        item.WaitForFinish = random.Next(5) > 0;

        if (random.Next(6) == 0)
        {
            item.Placement = Pick(random, ContentPlacements.Screen, ContentPlacements.Replic, ContentPlacements.Background);
        }

        return item;
    }

    private static StepParameter CreateContent(Random random) => QuestionFactory.CreateContent([.. Enumerable.Range(0, random.Next(1, 5)).Select(_ => CreateItem(random))]);

    private static Question CreateQuestion(Random random)
    {
        var question = new Question { Price = Pick(random, 0, 100, 1000, 1_000_000) };
        Fill(random, question.Info);
        QuestionFactory.SetType(question, Pick(random, QuestionTypes.Default, QuestionTypes.Default, QuestionTypes.Stake, QuestionTypes.Secret, QuestionTypes.SecretPublicPrice, QuestionTypes.ForAll, "custom"));
        question.Parameters[QuestionParameterNames.Question] = CreateContent(random);

        if (question.Parameters.TryGetValue(QuestionParameterNames.Price, out var price))
        {
            price.NumberSetValue = new NumberSet { Minimum = Pick(random, 0, 100), Maximum = Pick(random, 0, 100, 500), Step = Pick(random, 0, 100) };
            question.Parameters[QuestionParameterNames.SelectionMode].SimpleValue = Pick(random, StepParameterValues.SetAnswererSelect_Any, StepParameterValues.SetAnswererSelect_ExceptCurrent);
        }

        if (random.Next(5) == 0)
        {
            question.Parameters[QuestionParameterNames.Answer] = CreateContent(random);
        }

        if (random.Next(4) == 0)
        {
            question.Parameters[QuestionParameterNames.AnswerDuration] = QuestionFactory.CreateSimple(random.Next(1, 100));
        }

        if (random.Next(4) == 0)
        {
            var count = random.Next(2, 30);
            question.Parameters[QuestionParameterNames.AnswerType] = QuestionFactory.CreateSimple(StepParameterValues.SetAnswerTypeType_Select);
            question.Parameters[QuestionParameterNames.AnswerOptions] = CreateOptions([.. Enumerable.Range(0, count).Select(_ => Pick(random, Texts))]);
            question.Right.Add(IndexLabelHelper.GetIndexLabel(random.Next(count)));
        }
        else
        {
            question.Right.AddRange(PickAnswers(random).DefaultIfEmpty(""));
        }

        question.Wrong.AddRange(PickAnswers(random));
        return question;
    }

    /// <summary>
    /// The seed is fixed, so the same packages are checked every time.
    /// </summary>
    [Test]
    public void RandomPackages_AreNotChanged()
    {
        for (var seed = 1; seed <= 150; seed++)
        {
            var random = new Random(seed);
            using var document = SIDocument.Create("Пакет", "Автор");
            Fill(random, document.Package.Info);

            for (var r = random.Next(1, 4); r > 0; r--)
            {
                var round = new Round { Name = Pick(random, Names), Type = Pick(random, RoundTypes.Standart, RoundTypes.Standart, RoundTypes.Final, "custom") };
                Fill(random, round.Info);

                for (var t = random.Next(4); t > 0; t--)
                {
                    var theme = new Theme { Name = Pick(random, Names) };
                    Fill(random, theme.Info);
                    theme.Questions.AddRange(Enumerable.Range(0, random.Next(4)).Select(_ => CreateQuestion(random)));
                    round.Themes.Add(theme);
                }

                document.Package.Rounds.Add(round);
            }

            AssertNothingIsLost(document, $"Package {seed}");
        }
    }

    #endregion
}
