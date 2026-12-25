using Avalonia.Headless.NUnit;
using NUnit.Framework;
using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Services.Export;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views.Dialogs;
using SIQuester.Model;
using SIQuester.ViewModel;
using SkiaSharp;
using System.IO.Compression;
using System.Text;
using System.Xml.Linq;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Export of the package text.
/// </summary>
internal sealed class ExportTests
{
    /// <summary>
    /// Text created by the original editor from <see cref="CreateReferenceDocument" />.
    /// </summary>
    private const string OriginalDinabankText = """
        Тестовый «пакет»
        Автор: Иван Петров.
        Источники: Википедия, https://example.com/x.
        Комментарии: комментарий к пакету

        1-й раунд

        Автор: Автор раунда.
        Тема 1. КИНО.
        Источник: Источник темы.
        Комментарии: комментарий темы

        100. этот очень длинный вопрос нужен для того, чтобы проверить перенос строк на семьдесят третьем символе — вот так…
        Ответ: Ответ 1, второй ответ, третий ответ.
        Автор: Автор вопроса.
        Источник: книга.
        Комментарии: комментарий к вопросу
        200. вопрос номер 2
        вторая строка.
        Ответ: Ответ 2.
        300. вопрос номер 3
        вторая строка.
        Ответ: Ответ 3.
        400. вопрос номер 4
        вторая строка.
        Ответ: Ответ 4.
        500. вопрос номер 5
        вторая строка.
        Ответ: Ответ 5.
        600. вопрос номер 6
        вторая строка.
        Ответ: Ответ 6.

        Финал

        Автор: Автор раунда.
        Тема 1. КИНО.
        Источник: Источник темы.
        Комментарии: комментарий темы

        0. этот очень длинный вопрос нужен для того, чтобы проверить перенос строк на семьдесят третьем символе — вот так…
        Ответ: Ответ 1, второй ответ, третий ответ.
        Автор: Автор вопроса.
        Источник: книга.
        Комментарии: комментарий к вопросу

        """;

    /// <inheritdoc cref="OriginalDinabankText" />
    private const string OriginalDatabaseText = """
        Чемпионат:
        Тестовый "пакет".

        Инфо:
        Иван Петров

        Википедия
        https://example.com/x

        Комментарий к пакету.

        Тур:
        1-й раунд

        Автор:
        Автор раунда

        Вопрос 1:
        Кино.
           (Комментарий темы)
           1. Этот очень длинный вопрос нужен для того, чтобы проверить перенос
        строк на семьдесят третьем символе - вот так...
           2. Вопрос номер 2
        вторая строка.
           3. Вопрос номер 3
        вторая строка.
           4. Вопрос номер 4
        вторая строка.
           5. Вопрос номер 5
        вторая строка.
           Резерв. Вопрос номер 6
        вторая строка.

        Ответ:
           1. Ответ 1 Зачёт: Второй ответ, Третий ответ (Комментарий к вопросу).
           2. Ответ 2.
           3. Ответ 3.
           4. Ответ 4.
           5. Ответ 5.
           Резерв. Ответ 6.

        Источник:
           1. книга.

        Автор:
        Автор вопроса

        Источник:
        Источник темы

        Тур:
        Финал (ФИНАЛ)

        Автор:
        Автор раунда

        Вопрос 1:
        Кино.
           (Комментарий темы)
           1. Этот очень длинный вопрос нужен для того, чтобы проверить перенос
        строк на семьдесят третьем символе - вот так...

        Ответ:
           1. Ответ 1 Зачёт: Второй ответ, Третий ответ (Комментарий к вопросу).

        Источник:
           1. книга.

        Автор:
        Автор вопроса

        Источник:
        Источник темы


        """;

    private static SIDocument CreateReferenceDocument()
    {
        var document = SIDocument.Create("Тестовый «пакет»", "Иван Петров");
        var package = document.Package;
        package.Info.Sources.Add("Википедия");
        package.Info.Sources.Add("https://example.com/x");
        package.Info.Comments.Text = "комментарий к пакету";

        foreach (var (name, type, count) in new[] { ("1-й раунд", RoundTypes.Standart, 6), ("Финал", RoundTypes.Final, 1) })
        {
            var round = new Round { Name = name, Type = type };
            round.Info.Authors.Add("Автор раунда");
            var theme = new Theme { Name = "кино" };
            theme.Info.Sources.Add("Источник темы");
            theme.Info.Comments.Text = "комментарий темы";

            for (var i = 1; i <= count; i++)
            {
                var text = i == 1
                    ? "этот очень длинный вопрос нужен для того, чтобы проверить перенос строк на семьдесят третьем символе — вот так…"
                    : $"вопрос номер {i}\nвторая строка";

                var question = TestPackages.CreateQuestion(type == RoundTypes.Final ? 0 : i * 100, text, $"ответ {i}");

                if (i == 1)
                {
                    question.Right.Add("второй ответ");
                    question.Right.Add("третий ответ");
                    question.Info.Authors.Add("Автор вопроса");
                    question.Info.Sources.Add("книга");
                    question.Info.Comments.Text = "комментарий к вопросу";
                }

                theme.Questions.Add(question);
            }

            round.Themes.Add(theme);
            package.Rounds.Add(round);
        }

        return document;
    }

    [AvaloniaTest]
    public void Texts_AreTheSameAsInTheOriginalEditor()
    {
        using var document = CreateReferenceDocument();

        Assert.That(QuestionTextBuilder.BuildText(document, ExportFormats.Dinabank).ToString(), Is.EqualTo(OriginalDinabankText.ReplaceLineEndings("\n")));
        Assert.That(QuestionTextBuilder.BuildText(document, ExportFormats.Db).ToString(), Is.EqualTo(OriginalDatabaseText.ReplaceLineEndings("\n")));
    }

    [AvaloniaTest]
    public async Task DetailedText_DescribesQuestionsWithoutText()
    {
        using var host = await AppHost.StartAsync(TestEnvironment.CopyPackage(TestEnvironment.DemoPackage));
        var document = host.Document.Document;
        var question = document.Package.Rounds[0].Themes[0].Questions[0];
        question.Wrong.Add("неверно");
        question.Info.ShowmanComments = new Comments { Text = "Читать медленно" };

        // Formats of the original contain texts and answers only
        var usualText = QuestionTextBuilder.BuildText(document, ExportFormats.Dinabank).ToString();
        Assert.That(usualText, Does.Contain("\n1200. \nОтвет: Несколько изображений на экране.\n"));

        var text = QuestionTextBuilder.BuildText(document, ExportFormats.Dinabank, true).ToString();

        Assert.Multiple(() =>
        {
            Assert.That(text, Does.Contain("100. Это текст вопроса.\nОтвет: А это правильный ответ.\nНеправильные ответы: Неверно.\nКомментарии: "));
            Assert.That(text, Does.Contain("Комментарии ведущему: Читать медленно\n"));
            Assert.That(text, Does.Contain("300. [С секретом. Тема: Новая тема. Стоимость: 2000. Режим передачи: "));
            Assert.That(text, Does.Match(@"\n1200\. \[Изображение: [^,\]]+, [^,\]]+, [^,\]]+, [^,\]]+\]\nОтвет: Несколько изображений на экране\.\n"));
            Assert.That(text, Does.Match(@"Ответ: Текстовый ответ тоже стоит задать для проверки компьютером\. \[Изображение: [^\]]+\]\n"));
            Assert.That(text, Does.Contain("Вопрос с вариантами ответа.\nA. Вариант 1\nB. Вариант 2\nC. Вариант 3\nD. Вариант 4\nОтвет: C.\n"));
        });

        text = QuestionTextBuilder.BuildText(document, ExportFormats.Db, true).ToString().ReplaceLineEndings(" ");

        Assert.Multiple(() =>
        {
            Assert.That(text, Does.Contain("A. Вариант 1. B. Вариант 2. C. Вариант 3. D. Вариант 4."));
            Assert.That(text, Does.Contain("[Изображение: "));
            Assert.That(text, Does.Contain("1. А это правильный ответ Неправильные ответы: Неверно Комментарии ведущему: Читать медленно (Это комментарий к вопросу"));
        });
    }

    [Test]
    public void DatabaseLines_AreWrapped_ButWordsAreNotBroken()
    {
        var word = new string('а', 80);

        Assert.Multiple(() =>
        {
            Assert.That(DatabaseTextWriter.Wrap(new string('а', 72)), Is.EqualTo(new[] { new string('а', 72) }));
            Assert.That(DatabaseTextWriter.Wrap($"один {word} два"), Is.EqualTo(new[] { "один", word, "два" }));
            Assert.That(DatabaseTextWriter.Wrap($"   1. {word} два"), Is.EqualTo(new[] { $"   1. {word}", "два" }), "The number must not be left alone");
            Assert.That(DatabaseTextWriter.Wrap($"   Резерв. {word}"), Is.EqualTo(new[] { $"   Резерв. {word}" }));
            Assert.That(DatabaseTextWriter.Wrap(string.Join(' ', Enumerable.Repeat("слово", 40))).All(line => line.Length <= 72), Is.True);
        });
    }

    /// <summary>
    /// Exports the document through the shared view model.
    /// </summary>
    private static async Task<string> ExportAsync(QDocument document, int formatIndex, string extension, Encoding? encoding = null)
    {
        var fileName = Path.Combine(TestEnvironment.CreateFolder(), $"Экспорт.{extension}");
        await new ExportViewModel(document, ExportFormats.Dinabank).ExportAsync(fileName, formatIndex, encoding ?? Encoding.UTF8);
        Assert.That(new FileInfo(fileName).Length, Is.GreaterThan(100));
        return fileName;
    }

    /// <summary>
    /// Opens a package which contains characters with a special meaning in the export formats.
    /// </summary>
    private static async Task<AppHost> StartWithSpecialCharactersAsync()
    {
        var host = await AppHost.StartAsync(TestPackages.CreateSimple());
        host.Document.Package.Model.Name = "Кино <&> \"сцена\"";
        var question = host.Document.Package.Rounds[0].Themes[0].Questions[0].Model;
        question.Parameters[QuestionParameterNames.Question].ContentValue![0].Value = @"Что такое {a < b & c}\d€ → 日本?";
        return host;
    }

    [AvaloniaTest]
    public async Task Html_IsEscaped()
    {
        using var host = await StartWithSpecialCharactersAsync();
        var html = await File.ReadAllTextAsync(await ExportAsync(host.Document, 2, "html"));

        Assert.That(html, Does.StartWith("<!DOCTYPE html><html><head><meta charset=\"utf-8\"><title>Кино &lt;&amp;&gt; &quot;сцена&quot;</title>"));
        Assert.That(html, Does.Contain(@"<br>100. Что такое {a &lt; b &amp; c}\d€ → 日本?<br>Ответ: R1T1Q1."));
        Assert.That(html, Does.EndWith("</body></html>"));
    }

    [AvaloniaTest]
    public async Task Rtf_IsEscaped_AndKeepsAllCharacters()
    {
        using var host = await StartWithSpecialCharactersAsync();
        var rtf = await File.ReadAllTextAsync(await ExportAsync(host.Document, 4, "rtf"), Encoding.GetEncoding(1251));

        Assert.That(rtf, Does.StartWith(@"{\rtf1\ansi\ansicpg1251"));
        Assert.That(rtf, Does.Contain(@"\par 100. Что такое \{a < b & c\}\\d€ \u8594? \u26085?\u26412??\par Ответ: R1T1Q1."));
        Assert.That(rtf.Count(c => c == '{') - rtf.Split(@"\{").Length, Is.EqualTo(rtf.Count(c => c == '}') - rtf.Split(@"\}").Length), "Groups must be closed");
    }

    [AvaloniaTest]
    public async Task Docx_IsValid()
    {
        using var host = await StartWithSpecialCharactersAsync();
        using var archive = ZipFile.OpenRead(await ExportAsync(host.Document, 3, "docx"));
        Assert.That(archive.Entries.Select(entry => entry.FullName), Is.EquivalentTo(new[] { "[Content_Types].xml", "_rels/.rels", "docProps/core.xml", "word/document.xml" }));

        using var stream = archive.GetEntry("word/document.xml")!.Open();
        var body = XDocument.Load(stream).Root!.Elements().Single();
        XNamespace w = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";

        // The original writes texts inside run properties, such documents are damaged
        Assert.That(body.Descendants(w + "t").All(text => text.Parent!.Name == w + "r" && text.Parent.Parent!.Name == w + "p"), Is.True);
        Assert.That(body.Descendants(w + "rPr").Descendants(w + "t"), Is.Empty);

        var lines = body.Elements(w + "p").Select(paragraph => string.Concat(paragraph.Descendants(w + "t").Select(text => text.Value))).ToArray();
        Assert.That(lines, Is.EqualTo(QuestionTextBuilder.BuildText(host.Document.Document, ExportFormats.Dinabank).Lines));
        Assert.That(lines, Does.Contain(@"100. Что такое {a < b & c}\d€ → 日本?"));
    }

    [AvaloniaTest]
    public async Task Text_IsSavedInSelectedEncoding()
    {
        using var host = await AppHost.StartAsync(TestPackages.CreateSimple());
        var expected = QuestionTextBuilder.BuildText(host.Document.Document, ExportFormats.Dinabank).ToString().Replace("\n", "\r\n");

        foreach (var (codePage, title) in ExportOptionsDialog.Encodings)
        {
            var encoding = Encoding.GetEncoding(codePage);
            var bytes = await File.ReadAllBytesAsync(await ExportAsync(host.Document, 1, "txt", encoding));
            var text = encoding.GetString(bytes).TrimStart('\uFEFF');

            Assert.That(text, Is.EqualTo(expected), title);
            Assert.That(text, Does.Contain("Тестовый пакет").And.Contain("Вопрос 1-1-1"));
        }
    }

    [AvaloniaTest]
    public async Task Pdf_HasPages_AndSelectableRussianText()
    {
        using var host = await AppHost.StartAsync(TestPackages.CreateSimple(rounds: 2, themes: 3, questions: 5));
        var question = host.Document.Package.Rounds[0].Themes[0].Questions[0].Model;
        question.Parameters[QuestionParameterNames.Question].ContentValue![0].Value = $"Начало {string.Join(' ', Enumerable.Repeat("длинного", 30))} текста, ёЁ «№» — 日本";
        var fileName = await ExportAsync(host.Document, 5, "pdf");

        Assert.That(Encoding.ASCII.GetString(await File.ReadAllBytesAsync(fileName), 0, 5), Is.EqualTo("%PDF-"));

        var pages = PdfText.GetPages(fileName);
        Assert.That(pages, Has.Length.EqualTo(2));
        Assert.That(pages[0], Does.StartWith("Тестовый пакет\nАвтор: Автор.\n"));
        Assert.That(pages[0], Does.Contain("ёЁ «№» — "));
        Assert.That(pages[0], Does.Contain("本"), "Characters which are absent in the main font are taken from other fonts");
        Assert.That(pages[0], Does.Contain("\nСтр. 1 из 2\n").And.Contain("Тестовый пакет\n"));
        Assert.That(pages[1], Does.Contain("Ответ: R2T3Q5.").And.Contain("Стр. 2 из 2"));

        // Long texts are wrapped, not cut
        Assert.That(pages[0].Split("длинного").Length - 1, Is.EqualTo(30));
        Assert.That(pages[0].Split('\n').Max(line => line.Length), Is.LessThan(110));
    }

    [AvaloniaTest]
    public async Task Media_IsExportedTogetherWithTheText_IncludingUnsavedFiles()
    {
        using var host = await AppHost.StartAsync(TestEnvironment.CopyPackage(TestEnvironment.DemoPackage));
        var document = host.Document;
        var question = document.Package.Rounds[0].Themes[1].Questions[2].Model;
        var savedName = question.GetContent().First(item => item.Type == ContentTypes.Image).Value;

        document.Images.AddFile(TestPackages.CreatePicture("новый кадр.png"));
        question.Parameters[QuestionParameterNames.Question].ContentValue!.Add(new ContentItem { Type = ContentTypes.Image, IsRef = true, Value = "новый кадр.png" });

        // A renamed file exists in the package under the old name
        var renamed = document.Audio.Files[0];
        renamed.Model.Name = "переименованный.mp3";

        var fileName = await ExportAsync(document, 1, "txt");
        var folder = Path.Combine(Path.GetDirectoryName(fileName)!, "Экспорт_Media");

        Assert.That(File.ReadAllBytes(Path.Combine(folder, "новый кадр.png")), Is.EqualTo(TestPackages.Picture));
        Assert.That(new FileInfo(Path.Combine(folder, savedName)).Length, Is.GreaterThan(1000));
        Assert.That(new FileInfo(Path.Combine(folder, "переименованный.mp3")).Length, Is.GreaterThan(1000));

        var names = document.Package.Rounds.SelectMany(round => round.Themes).SelectMany(theme => theme.Questions).SelectMany(item => item.Model.GetContent()).Where(item => item.IsRef).Select(item => item.Value).Distinct();
        Assert.That(Directory.GetFiles(folder).Select(Path.GetFileName), Is.EquivalentTo(names));
    }

    [AvaloniaTest]
    public async Task Table_ContainsAllThemes_AndLongTexts()
    {
        using var host = await AppHost.StartAsync(TestEnvironment.CopyPackage(TestEnvironment.DemoPackage));
        var package = host.Document.Package.Model;
        package.Rounds[1].Themes[0].Questions[0].Parameters[QuestionParameterNames.Question].ContentValue![0].Value = string.Join(' ', Enumerable.Range(1, 1500).Select(i => $"слово{i}"));
        package.Rounds.Add(new Round { Name = "Пустой раунд" });
        package.Rounds.Add(new Round { Name = "Раунд без вопросов", Themes = { new Theme { Name = "Тема без вопросов" } } });

        var fileName = Path.Combine(TestEnvironment.CreateFolder(), "table.pdf");
        await Task.Run(() => TableExporter.Export(host.Document.Document, fileName));

        var pages = PdfText.GetPages(fileName);
        var text = string.Join('\n', pages);

        Assert.That(pages, Has.Length.GreaterThan(3));
        Assert.That(text, Does.Contain("Тестовый пакет SIGame").And.Contain("1 (вопросы 1–7)").And.Contain("1 (вопросы 8–13)").And.Contain("Финал (продолжение)"));
        Assert.That(text, Does.Contain("С СЕКРЕТОМ").And.Contain("Стоимость: 2000").And.Contain("[Видео]").And.Contain("Тема без вопросов"));
        Assert.That(text, Does.Contain("A. Вариант 1").And.Not.Contain("selectionMode"));
        Assert.That(text, Does.Not.Contain("А это правильный ответ"), "Answers are not printed");

        for (var i = 1; i <= 1500; i++)
        {
            Assert.That(text, Does.Contain($"слово{i}"));
        }

        foreach (var theme in package.Rounds.SelectMany(round => round.Themes))
        {
            Assert.That(text.Replace('\n', ' '), Does.Contain(theme.Name));
        }
    }

    [AvaloniaTest]
    public async Task PackagePicture_HasTheOriginalLook()
    {
        using var host = await AppHost.StartAsync(TestEnvironment.CopyPackage(TestEnvironment.DemoPackage));
        AppSettings.Default.Theme = ThemeOption.Dark;
        var fileName = Path.Combine(TestEnvironment.CreateFolder(), "preview.png");
        PackagePreviewRenderer.Render(host.Document.Document, fileName);

        using var picture = SKBitmap.Decode(fileName);
        var scale = (int)PackagePreviewRenderer.Scale;

        // Two round cards of 420 pixels, a gap and margins
        Assert.That(picture.Width, Is.EqualTo(865 * scale));
        Assert.That(picture.GetPixel(1, 1), Is.EqualTo(SKColors.White), "The picture does not depend on the theme of the editor");
        Assert.That(picture.GetPixel(12 * scale, picture.Height - 12 * scale), Is.EqualTo(new SKColor(0xAD, 0xD8, 0xE6)));
        Assert.That(picture.GetPixel(432 * scale, picture.Height - 12 * scale), Is.EqualTo(SKColors.White));
        AppSettings.Default.Theme = ThemeOption.Light;

        // Nothing is cut off in packages with long names
        var package = host.Document.Package.Model;
        package.Name = string.Join(' ', Enumerable.Repeat("Длинное название", 12));
        package.Rounds.Clear();
        PackagePreviewRenderer.Render(host.Document.Document, fileName);
        using var emptyPicture = SKBitmap.Decode(fileName);
        Assert.That(emptyPicture.Width, Is.LessThanOrEqualTo(1200 * scale));
        Assert.That(emptyPicture.Height, Is.GreaterThan(150 * scale));
    }
}
