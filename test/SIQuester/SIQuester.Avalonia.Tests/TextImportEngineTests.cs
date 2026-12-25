using NUnit.Framework;
using QTxtConverter;
using SIPackages;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views.Workspaces.TextImport;
using System.Text;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Reading of text files without the user interface.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class TextImportEngineTests
{
    private static readonly Dictionary<int, NumberDecision> NoDecisions = [];

    /// <summary>
    /// Text in the "СНС" format of the original editor.
    /// </summary>
    internal static string CreateSnsText(int themes = 3, int questions = 5)
    {
        var text = new StringBuilder("Чемпионат\n\nРаунд 1\n\nТема: Т1\nАвтор: Иван Петров\n");

        for (var t = 1; t <= themes; t++)
        {
            if (t > 1)
            {
                text.Append($"\n\nТема: Т{t}\n");
            }

            for (var q = 1; q <= questions; q++)
            {
                text.Append($"{q * 10}.\nТекст {t}-{q}\n\nОтвет: О{t}{q}\n");
            }
        }

        return text.ToString();
    }

    private static string Describe(SplitResult result) => result.Problem is { } problem
        ? $"{problem.Found} вместо {problem.Expected?.ToString() ?? "новой темы"} в {problem.Position}"
        : string.Join(" | ", result.Groups.Skip(1).Select(group => string.Join(",", group.Select(fragment => fragment.Price))));

    /// <summary>
    /// Reads the text by detected templates and describes the package: one line for a theme and one line for a question.
    /// </summary>
    private static string[] Import(string text, bool isStandardLogic = true, TemplateSet? templates = null)
    {
        var split = TextSplitter.Split(text, NoDecisions);
        Assert.That(split.Problem, Is.Null);
        templates ??= TemplateDetector.Detect(split.Groups, isStandardLogic);
        TestContext.Out.WriteLine(string.Join("\n", templates.Variants.Select(item => $"{item.Key}: {string.Join(" || ", item.Value)}".Replace("\n", "⏎"))));

        var reader = new FragmentReader(templates, split.Groups.Count);
        var groups = split.Groups.Select((group, index) => (IReadOnlyList<ReadFragment>)[.. group.Select((fragment, position) =>
        {
            var match = reader.Read(index, position == group.Count - 1, fragment.Text);
            Assert.That(match.IsSuccess, Is.True, $"Fragment is not read: {fragment.Text}\nMissing: {match.Unused.FirstOrDefault()}");
            return new ReadFragment(fragment, match);
        })]).ToArray();

        var document = SIDocument.Create("", "");
        TextPackageBuilder.Fill(document.Package, groups, isStandardLogic, split.IsOrdinal ? 100 : 1);
        return ImportTextPage.Describe(document.Package);
    }

    #region Splitting

    [TestCase("Пакет\n10. а\n20. б\n30. в\n\nТема\n10. а\n20. б\n30. в\n40. г\n50. д", "10,20,30 | 10,20,30,40,50", TestName = "Themes_CanHaveDifferentLength")]
    [TestCase("10. а\n20. б\nТема\n10. а\n20. б", "10,20 | 10,20", TestName = "Theme_CanHaveTwoQuestions")]
    [TestCase("100. а\n200. б\n300. в\nТ\n200. а\n400. б\n600. в\nТ\n300. а\n600. б\n900. в", "100,200,300 | 200,400,600 | 300,600,900", TestName = "Rounds_HaveDifferentPrices")]
    [TestCase("10. а\n1980 год\n20. б\n30. в\n2010 год\n\nТ\n10. а\n20. б\n30. в", "10,20,30 | 10,20,30", TestName = "Years_AreNotPrices")]
    [TestCase("10. На борту\n20 человек\n20. б\n30. в", "10,20,30", TestName = "NumberInsideText_DoesNotReplacePrice")]
    [TestCase("100 вопросов\n  10) а\n  20) б\n  30) в", "10,20,30", TestName = "Indents_AreAllowed")]
    [TestCase("10 баллов\nа\n20 баллов\nб\n30 баллов\nв", "10,20,30", TestName = "Points_AreAllowed")]
    [TestCase("Т\n1. а\n2. б\n3. в\nТ\n1. а\n2. б", "1,2,3 | 1,2", TestName = "OrdinalNumbers_AreUsed_WhenThereAreNoPrices")]
    [TestCase("просто текст\nбез вопросов", "", TestName = "TextWithoutQuestions_HasOnlyHeader")]
    public void Text_IsSplit(string text, string expected) => Assert.That(Describe(TextSplitter.Split(text, NoDecisions)), Is.EqualTo(expected));

    [Test]
    public void NumberingProblem_IsReportedExactlyWhereItIs()
    {
        const string Text = "Т\n10. а\n20. б\n35. в\n40. г\n50. д\nТ\n10. а\n20. б\n30. в";
        var problem = TextSplitter.Split(Text, NoDecisions).Problem!;
        Assert.That(problem, Is.EqualTo(new NumberingProblem(Text.IndexOf("40", StringComparison.Ordinal), 2, 40, 30)));

        Assert.That(Describe(TextSplitter.Split(Text.Replace("35.", "30."), NoDecisions)), Is.EqualTo("10,20,30,40,50 | 10,20,30"));

        // The user can accept the number as it is or tell that it is a part of a text
        Assert.That(Describe(TextSplitter.Split(Text, new Dictionary<int, NumberDecision> { [problem.Position] = NumberDecision.Price })), Is.EqualTo("10,20,40,50 | 10,20,30"));
        Assert.That(Describe(TextSplitter.Split("10. а\n20. б\n20. в\n30. г\n40. д", NoDecisions)), Is.EqualTo("20 вместо 30 в 12"));
        Assert.That(Describe(TextSplitter.Split("10. а\n20. б\n20. в\n30. г\n40. д", new Dictionary<int, NumberDecision> { [12] = NumberDecision.Text })), Is.EqualTo("10,20,30,40"));
    }

    [Test]
    public void SingleQuestion_CanBeAccepted()
    {
        const string Text = "10. а\n20. б\n30. в\nФинал\n10. а";
        var problem = TextSplitter.Split(Text, NoDecisions).Problem!;
        Assert.That(problem.Found, Is.EqualTo(10));
        Assert.That(Describe(TextSplitter.Split(Text, new Dictionary<int, NumberDecision> { [problem.Position] = NumberDecision.Price })), Is.EqualTo("10,20,30 | 10"));
    }

    #endregion

    #region Templates

    [TestCase("{Ответ", "Не закрыта скобка {", 0)]
    [TestCase("Текст [Ответ", "Не закрыта скобка [", 6)]
    [TestCase("а]", "Лишняя скобка ]", 1)]
    [TestCase("а {Цвет}", "Неизвестный объект {Цвет}", 2)]
    public void WrongTemplate_IsExplained(string template, string message, int position)
    {
        var exc = Assert.Throws<TemplateFormatException>(() => TemplateNotation.Parse(template, TextObjects.Get(TemplateKind.Question)))!;
        Assert.That(exc.Message, Does.StartWith(message));
        Assert.That(exc.Position, Is.EqualTo(position));
    }

    [Test]
    public void Template_IsWrittenAsItWasRead()
    {
        const string Template = "\n{Стоимость}. {Вопрос}\nОтвет \\[1\\]: {Ответ}[\nИсточник: {Источник}]";
        Assert.That(TemplateNotation.Format(TemplateNotation.Parse(Template, TextObjects.Get(TemplateKind.Question))), Is.EqualTo(Template));
        Assert.That(TemplateNotation.Parse("\r\n{ОТВЕТ}\r\n", TextObjects.Get(TemplateKind.Question)), Has.Count.EqualTo(3));
    }

    private static FragmentMatch Read(string template, string text) =>
        new FragmentPattern(new PatternPart([TemplateNotation.Parse(template, TextObjects.Get(TemplateKind.Question))])).Match(text);

    [Test]
    public void UnimportantDifferences_AreIgnored()
    {
        var match = Read("\n{Стоимость}. {Вопрос}\nЗачёт - {Ответ}", "\n\n 100 .Кто?\n  ЗАЧЕТ — Пушкин \n");
        Assert.That(match.IsSuccess, Is.True);
        Assert.That(match.Objects.Select(found => $"{found.Object.Name}={found.Value}"), Is.EqualTo(new[] { "Стоимость=100", "Вопрос=Кто?", "Ответ=Пушкин" }));
    }

    [Test]
    public void OptionalFragments_CanHaveAnyOrder()
    {
        var match = Read(
            "\n{Стоимость}. {Вопрос}\nОтвет: {Ответ}[\nКомментарий: {Комментарий}][\nИсточник: {Источник}]",
            "\n10. Вопрос\nв две строки\nОтвет: да\nИсточник: книга\nКомментарий: первый\nабзац\nИсточник: сайт");

        Assert.That(match.Get(TextObjects.Question), Is.EqualTo("Вопрос\nв две строки"));
        Assert.That(match.Get(TextObjects.Answer), Is.EqualTo("да"));
        Assert.That(match.Get(TextObjects.QuestionComment), Is.EqualTo("первый\nабзац"));
        Assert.That(match.GetAll(TextObjects.QuestionSource), Is.EqualTo(new[] { "книга", "сайт" }));
    }

    [Test]
    public void ReadingProblem_IsExplained()
    {
        const string Template = "\n{Стоимость}.\n{Вопрос}\nОтвет: {Ответ}[\nИсточник: {Источник}]";

        var match = Read(Template, "\n20.\nТекст 2-2\n\nОтв: О22");
        Assert.That(match.IsSuccess, Is.False);
        Assert.That(match.Unused[0], Is.TypeOf<LiteralElement>().With.Property(nameof(LiteralElement.Text)).EqualTo("Ответ: "));
        Assert.That(TemplateNotation.Format(match.Unused), Is.EqualTo("Ответ: {Ответ}[\nИсточник: {Источник}]"));
        Assert.That(match.Objects.Select(found => found.Value), Is.EqualTo(new[] { "20", "Текст 2-2" }));
        Assert.That(match.Position, Is.EqualTo("\n20.\nТекст 2-2\n\n".Length));

        // There are no line breaks at all: the question takes the rest of the text
        match = Read(Template, "\n20.\nТекст без ответа");
        Assert.That(match.Unused[0], Is.TypeOf<LineElement>());
        Assert.That(match.Objects[^1].Value, Is.EqualTo("Текст без ответа"));
    }

    [Test]
    public void AmbiguousTemplate_DoesNotHang()
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var text = "\n10. " + string.Concat(Enumerable.Repeat("слово и ещё слово, ", 400));
        Assert.That(Read("\n{Стоимость}.{Вопрос}{Мусор}{Ответ}{Мусор}{Комментарий}Конец", text).IsSuccess, Is.False);
        Assert.That(watch.Elapsed, Is.LessThan(TimeSpan.FromSeconds(20)));
    }

    #endregion

    #region Reading

    [Test]
    public void SnsFormat_GivesSameResultAsOriginalEngine()
    {
        var text = CreateSnsText();

        var converter = new QConverter();
        var parts = converter.ExtractQuestions(text)!;
        SIDocument original = null!;
        Assert.That(converter.ReadFile(parts, QConverter.GetSnsTemplates(parts, true), ref original, false, "", "", "Коллекция тем", out var themeCount), Is.True);
        Assert.That(themeCount, Is.EqualTo(3));

        Assert.That(Import(text, templates: TemplateSet.Sns), Is.EqualTo(ImportTextPage.Describe(original.Package)));
        Assert.That(Import(text), Is.EqualTo(ImportTextPage.Describe(original.Package)), "Detected templates must give the same package");
    }

    [Test]
    public void SnsFormat_SeparatesCommentsAndSources()
    {
        // In the original editor they stay inside the answer
        var text = CreateSnsText(1, 3).Replace("Ответ: О11\n", "Ответ: О11\nКомментарий: пояснение\nИсточник: книга\n");
        Assert.That(Import(text, templates: TemplateSet.Sns)[1], Is.EqualTo("10: Текст 1-1 = О11 ^Книга #Пояснение"));
    }

    [Test]
    public void SimpleFormat_IsDetected()
    {
        const string Text = """
            Мой пакет

            Кино
            100. кто снял «Титаник»?
            Ответ: Джеймс Кэмерон.
            Зачёт: Кэмерон; James Cameron
            200. В каком году вышел фильм «Аватар»?
            Ответ: 2009
            Источники: Википедия
            300. Назовите фильм.
            Ответ: Гладиатор

            Музыка
            (все ответы - инструменты)
            100. Шесть струн
            Ответ: гитара
            200. Клавиши
            Ответ: рояль
            или пианино
            """;

        Assert.That(Import(Text), Is.EqualTo(new[]
        {
            "[Коллекция тем] Кино",
            "100: Кто снял «Титаник»? = Джеймс Кэмерон / Кэмерон / James Cameron",
            "200: В каком году вышел фильм «Аватар»? = 2009 ^Википедия",
            "300: Назовите фильм = Гладиатор",
            "[Коллекция тем] Музыка #Все ответы - инструменты",
            "100: Шесть струн = Гитара",
            "200: Клавиши = Рояль\nили пианино",
        }));
    }

    [Test]
    public void RoundsAndNumberedThemes_AreDetected()
    {
        const string Text = """
            Турнир
            Ведущий: Анна

            1 раунд

            Тема 1. Реки
            100) Течёт в Каире
            Ответ - Нил
            200) Течёт в Лондоне
            Ответ - Темза

            Интересный факт о Темзе.

            Тема 2. Горы
            100) Самая высокая
            Ответ - Эверест
            200) Самая высокая в Европе
            Ответ - Эльбрус

            2 раунд

            Тема 3. Моря
            200) Самое солёное
            Ответ - Мёртвое
            400) Без берегов
            Ответ - Саргассово
            """;

        Assert.That(Import(Text), Is.EqualTo(new[]
        {
            "[1 раунд] Реки",
            "100: Течёт в Каире = Нил",
            "200: Течёт в Лондоне = Темза.\n\nИнтересный факт о Темзе".Replace("Темза.", "Темза"),
            "[1 раунд] Горы",
            "100: Самая высокая = Эверест",
            "200: Самая высокая в Европе = Эльбрус",
            "[2 раунд] Моря",
            "200: Самое солёное = Мёртвое",
            "400: Без берегов = Саргассово",
        }));
    }

    [TestCase("Раунд 1\n\nКино\n", "", "[Раунд 1] Кино", TestName = "RoundName_CanBeFirst")]
    [TestCase("Кубок\nгорода\n\nПервый тур\n\nКино\n", "Кубок\nгорода", "[Первый тур] Кино", TestName = "PackageText_IsBeforeRound")]
    [TestCase("Кубок города\n\nКино\n", "Кубок города", "[Коллекция тем] Кино", TestName = "PackageText_IsBeforeTheme")]
    [TestCase("Кино\n", "", "[Коллекция тем] Кино", TestName = "ThemeName_CanBeFirst")]
    [TestCase("", "", "[Коллекция тем] ", TestName = "Header_CanBeAbsent")]
    public void Header_IsRead(string header, string comments, string theme)
    {
        const string Questions = "100. Вопрос\nОтвет: да\n200. Вопрос\nОтвет: нет";
        var split = TextSplitter.Split(header + Questions + "\n\nРаунд 2\n\nМузыка\n" + Questions, NoDecisions);
        var reader = new FragmentReader(TemplateDetector.Detect(split.Groups, true), split.Groups.Count);
        var package = SIDocument.Create("", "").Package;

        TextPackageBuilder.Fill(
            package,
            [.. split.Groups.Select((group, index) => (IReadOnlyList<ReadFragment>)[.. group.Select((fragment, position) => new ReadFragment(fragment, reader.Read(index, position == group.Count - 1, fragment.Text)))])],
            true,
            1);

        Assert.That(package.Info.Comments.Text, Is.EqualTo(comments));
        Assert.That(ImportTextPage.Describe(package).Where(line => line.StartsWith('[')), Is.EqualTo(new[] { theme, "[Раунд 2] Музыка" }));
    }

    [TestCase("Т1\n10. Столица Франции (Париж)\n20. Столица Италии (Рим)\n30. Столица Польши (Варшава)", TestName = "AnswerInBrackets_IsDetected")]
    [TestCase("Т1\n10. Столица Франции\nПариж\n20. Столица Италии\nРим\n30. Столица Польши\nВаршава", TestName = "AnswerOnLastLine_IsDetected")]
    [TestCase("Т1\n10. Столица Франции Ответ: Париж\n20. Столица Италии Ответ: Рим\n30. Столица Польши Ответ: Варшава", TestName = "AnswerInSameLine_IsDetected")]
    [TestCase("Т1\n10 баллов\nСтолица Франции\nО: Париж\n20 баллов\nСтолица Италии\nО: Рим\n30 баллов\nСтолица Польши\nО: Варшава", TestName = "PointsAndShortMark_AreDetected")]
    [TestCase("Т1\n10. Столица Франции\nОтвет: Париж\n20) Столица Италии\nОтв. Рим\n30. Столица Польши\nОтвет: Варшава", TestName = "DifferentFormats_AreDetected")]
    [TestCase("Т1\n10 - Столица Франции - Париж\n20 — Столица Италии — Рим\n30 - Столица Польши - Варшава", TestName = "SingleLine_IsDetected")]
    [TestCase("Т1\n10\nВопрос: Столица Франции\nОтвет: Париж\n20\nВопрос: Столица Италии\nОтвет: Рим\n30\nВопрос: Столица Польши\nОтвет: Варшава", TestName = "QuestionMark_IsDetected")]
    public void QuestionFormat_IsDetected(string text) => Assert.That(Import(text), Is.EqualTo(new[]
    {
        "[Коллекция тем] Т1",
        "10: Столица Франции = Париж",
        "20: Столица Италии = Рим",
        "30: Столица Польши = Варшава",
    }));

    [Test]
    public void SeparatorInsideQuestion_IsNotConfusedWithAnswer()
    {
        Assert.That(
            Import("Т1\n10. Столица Франции (на 2020 год) (Париж)\n20. Столица Италии (Рим)\n30. Столица Польши (Варшава)"),
            Has.Some.EqualTo("10: Столица Франции (на 2020 год) = Париж"));

        Assert.That(
            Import("Т1\n10. Город - порт - на Неве - Санкт-Петербург\n20. Столица Италии - Рим\n30. Ростов-на-Дону: река - Дон"),
            Is.EqualTo(new[] { "[Коллекция тем] Т1", "10: Город - порт - на Неве = Санкт-Петербург", "20: Столица Италии = Рим", "30: Ростов-на-Дону: река = Дон" }));
    }

    [Test]
    public void QuotedTheme_IsDetected() => Assert.That(
        Import("Тема «Столицы»\n10. Франция\nОтвет: Париж\n20. Италия\nОтвет: Рим\nТема «Реки»\n10. Египет\nОтвет: Нил\n20. Англия\nОтвет: Темза"),
        Has.Some.EqualTo("[Коллекция тем] Столицы").And.Some.EqualTo("[Коллекция тем] Реки"));

    [Test]
    public void OrdinalNumbers_AreMultiplied() => Assert.That(
        Import("Т1\n1. Столица Франции\nОтвет: Париж\n2. Столица Италии\nОтвет: Рим\n3. Столица Польши\nОтвет: Варшава"),
        Has.Some.EqualTo("300: Столица Польши = Варшава"));

    [Test]
    public void SeparateAnswers_AreDetected()
    {
        const string Text = """
            Пакет

            Тема: Столицы
            10. Франция
            20. Италия
            Ответы:
            10. Париж
            20. Рим
            Комментарий: вечный город

            Тема: Реки
            10. Египет
            20. Англия
            Ответы:
            10. Нил
            20. Темза
            """;

        Assert.That(TemplateDetector.HasSeparateAnswers(TextSplitter.Split(Text, NoDecisions).Groups), Is.True);
        Assert.That(TemplateDetector.HasSeparateAnswers(TextSplitter.Split(CreateSnsText(), NoDecisions).Groups), Is.False);

        Assert.That(Import(Text, false), Is.EqualTo(new[]
        {
            "[Коллекция тем] Столицы",
            "10: Франция = Париж",
            "20: Италия = Рим #Вечный город",
            "[Коллекция тем] Реки",
            "10: Египет = Нил",
            "20: Англия = Темза",
        }));
    }

    [Test]
    public void LargeText_IsReadQuickly()
    {
        var text = CreateSnsText(400);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        Assert.That(Import(text), Has.Length.EqualTo(400 * 6));
        TestContext.Out.WriteLine(watch.Elapsed);
        Assert.That(watch.Elapsed, Is.LessThan(TimeSpan.FromSeconds(10)));
    }

    #endregion
}
