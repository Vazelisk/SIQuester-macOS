using NUnit.Framework;
using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Tools.Validation;
using SIQuester.Model;
using System.IO.Compression;
using System.Text;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Package which is changed by tests of the validator.
/// </summary>
internal sealed class TestedPackage
{
    /// <summary>
    /// Package without any problems.
    /// </summary>
    public Package Package { get; } = new() { Name = "Пакет", ID = "1", Language = "ru-RU" };

    public List<SnapshotFile> Files { get; } = [];

    public Round Round => Package.Rounds[0];

    public Theme Theme => Round.Themes[0];

    /// <summary>
    /// The first question of the standard round.
    /// </summary>
    public Question Question => Theme.Questions[0];

    public Round Final => Package.Rounds[1];

    /// <summary>
    /// Content items of the question body.
    /// </summary>
    public List<ContentItem> Body => Question.Parameters[QuestionParameterNames.Question].ContentValue!;

    public TestedPackage()
    {
        Package.Tags.Add("Тег");
        Package.Info.Authors.Add("Автор");
        Package.Rounds.Add(new Round { Name = "1-й раунд" });
        Round.Themes.Add(new Theme { Name = "Тема" });
        Theme.Questions.Add(TestPackages.CreateQuestion(100, "Кто это?", "Пушкин"));
        Theme.Questions.Add(TestPackages.CreateQuestion(200, "Что это?", "Книга"));
        Package.Rounds.Add(new Round { Name = "Финал", Type = RoundTypes.Final });
        Final.Themes.Add(new Theme { Name = "Тема финала" });
        Final.Themes[0].Questions.Add(TestPackages.CreateQuestion(0, "Где это?", "В Москве"));
    }

    /// <summary>
    /// Adds a file and a content item which uses it.
    /// </summary>
    public void SetComplexAnswer(string contentType, string value) => Question.Parameters[QuestionParameterNames.Answer] = new StepParameter
    {
        Type = StepParameterTypes.Content,
        ContentValue = [new ContentItem { Type = contentType, Value = value }]
    };

    public ContentItem AddMedia(string contentType, string name, int size = 10, bool isUsed = true)
    {
        // Content depends on the name: identical files are a separate rule
        var data = new byte[size];
        Encoding.UTF8.GetBytes(name).AsSpan(0, Math.Min(size, Encoding.UTF8.GetByteCount(name))).CopyTo(data);
        return AddMedia(contentType, name, data, isUsed);
    }

    public ContentItem AddMedia(string contentType, string name, byte[] data, bool isUsed = true)
    {
        Files.Add(new SnapshotFile(CollectionNames.GetCollectionName(contentType), name, data.Length, () => new MemoryStream(data)));

        var item = new ContentItem { Type = contentType, IsRef = true, Value = name };

        if (isUsed)
        {
            Body.Add(item);
        }

        return item;
    }

    public void Set(string parameterName, string value) => Question.Parameters[parameterName] = new StepParameter { SimpleValue = value };

    /// <summary>
    /// Changes the answer type of the question.
    /// </summary>
    public void SetAnswer(string answerType, string right, string? deviation = null)
    {
        Set(QuestionParameterNames.AnswerType, answerType);
        Question.Right.Clear();
        Question.Right.Add(right);

        if (deviation != null)
        {
            Set(QuestionParameterNames.AnswerDeviation, deviation);
        }
    }

    /// <summary>
    /// Adds text answer options: label and value.
    /// </summary>
    public StepParameters SetOptions(params (string Label, string Value)[] options)
    {
        var group = new StepParameters();

        foreach (var (label, value) in options)
        {
            group[label] = new StepParameter { Type = StepParameterTypes.Content, ContentValue = [new ContentItem { Value = value }] };
        }

        Question.Parameters[QuestionParameterNames.AnswerOptions] = new StepParameter { Type = StepParameterTypes.Group, GroupValue = group };
        return group;
    }

    public void SetSecret(int minimum, int maximum, int step, string selectionMode = StepParameterValues.SetAnswererSelect_Any)
    {
        Question.TypeName = QuestionTypes.Secret;
        Set(QuestionParameterNames.Theme, "");
        Set(QuestionParameterNames.SelectionMode, selectionMode);

        Question.Parameters[QuestionParameterNames.Price] = new StepParameter
        {
            Type = StepParameterTypes.NumberSet,
            NumberSetValue = new NumberSet { Minimum = minimum, Maximum = maximum, Step = step }
        };
    }

    public ValidationReport Check() => PackageValidator.Check(PackageSnapshot.Create(Package, [.. Files]));
}

/// <summary>
/// Rules for the package content and media.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class ValidationTests
{
    private const string Select = StepParameterValues.SetAnswerTypeType_Select;
    private const string Number = StepParameterValues.SetAnswerTypeType_Number;
    private const string Point = StepParameterValues.SetAnswerTypeType_Point;
    private const string Client = StepParameterValues.SetAnswerTypeType_ManagedByClient;

    /// <summary>
    /// Identifier of an author or a source created by the editor.
    /// </summary>
    private const string CardId = "0f8fad5b-d9cb-469f-a165-70867728950e";

    [SetUp]
    public void SetUp() => AppSettings.Default = AppSettings.Create();

    /// <summary>
    /// Describes a rule: a package which breaks it and a similar package which does not.
    /// </summary>
    private static TestCaseData Rule(string id, string name, Severity severity, Action<TestedPackage> wrong, Action<TestedPackage> correct) =>
        new TestCaseData(id, (int)severity, wrong, correct).SetName($"{id} {name}");

    private static void Repeat(int count, Action<int> action)
    {
        for (var i = 0; i < count; i++)
        {
            action(i);
        }
    }

    private static Theme CreateTheme(string name, int questionCount = 1)
    {
        var theme = new Theme { Name = name };
        Repeat(questionCount, i => theme.Questions.Add(TestPackages.CreateQuestion(100 * (i + 1), $"{name}: вопрос {i}", $"{name}: ответ {i}")));
        return theme;
    }

    private static IEnumerable<TestCaseData> Rules =>
    [
        Rule("P01", "no questions", Severity.Error,
            p => { foreach (var question in p.Package.Rounds.SelectMany(r => r.Themes).SelectMany(t => t.Questions)) { question.Price = Question.InvalidPrice; } },
            p => p.Question.Price = Question.InvalidPrice),
        Rule("P02", "empty name", Severity.Warning, p => p.Package.Name = " ", p => p.Package.Name = "1"),
        Rule("P02", "reserved name", Severity.Error, p => p.Package.Name = "@{random}", p => p.Package.Name = "random"),
        Rule("P03", "no authors", Severity.Info, p => p.Package.Info.Authors.Clear(), p => p.Theme.Info.Authors.Clear()),
        Rule("P03", "many values", Severity.Warning, p => Repeat(11, i => p.Question.Info.Sources.Add($"{i}")), p => Repeat(10, i => p.Question.Info.Sources.Add($"{i}"))),
        Rule("P04", "no identifier", Severity.Warning, p => p.Package.ID = "", p => p.Package.ID = "any"),
        Rule("P05", "no logo file", Severity.Warning,
            p => p.Package.Logo = "@logo.png",
            p => { p.Package.Logo = "@logo.png"; p.AddMedia(ContentTypes.Image, "logo.png", isUsed: false); }),
        Rule("P05", "wrong logo link", Severity.Warning, p => p.Package.Logo = "logo.png", p => p.Package.Logo = "https://site.ru/logo.png"),
        Rule("P06", "difficulty", Severity.Warning, p => p.Package.Difficulty = 11, p => p.Package.Difficulty = 10),
        Rule("P07", "language", Severity.Warning, p => p.Package.Language = "de", p => p.Package.Language = ""),
        Rule("P08", "broken author link", Severity.Warning,
            p => p.Question.Info.Authors.Add($"@{CardId}"),
            p => { p.Question.Info.Authors.Add($"@{CardId}"); p.Package.Global.Authors.Add(new AuthorInfo { Id = CardId }); }),
        Rule("P08", "broken source link", Severity.Warning,
            p => p.Question.Info.Sources.Add($"@{CardId}#стр. 5"),
            p => { p.Question.Info.Sources.Add($"@{CardId}#стр. 5"); p.Package.Global.Sources.Add(new SourceInfo { Id = CardId }); }),
        Rule("P08", "nickname", Severity.Info,
            p => p.Question.Info.Authors.Add("@vasya"),
            p => { p.Question.Info.Authors.Add("@1"); p.Package.Global.Authors.Add(new AuthorInfo { Id = "1" }); }),
        Rule("P09", "no tags", Severity.Info, p => p.Package.Tags.Clear(), p => p.Package.Tags.Add("2")),

        Rule("R01", "empty round name", Severity.Warning, p => p.Round.Name = "", p => p.Round.Name = "1"),
        Rule("R02", "round type", Severity.Warning, p => p.Round.Type = "custom", p => p.Round.Type = RoundTypes.Standart),
        Rule("R03", "round without questions", Severity.Warning, p => p.Package.Rounds.Add(new Round { Name = "3" }), p => p.Package.Rounds.Add(new Round { Name = "3", Themes = { CreateTheme("3") } })),
        Rule("R04", "many themes", Severity.Warning, p => Repeat(30, i => p.Round.Themes.Add(CreateTheme($"{i}"))), p => Repeat(29, i => p.Round.Themes.Add(CreateTheme($"{i}")))),
        Rule("R04", "many questions", Severity.Warning, p => p.Round.Themes.Add(CreateTheme("2", 31)), p => p.Round.Themes.Add(CreateTheme("2", 30))),
        Rule("R04", "many rounds", Severity.Warning,
            p => Repeat(49, i => p.Package.Rounds.Add(new Round { Name = $"{i}", Themes = { CreateTheme($"r{i}") } })),
            p => Repeat(48, i => p.Package.Rounds.Add(new Round { Name = $"{i}", Themes = { CreateTheme($"r{i}") } }))),
        Rule("R05", "line break", Severity.Error, p => p.Theme.Name = "Две\nстроки", p => p.Theme.Info.Comments.Text = "Две\nстроки"),
        Rule("R05", "long name", Severity.Warning, p => p.Round.Name = new string('а', 351), p => p.Round.Name = new string('а', 350)),
        Rule("R06", "several final questions", Severity.Warning, p => p.Final.Themes[0].Questions.Add(TestPackages.CreateQuestion(0, "1", "1")), p => p.Theme.Questions.Add(TestPackages.CreateQuestion(300, "1", "1"))),
        Rule("R06", "empty final question", Severity.Error,
            p => p.Final.Themes[0].Questions.Insert(0, new Question { Price = Question.InvalidPrice }),
            p => p.Theme.Questions.Insert(0, new Question { Price = Question.InvalidPrice })),

        Rule("T01", "empty theme name", Severity.Warning, p => p.Theme.Name = "", p => p.Theme.Name = "1"),
        Rule("T01", "empty final theme name", Severity.Error, p => p.Final.Themes[0].Name = "", p => p.Final.Themes[0].Name = "1"),
        Rule("T02", "theme without questions", Severity.Warning, p => p.Round.Themes.Add(new Theme { Name = "2" }), p => p.Round.Themes.Add(CreateTheme("2"))),
        Rule("T05", "theme brackets", Severity.Warning, p => p.Theme.Name = "Тема (1", p => p.Theme.Name = "Тема (1)"),
        Rule("T06", "unrecognized text", Severity.Warning, p => p.Theme.Info.Comments.Text = "Не распознано: текст", p => p.Theme.Info.Comments.Text = "Текст"),

        Rule("Q01", "empty question", Severity.Error, p => p.Body[0].Value = " ", p => { p.Body[0].Value = ""; p.Question.TypeName = QuestionTypes.SecretNoQuestion; }),
        Rule("Q01", "question stub", Severity.Error, p => p.Body[0].Value = "Вопрос", p => { p.Body[0].Value = "Вопрос"; p.AddMedia(ContentTypes.Image, "1.png"); }),
        Rule("Q01", "not filled at all", Severity.Error, p => { p.Body[0].Value = ""; p.Question.Right[0] = ""; }, p => p.Question.Right[0] = " "),
        Rule("Q02", "no answer", Severity.Error, p => p.Question.Right[0] = "", p => p.SetAnswer(Client, "")),
        Rule("Q02", "empty complex answer", Severity.Error, p => p.SetComplexAnswer(ContentTypes.Text, " "), p => p.SetComplexAnswer(ContentTypes.Text, "Постер")),
        Rule("Q03", "negative price", Severity.Error, p => p.Question.Price = -100, p => p.Question.Price = 1),
        Rule("Q03", "zero price", Severity.Warning, p => p.Question.Price = 0, p => p.Final.Themes[0].Questions[0].Price = 0),
        Rule("Q03", "empty question with data", Severity.Warning,
            p => p.Question.Price = Question.InvalidPrice,
            p => p.Theme.Questions[0] = new Question { Price = Question.InvalidPrice, Right = { "" } }),
        Rule("Q04", "unknown type", Severity.Error,
            p => p.Question.TypeName = "?",
            p => { p.Question.TypeName = "custom"; p.Question.Script = new Script(); }),
        Rule("Q05", "secret without parameters", Severity.Warning, p => p.Question.TypeName = QuestionTypes.Secret, p => p.SetSecret(0, 0, 0)),
        Rule("Q05", "secret price", Severity.Warning, p => p.SetSecret(500, 100, 0), p => p.SetSecret(100, 500, 200)),
        Rule("Q05", "secret step", Severity.Warning, p => p.SetSecret(100, 500, 500), p => p.SetSecret(100, 500, 400)),
        Rule("Q05", "secret mode", Severity.Warning, p => p.SetSecret(100, 100, 0, "all"), p => p.SetSecret(100, 100, 0)),
        Rule("Q06", "one option", Severity.Error,
            p => { p.SetAnswer(Select, "A"); p.SetOptions(("A", "1"), ("B", "")); },
            p => { p.SetAnswer(Select, "A"); p.SetOptions(("A", "1"), ("B", "2")); }),
        Rule("Q06", "wrong label", Severity.Error,
            p => { p.SetAnswer(Select, "C"); p.SetOptions(("A", "1"), ("B", "2")); },
            p => { p.SetAnswer(Select, "B"); p.SetOptions(("A", "1"), ("B", "2")); }),
        Rule("Q06", "empty option", Severity.Warning,
            p => { p.SetAnswer(Select, "A"); p.SetOptions(("A", "1"), ("B", "2"), ("C", "")); },
            p => { p.SetAnswer(Select, "A"); p.SetOptions(("A", "1"), ("B", "2"), ("C", "3")); }),
        Rule("Q06", "two items in option", Severity.Warning,
            p => { p.SetAnswer(Select, "A"); p.SetOptions(("A", "1"), ("B", "2"))["A"].ContentValue!.Add(new ContentItem { Value = "3" }); },
            p => { p.SetAnswer(Select, "A"); p.SetOptions(("A", "1"), ("B", "2")); }),
        Rule("Q07", "not a number", Severity.Error, p => p.SetAnswer(Number, "12,5"), p => p.SetAnswer(Number, "-12")),
        Rule("Q07", "wrong deviation", Severity.Error, p => p.SetAnswer(Number, "1", "-1"), p => p.SetAnswer(Number, "1", "5")),
        Rule("Q08", "no point", Severity.Error,
            p => { p.AddMedia(ContentTypes.Image, "1.png"); p.SetAnswer(Point, ""); },
            p => { p.AddMedia(ContentTypes.Image, "1.png"); p.SetAnswer(Point, "0.5,0.25,1.78"); }),
        Rule("Q08", "point without image", Severity.Error,
            p => p.SetAnswer(Point, "0.5,0.25,1.78"),
            p => { p.AddMedia(ContentTypes.Image, "1.png"); p.SetAnswer(Point, "0.5,0.25,1.78"); }),
        Rule("Q08", "point deviation", Severity.Warning,
            p => { p.AddMedia(ContentTypes.Image, "1.png"); p.SetAnswer(Point, "0.5,0.25,1.78", "5"); },
            p => { p.AddMedia(ContentTypes.Image, "1.png"); p.SetAnswer(Point, "0.5,0.25,1.78", "0.1"); }),
        Rule("Q09", "game without html", Severity.Warning, p => p.SetAnswer(Client, ""), p => { p.SetAnswer(Client, ""); p.AddMedia(ContentTypes.Html, "1.html"); }),
        Rule("Q10", "unknown answer type", Severity.Warning, p => p.SetAnswer("voice", "1"), p => p.SetAnswer(StepParameterValues.SetAnswerTypeType_Text, "1")),
        Rule("Q11", "answer time", Severity.Warning, p => p.Set(QuestionParameterNames.AnswerDuration, "0"), p => p.Set(QuestionParameterNames.AnswerDuration, "30")),
        Rule("Q12", "completion mode", Severity.Warning,
            p => p.Set(QuestionParameterNames.CompletionMode, StepParameterValues.AskAnswerCompletionMode_FirstCorrect),
            p => { p.Set(QuestionParameterNames.CompletionMode, StepParameterValues.AskAnswerCompletionMode_FirstCorrect); p.Question.TypeName = QuestionTypes.ForAll; }),
        Rule("Q13", "extra options", Severity.Warning, p => p.SetOptions(("A", "1"), ("B", "2")), p => { p.SetAnswer(Select, "A"); p.SetOptions(("A", "1"), ("B", "2")); }),
        Rule("Q13", "extra deviation", Severity.Warning, p => p.Set(QuestionParameterNames.AnswerDeviation, "0"), p => p.SetAnswer(Number, "1", "0")),
        Rule("Q14", "option order", Severity.Warning,
            p => { p.SetAnswer(Select, "A"); p.SetOptions(("C", "3"), ("A", "1"), ("B", "2")); },
            p => { p.SetAnswer(Select, "A"); p.SetOptions(("A", "1"), ("B", "2"), ("C", "3")); }),
        Rule("Q15", "empty answer", Severity.Error, p => p.Question.Right.Add(""), p => p.Question.Right.Add("Александр Сергеевич")),
        Rule("Q15", "repeated answer", Severity.Warning, p => p.Question.Right.Add("пушкин "), p => p.Question.Right.Add("Александр Пушкин")),
        Rule("Q15", "right and wrong", Severity.Warning, p => p.Question.Wrong.Add("Пушкин"), p => p.Question.Wrong.Add("Лермонтов")),
        Rule("Q15", "long answer", Severity.Warning, p => p.Question.Right[0] = new string('а', 351), p => p.Question.Right[0] = new string('а', 350)),
        Rule("Q17", "text brackets", Severity.Warning, p => p.Body[0].Value = "Кто (это?", p => p.Body[0].Value = "Кто (это)?"),
        Rule("Q17", "answer brackets", Severity.Warning, p => p.Question.Right[0] = "Дюна 2021)", p => p.Question.Right[0] = "Дюна (2021)"),
        Rule("Q17", "list", Severity.Warning, p => p.Body[0].Value = "Что раньше: Рио) или Олдбой?", p => p.Body[0].Value = "Что раньше? а) Рио (2011); б) Олдбой\n1) Дюна (часть 2)\n12) Лёд"),
        Rule("Q17", "list in brackets", Severity.Warning, p => p.Body[0].Value = "Фильм (выбирайте: драма; комедия", p => p.Body[0].Value = "Фильм (выбирайте: 1) драма; 2) комедия)"),
        Rule("Q17", "smile", Severity.Warning, p => p.Body[0].Value = "Угадайте (фильм", p => p.Body[0].Value = "Угадайте :) Это просто ;-) Грустно :( Очень просто)))"),
        Rule("Q17", "colon", Severity.Warning, p => p.Body[0].Value = "Ответ:(Рио", p => p.Body[0].Value = "Ответ:(Рио)"),
        Rule("Q18", "repeated question", Severity.Warning,
            p => p.Theme.Questions.Add(TestPackages.CreateQuestion(300, "Кто это?", "Пушкин")),
            p => p.Theme.Questions.Add(TestPackages.CreateQuestion(300, "Кто это?", "Лермонтов"))),
        Rule("Q19", "stubs", Severity.Info,
            p => p.Theme.Questions.Add(TestPackages.CreateQuestion(300, "Кто это?", "Лермонтов")),
            p => { p.Theme.Questions.Add(TestPackages.CreateQuestion(300, "Кто это?", "Лермонтов")); p.AddMedia(ContentTypes.Image, "1.png"); }),

        Rule("I01", "no file", Severity.Error, p => p.Body.Add(new ContentItem { Type = ContentTypes.Image, IsRef = true, Value = "1.png" }), p => p.AddMedia(ContentTypes.Image, "1.png")),
        Rule("C09", "other characters", Severity.Error,
            p => p.AddMedia(ContentTypes.Image, "йод.png".Normalize(NormalizationForm.FormD)).Value = "йод.png",
            p => p.AddMedia(ContentTypes.Image, "йод.png")),
        Rule("I02", "wrong link", Severity.Error,
            p => p.Body.Add(new ContentItem { Type = ContentTypes.Image, Value = "картинка" }),
            p => p.AddMedia(ContentTypes.Image, "картинка.png")),
        Rule("I02", "external link", Severity.Warning,
            p => p.Body.Add(new ContentItem { Type = ContentTypes.Image, Value = "https://site.ru/1.png" }),
            p => p.Body.Add(new ContentItem { Value = "https://site.ru/1.png" })),
        Rule("I02", "link with quality control", Severity.Error,
            p => { p.Package.HasQualityControl = true; p.Body.Add(new ContentItem { Type = ContentTypes.Image, Value = "https://site.ru/1.png" }); },
            p => p.Package.HasQualityControl = true),
        Rule("I03", "audio on the screen", Severity.Error,
            p => p.AddMedia(ContentTypes.Audio, "1.mp3").Placement = ContentPlacements.Screen,
            p => p.AddMedia(ContentTypes.Audio, "1.mp3")),
        Rule("I03", "image in background", Severity.Error,
            p => p.AddMedia(ContentTypes.Image, "1.png").Placement = ContentPlacements.Background,
            p => p.Body[0].Placement = ContentPlacements.Replic),
        Rule("I05", "extension", Severity.Warning, p => p.AddMedia(ContentTypes.Image, "1.bmp"), p => p.AddMedia(ContentTypes.Image, "1.WEBP")),
        Rule("I05", "size", Severity.Warning, p => p.AddMedia(ContentTypes.Image, "1.png", 1024 * 1024 + 1), p => p.AddMedia(ContentTypes.Image, "1.png", 1024 * 1024)),
        Rule("I05", "size with quality control", Severity.Error,
            p => { p.Package.HasQualityControl = true; p.AddMedia(ContentTypes.Image, "1.png", 1024 * 1024 + 1); },
            p => { p.Package.HasQualityControl = true; p.AddMedia(ContentTypes.Audio, "1.mp3", 1024 * 1024 + 1); }),
        Rule("I06", "text as file", Severity.Warning, p => p.Body[0].IsRef = true, p => p.AddMedia(ContentTypes.Image, "1.png")),
        Rule("I07", "empty item", Severity.Warning, p => p.Body.Add(new ContentItem()), p => p.Body.Add(new ContentItem { Value = "Ещё" })),
        Rule("I07", "long text", Severity.Warning, p => p.Body[0].Value = new string('а', 1501), p => p.Body[0].Value = new string('а', 1500)),
        Rule("I08", "negative duration", Severity.Warning, p => p.Body[0].Duration = TimeSpan.FromSeconds(-1), p => p.Body[0].Duration = TimeSpan.FromSeconds(1)),
        Rule("I08", "days instead of seconds", Severity.Warning, p => p.Body[0].Duration = TimeSpan.Parse("5"), p => p.Body[0].Duration = TimeSpan.Parse("0:5")),
        Rule("I08", "long audio", Severity.Warning,
            p => p.AddMedia(ContentTypes.Audio, "1.opus", CreateOpus(121)),
            p => p.AddMedia(ContentTypes.Audio, "1.opus", CreateOpus(121)).Duration = TimeSpan.FromSeconds(30)),
        Rule("I10", "forbidden characters", Severity.Warning, p => p.AddMedia(ContentTypes.Image, "что?.png"), p => p.AddMedia(ContentTypes.Image, "что это (1) & #2.png")),
        Rule("I10", "long extension", Severity.Error, p => p.AddMedia(ContentTypes.Image, "1.jpg_large"), p => p.AddMedia(ContentTypes.Image, "1.jpeg")),
        Rule("I11", "unused file", Severity.Warning, p => p.AddMedia(ContentTypes.Image, "1.png", isUsed: false), p => p.AddMedia(ContentTypes.Image, "1.png")),
        Rule("I11", "several categories", Severity.Warning,
            p => { p.AddMedia(ContentTypes.Image, "1.mp4"); p.AddMedia(ContentTypes.Video, "1.mp4", 20); },
            p => { p.AddMedia(ContentTypes.Image, "1.png"); p.AddMedia(ContentTypes.Video, "1.mp4", 20); }),
        Rule("I11", "identical files", Severity.Warning,
            p => { p.AddMedia(ContentTypes.Image, "1.png", [1, 2]); p.AddMedia(ContentTypes.Image, "2.png", [1, 2]); },
            p => { p.AddMedia(ContentTypes.Image, "1.png", [1, 2]); p.AddMedia(ContentTypes.Image, "2.png", [2, 1]); }),
        Rule("I12", "letter case", Severity.Warning,
            p => { p.AddMedia(ContentTypes.Image, "a.png"); p.AddMedia(ContentTypes.Image, "A.png"); },
            p => { p.AddMedia(ContentTypes.Image, "a.png"); p.AddMedia(ContentTypes.Image, "b.png"); }),
    ];

    /// <summary>
    /// Creates the last page of an Ogg file.
    /// </summary>
    private static byte[] CreateOpus(int seconds) => [.. "OggS"u8, 0, 4, .. BitConverter.GetBytes(seconds * 48000L), .. new byte[20]];

    [TestCaseSource(nameof(Rules))]
    public void Rule_FindsProblem(string id, int severity, Delegate wrong, Delegate correct)
    {
        var package = new TestedPackage();
        ((Action<TestedPackage>)wrong)(package);
        var findings = package.Check().Findings;
        Assert.That(findings.Select(finding => (finding.RuleId, finding.Severity)), Has.Member((id, (Severity)severity)));

        package = new TestedPackage();
        ((Action<TestedPackage>)correct)(package);
        findings = package.Check().Findings;
        Assert.That(findings.Where(finding => finding.RuleId == id).Select(finding => finding.Message), Is.Empty, "A false alarm");
    }

    [Test]
    public void CorrectPackage_HasNoFindings() => Assert.That(new TestedPackage().Check().Findings.Select(finding => finding.Message), Is.Empty);

    [Test]
    public void Finding_KnowsItsPlace()
    {
        var package = new TestedPackage();
        package.Theme.Questions[1].Right.Clear();
        package.Round.Name = "";

        var finding = package.Check().Findings.Single(finding => finding.RuleId == "Q02");

        Assert.That(finding.Place, Is.EqualTo("Раунд 1 › Тема › 200"));
        Assert.That(finding.Path, Is.EqualTo(new SIQuester.Mac.Tools.Bulk.ItemPath(0, 0, 1)));
        Assert.That(finding.Target, Is.SameAs(package.Theme.Questions[1]));
    }

    [Test]
    public void SizeWarning_CanBeTurnedOff()
    {
        AppSettings.Default.CheckFileSize = false;
        var package = new TestedPackage();
        package.AddMedia(ContentTypes.Image, "1.png", 2 * 1024 * 1024);

        Assert.That(package.Check().Findings, Is.Empty);
    }

    [Test]
    public void Totals_AreCalculated()
    {
        var package = new TestedPackage();
        package.Body.Clear();

        for (var i = 1; i <= 6; i++)
        {
            package.AddMedia(ContentTypes.Image, $"{i}.jpg", 1000).Duration = TimeSpan.FromSeconds(5);
        }

        package.Theme.Questions[1].Parameters[QuestionParameterNames.Question].ContentValue![0].Value = new string('а', 200); // 10 seconds
        package.Theme.Questions.Add(new Question { Price = Question.InvalidPrice });
        package.Final.Themes.Add(CreateTheme("Ещё тема финала"));

        var totals = package.Check().Totals!;

        Assert.That((totals.Rounds, totals.Themes, totals.Questions, totals.FileCount), Is.EqualTo((2, 3, 4, 6)));
        Assert.That((totals.MediaSize, totals.SizeLimit), Is.EqualTo((6000, 100 * 1024 * 1024)));
        Assert.That(totals.ContentTime.TotalSeconds, Is.InRange(40, 42), "Only one theme of the final is played");
        Assert.That(totals.PlayTime.TotalSeconds, Is.InRange(100, 102));

        // Pictures shown together stay on the screen as long as separate ones. A sound is played at the same time
        foreach (var item in package.Body)
        {
            item.WaitForFinish = false;
        }

        var sound = package.AddMedia(ContentTypes.Audio, "1.mp3", 1000);
        (sound.Placement, sound.Duration) = (ContentPlacements.Background, TimeSpan.FromSeconds(20));
        Assert.That(package.Check().Totals!.ContentTime.TotalSeconds, Is.InRange(40, 42));
        sound.Duration = TimeSpan.FromSeconds(40);
        Assert.That(package.Check().Totals!.ContentTime.TotalSeconds, Is.InRange(50, 52));
    }

    [Test]
    public async Task Links_AreChecked_OnDemand()
    {
        var package = new TestedPackage();

        foreach (var name in new[] { "https://site.ru/1.png", "https://site.ru/2.png", "https://site.ru/1.png" })
        {
            package.Body.Add(new ContentItem { Type = ContentTypes.Image, Value = name });
        }

        package.Body.Add(new ContentItem { Type = ContentTypes.Image, Value = "не адрес" });
        var requests = 0;

        var findings = await PackageValidator.CheckLinksAsync(PackageSnapshot.Create(package.Package), (uri, _) =>
        {
            Interlocked.Increment(ref requests);
            return Task.FromResult(uri.AbsolutePath == "/1.png" ? "404 Not Found" : null);
        });

        Assert.That(requests, Is.EqualTo(2), "Every address is requested once");
        Assert.That(findings.Select(finding => (finding.RuleId, finding.Details)), Is.EqualTo(new[] { ("I02", "404 Not Found"), ("I02", "404 Not Found") }));
    }

    [Test]
    public void MediaDuration_IsRead()
    {
        using var archive = ZipFile.OpenRead(TestEnvironment.DemoPackage);

        TimeSpan? getDuration(string name)
        {
            using var stream = archive.GetEntry(name)!.Open();
            return MediaDuration.TryGet(stream, name);
        }

        Assert.That(getDuration("Audio/sample-3s.mp3")?.TotalSeconds, Is.EqualTo(3.2).Within(0.2));
        Assert.That(getDuration("Video/Big_Buck_Bunny_1080_10s_1MB.mp4")?.TotalSeconds, Is.EqualTo(10).Within(0.1));
        Assert.That(MediaDuration.TryGet(new MemoryStream(CreateOpus(90)), "1.opus"), Is.EqualTo(TimeSpan.FromSeconds(90)));
        Assert.That(MediaDuration.TryGet(new MemoryStream([1, 2, 3]), "1.mp3"), Is.Null);
        Assert.That(MediaDuration.TryGet(new MemoryStream(new byte[100]), "1.mp4"), Is.Null);
        Assert.That(MediaDuration.TryGet(new MemoryStream(), "1.opus"), Is.Null);
    }

    [TestCase("что?.png", "что_.png")]
    [TestCase("100%.png", "100.png")]
    [TestCase("photo.jpg_large", "photo.jpg")]
    [TestCase("photo.jpeg@webp", "photo.jpeg")]
    [TestCase("файл.png.", "файл.png")]
    [TestCase("файл.рисунок", null)]
    [TestCase("файл.png", null)]
    public void FileName_IsCorrected(string name, string? expected) =>
        Assert.That(MediaNames.TryGetPortableName(name, CollectionNames.ImagesStorageName), Is.EqualTo(expected));
}
