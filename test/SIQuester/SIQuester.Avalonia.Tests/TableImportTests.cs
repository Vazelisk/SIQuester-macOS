using NUnit.Framework;
using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Tools.Wizards;
using SIQuester.Mac.Tools.Wizards.Table;
using System.Text;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Reading and writing of packages as tables (without the user interface).
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class TableImportTests
{
    private static PackageDraft Import(string text, char delimiter = ';', params string[] files)
    {
        var rows = DelimitedText.Parse(text, delimiter);
        var headerRow = ColumnRecognizer.FindHeader(rows);
        var kinds = headerRow >= 0 ? ColumnRecognizer.RecognizeHeader(rows[headerRow]) : ColumnRecognizer.Guess(rows);
        return TableImporter.Import(rows, kinds, new TableImportOptions { HeaderRow = headerRow }, CreateLibrary(files));
    }

    private static MediaLibrary CreateLibrary(params string[] names)
    {
        var files = names.Select(name => new MediaFile($"C:/media/{name}", MediaFormats.TryGetContentType(name)!, 1000, name.Split('/')[..^1])).ToList();
        files.Sort(MediaFolderScanner.Compare);
        return new MediaLibrary(files);
    }

    private static Question GetQuestion(PackageDraft draft, int index = 0) => draft.Questions.ElementAt(index).Model;

    private static string[] GetMessages(PackageDraft draft) => [.. draft.Problems.Select(problem => problem.Message)];

    private static List<ContentItem> GetBody(Question question) => question.Parameters[QuestionParameterNames.Question].ContentValue!;

    #region Delimited text

    [Test]
    public void Cells_AreRead_WithQuotesAndLineBreaks()
    {
        var rows = DelimitedText.Parse("a;\"b;1\";\"c \"\"d\"\"\"\r\n\r\n\"x\r\ny\";;z\r\n", ';');

        Assert.That(rows, Has.Count.EqualTo(3));
        Assert.That(rows[0], Is.EqualTo(new[] { "a", "b;1", "c \"d\"" }));
        Assert.That(rows[1], Is.EqualTo(new[] { "" }), "Row numbers must be the same as in a spreadsheet");
        Assert.That(rows[2], Is.EqualTo(new[] { "x\ny", "", "z" }));
    }

    [Test]
    public void Quotes_AreKept_WhenTheyArePartOfText()
    {
        // Google Sheets copies cells without escaping
        var rows = DelimitedText.Parse("\"Титаник\" (1997)\tTitanic\n\"незакрытая\t2\n", '\t');

        Assert.That(rows[0], Is.EqualTo(new[] { "\"Титаник\" (1997)", "Titanic" }));
        Assert.That(rows[1], Is.EqualTo(new[] { "\"незакрытая", "2" }));
    }

    [Test]
    public void LastEmptyCell_IsRead()
    {
        Assert.That(DelimitedText.Parse("a;b;", ';')[0], Is.EqualTo(new[] { "a", "b", "" }));
        Assert.That(DelimitedText.Parse("a;b;\nc;d;\n", ';')[1], Is.EqualTo(new[] { "c", "d", "" }));
        Assert.That(DelimitedText.Parse("", ';'), Is.Empty);
        Assert.That(DelimitedText.Parse("\n\n", ';'), Is.Empty);
    }

    [TestCase("Тема;Цена;Вопрос\nКино;100;Кто, где, когда?\nКино;200;Да, нет\n", ';')]
    [TestCase("Theme,Price,Question\nMovies,100,\"Who, where?\"\nMovies,200,What\n", ',')]
    [TestCase("Тема\tЦена\nКино; театр\t100\nМузыка, песни\t200\n", '\t')]
    [TestCase("a|b|c\n1|2|3\n", '|')]
    [TestCase("Один столбец\nбез разделителей\n", ';')]
    public void Delimiter_IsDetected(string text, char expected) => Assert.That(DelimitedText.DetectDelimiter(text), Is.EqualTo(expected));

    [Test]
    public void ExcelDirective_IsRead()
    {
        Assert.That(DelimitedText.TryReadDirective("sep=,\r\na,b"), Is.EqualTo(("a,b", ',')));
        Assert.That(DelimitedText.TryReadDirective("separator;b"), Is.Null);
        Assert.That(DelimitedText.TryReadDirective("sep=;x"), Is.Null);
    }

    [Test]
    public void WrittenTable_IsReadBack()
    {
        string[][] rows = [["a", "b;c", "d \"e\""], ["line 1\nline 2", " space ", ""], ["1,5", "'", "\t"]];

        foreach (var delimiter in DelimitedText.Delimiters)
        {
            Assert.That(DelimitedText.Parse(DelimitedText.Write(rows, delimiter), delimiter), Is.EqualTo(rows), $"Delimiter '{delimiter}'");
        }
    }

    #endregion

    #region Encodings

    private const string RussianText = "Раунд;Тема;Вопрос\r\nПервый;Кино;Кто снял фильм «Сталкер»? — Ёжик №1\r\n";

    [TestCase("utf-8", false)]
    [TestCase("utf-8", true)]
    [TestCase("utf-16", false)]
    [TestCase("utf-16", true)]
    [TestCase("utf-16BE", false)]
    [TestCase("utf-16BE", true)]
    [TestCase("windows-1251", false)]
    [TestCase("x-mac-cyrillic", false)]
    [TestCase("cp866", false)]
    [TestCase("koi8-r", false)]
    public void Encoding_IsDetected(string key, bool withPreamble)
    {
        // Quotes, dashes and the number sign do not exist in the DOS encoding
        var text = key is "cp866" or "koi8-r" ? "Раунд;Тема;Вопрос\r\nПервый;Кино;Кто снял фильм Сталкер? Ёжик\r\n" : RussianText;
        var encoding = TextDecoder.Encodings[key];
        byte[] preamble = !withPreamble ? [] : key == "utf-8" ? [0xEF, 0xBB, 0xBF] : encoding.GetPreamble();
        byte[] data = [.. preamble, .. encoding.GetBytes(text)];

        Assert.That(TextDecoder.Detect(data), Is.EqualTo(key));
        Assert.That(TextDecoder.Decode(data, key), Is.EqualTo(text), "The byte order mark must not get into the text");
    }

    [Test]
    public void EnglishText_IsUtf8() => Assert.That(TextDecoder.Detect(Encoding.ASCII.GetBytes("Theme,Price\nMovies,100\n")), Is.EqualTo("utf-8"));

    #endregion

    #region Columns

    [Test]
    public void Headers_AreRecognized_InBothLanguages()
    {
        string[] russian = ["Раунд", "Тема", "Цена", "Тип", "Вопрос", "Ответ", "Неверные ответы", "Вариант A", "Вариант B", "Картинка", "Аудио", "Видео", "Файлы", "Длительность", "Автор", "Источник", "Комментарий", "Время на ответ"];
        string[] english = ["Round", "Theme", "Price", "Type", "Question", "Answer", "Wrong answers", "Option A", "Option B", "Image", "Audio", "Video", "Files", "Duration", "Author", "Source", "Comment", "Answer time"];

        TableColumnKind[] expected =
        [
            TableColumnKind.Round, TableColumnKind.Theme, TableColumnKind.Price, TableColumnKind.QuestionType, TableColumnKind.Question, TableColumnKind.Answer,
            TableColumnKind.WrongAnswers, TableColumnKind.Option, TableColumnKind.Option, TableColumnKind.Image, TableColumnKind.Audio, TableColumnKind.Video,
            TableColumnKind.Files, TableColumnKind.Duration, TableColumnKind.Author, TableColumnKind.Source, TableColumnKind.Comment, TableColumnKind.AnswerTime
        ];

        Assert.That(ColumnRecognizer.RecognizeHeader(russian), Is.EqualTo(expected));
        Assert.That(ColumnRecognizer.RecognizeHeader(english), Is.EqualTo(expected));
    }

    [TestCase("  СТОИМОСТЬ: ", TableColumnKind.Price)]
    [TestCase("Правильный ответ", TableColumnKind.Answer)]
    [TestCase("Ответ 2", TableColumnKind.Answer)]
    [TestCase("Кадр 6", TableColumnKind.Image)]
    [TestCase("№ п/п", TableColumnKind.Number)]
    [TestCase("Вариант ответа 3", TableColumnKind.Option)]
    [TestCase("Вариант A1", TableColumnKind.Option)]
    [TestCase("Комментарии ведущему", TableColumnKind.ShowmanComment)]
    [TestCase("Что-то другое", TableColumnKind.Ignore)]
    [TestCase("", TableColumnKind.Ignore)]
    public void Header_IsRecognized(string header, TableColumnKind expected) => Assert.That(ColumnRecognizer.Recognize(header), Is.EqualTo(expected));

    [Test]
    public void EveryKind_HasTitle_WhichIsRecognized()
    {
        foreach (var kind in Enum.GetValues<TableColumnKind>().Where(kind => kind != TableColumnKind.Ignore))
        {
            Assert.That(ColumnRecognizer.Recognize(TableColumn.GetTitle(kind)), Is.EqualTo(kind));
            Assert.That(ColumnRecognizer.Recognize(TableColumn.All.Single(column => column.Kind == kind).En), Is.EqualTo(kind));
        }
    }

    [Test]
    public void SingleLetters_AreOptions() => Assert.That(
        ColumnRecognizer.RecognizeHeader(["Вопрос", "A", "B", "C", "Ответ"]),
        Is.EqualTo(new[] { TableColumnKind.Question, TableColumnKind.Option, TableColumnKind.Option, TableColumnKind.Option, TableColumnKind.Answer }));

    /// <summary>
    /// Numbers writes the name of the table above it, and authors like to write a title.
    /// </summary>
    [Test]
    public void Header_IsFound_BelowTitle()
    {
        var text = "Вопросы для вечеринки;;\n;;\nТема;Вопрос;Ответ\nКино;Кто?;Он\n";
        Assert.That(ColumnRecognizer.FindHeader(DelimitedText.Parse(text, ';')), Is.EqualTo(2));

        var draft = Import(text);
        Assert.That(draft.Questions.Single().Number, Is.EqualTo(4), "Rows are numbered as in the spreadsheet");
        Assert.That(draft.Problems, Is.Empty);

        // The title can be a usual name of a column
        Assert.That(ColumnRecognizer.FindHeader(DelimitedText.Parse("Вопросы;;\nТема;Вопрос;Ответ\n", ';')), Is.EqualTo(1));
        Assert.That(ColumnRecognizer.FindHeader(DelimitedText.Parse("Вопросы\nКто?\nЧто?\n", ';')), Is.Zero);

        // Data must not be taken for a title
        Assert.That(ColumnRecognizer.FindHeader(DelimitedText.Parse("Кино;Кто?;Он\nТема;Вопрос;Ответ\n", ';')), Is.EqualTo(-1));
        Assert.That(ColumnRecognizer.FindHeader([]), Is.EqualTo(-1));
    }

    [Test]
    public void TableWithoutHeader_IsUnderstood_ByValues()
    {
        var rows = DelimitedText.Parse("Кино;100;Режиссёр «Сталкера»;Тарковский\nКино;200;Режиссёр «Зеркала»;Он же\nМузыка;100;Автор «Лунной сонаты»;Бетховен\nМузыка;200;Автор «Времён года»;Вивальди\n", ';');

        Assert.That(ColumnRecognizer.FindHeader(rows), Is.EqualTo(-1));

        Assert.That(
            ColumnRecognizer.Guess(rows),
            Is.EqualTo(new[] { TableColumnKind.Theme, TableColumnKind.Price, TableColumnKind.Question, TableColumnKind.Answer }));
    }

    #endregion

    #region Cells

    [TestCase("100", 100)]
    [TestCase(" 1 000 ", 1000)]
    [TestCase("1\u00A0200", 1200)]
    [TestCase("1,000", 1000)]
    [TestCase("200,0", 200)]
    [TestCase("300 ₽", 300)]
    [TestCase("(пустой)", -1)]
    [TestCase("-1", -1)]
    public void Price_IsRead(string text, int expected)
    {
        Assert.That(CellFormats.TryParsePrice(text, out var price), Is.True);
        Assert.That(price, Is.EqualTo(expected));
    }

    [TestCase("сто")]
    [TestCase("")]
    [TestCase("12,5")]
    [TestCase("99999999999")]
    public void WrongPrice_IsRejected(string text) => Assert.That(CellFormats.TryParsePrice(text, out _), Is.False);

    [TestCase("5", 5)]
    [TestCase("1,5", 1.5)]
    [TestCase("1.5", 1.5)]
    [TestCase("7 с", 7)]
    [TestCase("10 секунд", 10)]
    [TestCase("30s", 30)]
    [TestCase("1:30", 90)]
    [TestCase("00:00:05", 5)]
    [TestCase("01:00:00", 3600)]
    public void Duration_IsRead(string text, double seconds)
    {
        Assert.That(CellFormats.TryParseDuration(text, out var duration), Is.True);
        Assert.That(duration, Is.EqualTo(TimeSpan.FromSeconds(seconds)));
    }

    [TestCase("пять")]
    [TestCase("-5")]
    [TestCase("1:")]
    [TestCase("99:00:00")]
    public void WrongDuration_IsRejected(string text) => Assert.That(CellFormats.TryParseDuration(text, out _), Is.False);

    [TestCase("", 0, 0, 0)]
    [TestCase("300", 300, 300, 0)]
    [TestCase("100-500", 100, 500, 0)]
    [TestCase("100 – 500 / 200", 100, 500, 200)]
    public void NumberSet_IsRead(string text, int minimum, int maximum, int step)
    {
        Assert.That(CellFormats.TryParseNumberSet(text, out var numberSet), Is.True);
        Assert.That((numberSet.Minimum, numberSet.Maximum, numberSet.Step), Is.EqualTo((minimum, maximum, step)));
        Assert.That(CellFormats.TryParseNumberSet(CellFormats.FormatNumberSet(numberSet), out var copy), Is.True);
        Assert.That(copy, Is.EqualTo(numberSet));
    }

    [TestCase("РИО; RIO", new[] { "РИО", "RIO" })]
    [TestCase("РИО / RIO", new[] { "РИО", "RIO" })]
    [TestCase("РИО/RIO", new[] { "РИО/RIO" })]
    [TestCase("Без лица; Face/Off", new[] { "Без лица", "Face/Off" })]
    [TestCase("Один\nДва; три", new[] { "Один", "Два; три" })]
    [TestCase(" ; ", new string[0])]
    public void List_IsRead(string text, string[] expected) => Assert.That(CellFormats.ParseList(text), Is.EqualTo(expected));

    [Test]
    public void List_IsWritten_WithoutLosses()
    {
        string[][] lists = [["Москва"], ["Москва", "Moscow"], ["a; b"], ["a / b", "c"], ["Face/Off"], []];

        foreach (var list in lists)
        {
            Assert.That(CellFormats.ParseList(CellFormats.FormatList(list)), Is.EqualTo(list));
        }
    }

    private static ContentItem Item(string type, string value, int seconds = 0, bool wait = true, string? placement = null, bool isRef = false)
    {
        var item = new ContentItem { Type = type, Value = value, Duration = TimeSpan.FromSeconds(seconds), WaitForFinish = wait, IsRef = isRef };

        if (placement != null)
        {
            item.Placement = placement;
        }

        return item;
    }

    private static readonly ContentItem[][] Contents =
    [
        [Item("text", "Простой текст")],
        [Item("text", "Первый"), Item("text", "Второй\nна двух строках")],
        [Item("text", "Устный", placement: "replic", wait: false), Item("image", "film.jpg", 5, isRef: true)],
        [Item("image", "a[1].png", 3, isRef: true), Item("text", "Между"), Item("audio", "b.mp3", isRef: true), Item("video", "c.mp4", 7, false, isRef: true)],
        [Item("text", "Скобки [[в тексте]]"), Item("text", "")],
        [Item("audio", "странное имя", isRef: true), Item("audio", "x.mp3", placement: "screen", isRef: true)],
        [Item("image", "https://example.com/a.jpg?x=1"), Item("html", "game.html", 65, isRef: true)],
        [Item("image", "a.jpg", isRef: true), Item("image", "b.jpg", isRef: true)],
        [Item("text", "looks-like-file.jpg")],
        [Item("text", "", 10)],
    ];

    [Test]
    public void Content_IsWritten_WithoutLosses([Values] bool detectFiles)
    {
        foreach (var content in Contents)
        {
            var text = ContentCell.Format(content, detectFiles);
            Assert.That(ContentCell.Parse(text, detectFiles), Is.EqualTo(content), text);
        }
    }

    [Test]
    public void Content_WithTags_IsRead()
    {
        var unknownOptions = new List<string>();
        var items = ContentCell.Parse("Назовите фильм\n[[film01_1.jpg|5 с]]\n[[music.mp3|вместе]]\n[[|устно]] Внимание!\n[[a.jpg|мигать]]", false, unknownOptions);

        Assert.That(items, Is.EqualTo(new[]
        {
            Item("text", "Назовите фильм"),
            Item("image", "film01_1.jpg", 5, isRef: true),
            Item("audio", "music.mp3", wait: false, isRef: true),
            Item("text", "Внимание!", placement: "replic"),
            Item("image", "a.jpg", isRef: true),
        }));

        Assert.That(unknownOptions, Is.EqualTo(new[] { "мигать" }));
    }

    #endregion

    [TestCase("[[a.jpg]]", "a.jpg")]
    [TestCase("[[photo [1]]]", "photo [1]")]
    [TestCase("[[a\\|b.jpg|5]]", "a|b.jpg,5")]
    [TestCase("[[скобки\\]\\].jpg]]", "скобки]].jpg")]
    [TestCase("[[C:\\папка\\a.jpg]]", "C:\\папка\\a.jpg")]
    [TestCase("[[", null)]
    [TestCase("\\[[a]]", null)]
    [TestCase("текст [a] ]]", null)]
    public void Tag_IsRead(string text, string? expected)
    {
        var segments = CellMarkup.Split(text);
        Assert.That(segments.Count > 1 ? string.Join(',', segments[1].Tag!) : null, Is.EqualTo(expected));
        Assert.That(CellMarkup.HasTags(text), Is.EqualTo(expected != null));
    }

    #region Media library

    [Test]
    public void Files_AreFound_ByDifferentReferences()
    {
        var library = CreateLibrary("film01_1.jpg", "film01_2.jpg", "film01_10.jpg", "film02_1.png", "Музыка/Тема.mp3", "Кино/1.jpg", "Кадры/1.jpg", "Кадры/2.jpg");

        Assert.That(Find("film01_1.jpg"), Is.EqualTo("film01_1.jpg"));
        Assert.That(Find("FILM01_1.JPG"), Is.EqualTo("film01_1.jpg"), "Letter case does not matter");
        Assert.That(Find("film02_1"), Is.EqualTo("film02_1.png"), "The extension can be omitted");
        Assert.That(Find("film01_*"), Is.EqualTo("film01_1.jpg, film01_2.jpg, film01_10.jpg"), "Files of a mask go in the natural order");
        Assert.That(Find("film01"), Is.EqualTo("film01_1.jpg, film01_2.jpg, film01_10.jpg"), "All frames of a question");
        Assert.That(Find("Кадры/1.jpg"), Is.EqualTo("Кадры/1.jpg"));
        Assert.That(Find("Кадры\\1.jpg"), Is.EqualTo("Кадры/1.jpg"));
        Assert.That(Find("Кадры"), Is.EqualTo("Кадры/1.jpg, Кадры/2.jpg"), "A folder name means all its files");
        Assert.That(Find("film01_3.jpg"), Is.Empty);
        Assert.That(library.Find("Тема", ContentTypes.Image), Is.Empty);
        Assert.That(library.Find("Тема", ContentTypes.Audio), Has.Count.EqualTo(1));

        string Find(string reference) => string.Join(", ", library.Find(reference));
    }

    #endregion

    #region Import

    [Test]
    public void SimpleTable_IsImported()
    {
        var draft = Import("""
            Раунд;Тема;Цена;Вопрос;Ответ;Комментарий
            1-й раунд;Кино;100;Режиссёр «Сталкера»;Тарковский;Фильм 1979 года
            ;;200;"Режиссёр
            «Зеркала»";Андрей Тарковский; 
            ;Музыка;100;Автор «Лунной сонаты»;Бетховен; Beethoven
            Финал;История;;Год битвы при Гастингсе;1066
            """);

        Assert.That(draft.Rounds.Select(round => round.Model.Name), Is.EqualTo(new[] { "1-й раунд", "Финал" }));
        Assert.That(draft.Rounds.Select(round => round.Model.Type), Is.EqualTo(new[] { RoundTypes.Standart, RoundTypes.Final }));
        Assert.That(draft.Themes.Select(theme => theme.Model.Name), Is.EqualTo(new[] { "Кино", "Музыка", "История" }));
        Assert.That(draft.Questions.Select(question => question.Model.Price), Is.EqualTo(new[] { 100, 200, 100, 0 }));
        Assert.That(GetBody(GetQuestion(draft, 1))[0].Value, Is.EqualTo("Режиссёр\n«Зеркала»"));
        Assert.That(GetQuestion(draft).Info.Comments.Text, Is.EqualTo("Фильм 1979 года"));
        Assert.That(draft.Problems, Is.Empty);
        Assert.That(draft.Rounds[0].Model.Themes[0].Questions, Has.Count.EqualTo(2), "Models must be filled");
    }

    [Test]
    public void Files_AreAttached_WithDurations()
    {
        string[] files = ["film01_1.jpg", "film01_2.jpg", "film02_1.jpg", "film02_2.jpg", "song.mp3", "last.png"];

        var draft = Import("""
            Тема;Вопрос;Файлы;Длительность;Ответ;Показ ответа
            Кино;Назовите фильм;film01_1.jpg; film01_2.jpg;РИО;last.png
            """.Replace("film01_1.jpg; film01_2.jpg", "\"film01_1.jpg; film01_2.jpg\";5"), ';', files);

        var body = GetBody(GetQuestion(draft));
        Assert.That(body.Select(item => item.Value), Is.EqualTo(new[] { "Назовите фильм", "film01_1.jpg", "film01_2.jpg" }));
        Assert.That(body.Select(item => item.Duration.TotalSeconds), Is.EqualTo(new[] { 0.0, 5, 5 }));
        Assert.That(GetQuestion(draft).Parameters[QuestionParameterNames.Answer].ContentValue![0].Value, Is.EqualTo("last.png"));
        Assert.That(draft.Media.Files.Select(file => file.Name), Is.EquivalentTo(new[] { "film01_1.jpg", "film01_2.jpg", "last.png" }));

        draft = Import("Тема;Картинка;Аудио;Длительность;Ответ\nКино;film02;song;7;Ответ\n", ';', files);
        body = GetBody(GetQuestion(draft));
        Assert.That(body.Select(item => item.Value), Is.EqualTo(new[] { "film02_1.jpg", "film02_2.jpg", "song.mp3" }));
        Assert.That(body.Select(item => item.Duration.TotalSeconds), Is.EqualTo(new[] { 7.0, 7, 0 }), "The sound must be played completely");
        Assert.That(body[2].Placement, Is.EqualTo(ContentPlacements.Background));

        // Tags work in a column with files too, the last duration is used for the rest of files
        draft = Import("Тема;Файлы;Ответ\nКино;[[film01_1.jpg|3]][[film01_2.jpg]];Ответ\n", ';', files);
        Assert.That(GetBody(GetQuestion(draft)).Select(item => (item.Value, item.Duration.TotalSeconds)), Is.EqualTo(new[] { ("film01_1.jpg", 3.0), ("film01_2.jpg", 0) }));

        draft = Import("Тема;Файлы;Длительность;Ответ\nКино;\"film01_1.jpg; film01_2.jpg; film02_1.jpg\";\"2; 4\";Ответ\n", ';', files);
        Assert.That(GetBody(GetQuestion(draft)).Select(item => item.Duration.TotalSeconds), Is.EqualTo(new[] { 2.0, 4, 4 }));
    }

    [Test]
    public void MissingFile_IsReported_AndReferenceIsKept()
    {
        var draft = Import("Тема;Картинка;Ответ\nКино;no-such.jpg;Ответ\n", ';', "other.jpg");

        Assert.That(GetMessages(draft), Is.EqualTo(new[] { "Не найдено: 1 файл: no-such.jpg (строка 2)" }));
        Assert.That(draft.Problems[0].Question, Is.SameAs(draft.Questions.Single()));
        Assert.That(draft.Questions.Single().Problems.Single().Message, Is.EqualTo("не найден файл «no-such.jpg»"));
        Assert.That(GetBody(GetQuestion(draft))[0], Is.EqualTo(Item("image", "no-such.jpg", isRef: true)));
        Assert.That(draft.Problems[0].Severity, Is.EqualTo(ProblemSeverity.Error));
        Assert.That(draft.Media.Files, Is.Empty);
    }

    [Test]
    public void WrongCells_AreReported_WithRowNumbers()
    {
        var draft = Import("""
            Тема;Цена;Тип;Вопрос;Ответ;Время на ответ;Тип ответа
            Кино;сто;Со ставкой;Вопрос;Ответ;;
            Кино;200;Непонятный;Вопрос;Ответ;долго;
            Кино;300;;;Ответ;;
            Кино;400;;Вопрос;;;
            Кино;500;;Сколько?;много;;Число
            ;;;;;;просто текст
            """);

        var messages = GetMessages(draft);
        Assert.That(messages, Has.Some.EqualTo("Строка 2: неверная цена «сто»"));
        Assert.That(messages, Has.Some.EqualTo("Строка 3: неизвестный тип вопроса «Непонятный»"));
        Assert.That(messages, Has.Some.EqualTo("Строка 3: неверное время на ответ «долго»"));
        Assert.That(messages, Has.Some.EqualTo("Строка 4: нет текста вопроса"));
        Assert.That(messages, Has.Some.EqualTo("Строка 5: нет ответа"));
        Assert.That(messages, Has.Some.EqualTo("Строка 6: ответ «много» должен быть целым числом"));
        Assert.That(messages, Has.Some.EqualTo("Строка 7: пропущена, в ней нет ни вопроса, ни ответа"));
        Assert.That(GetQuestion(draft).Price, Is.EqualTo(100), "A wrong price is replaced with a calculated one");
        Assert.That(GetQuestion(draft).TypeName, Is.EqualTo(QuestionTypes.Stake));
        Assert.That(draft.Questions.First().Problems, Has.Count.EqualTo(1));
        Assert.That(draft.Questions.Count(), Is.EqualTo(5));
    }

    [TestCase("Париж", "C")]
    [TestCase("C", "C")]
    [TestCase("с", "C")]
    [TestCase("3", "C")]
    [TestCase("париж", "C")]
    public void RightOption_IsFound(string answer, string expected)
    {
        var draft = Import($"Вопрос;Вариант A;Вариант B;Вариант C;Ответ\nСтолица Франции;Лондон;Берлин;Париж;{answer}\n");
        var question = GetQuestion(draft);

        Assert.That(question.Right, Is.EqualTo(new[] { expected }));
        Assert.That(question.Parameters[QuestionParameterNames.AnswerType].SimpleValue, Is.EqualTo(StepParameterValues.SetAnswerTypeType_Select));
        Assert.That(question.Parameters[QuestionParameterNames.AnswerOptions].GroupValue!.Keys, Is.EqualTo(new[] { "A", "B", "C" }));
        Assert.That(draft.Problems, Is.Empty);
    }

    [Test]
    public void RussianOptionLetters_AreUsed_WhenHeadersContainThem()
    {
        var draft = Import("Вопрос;Вариант А;Вариант Б;Вариант В;Ответ\nСтолица Франции;Лондон;Берлин;Париж;В\n");
        Assert.That(GetQuestion(draft).Right, Is.EqualTo(new[] { "C" }), "«В» is the third Russian letter");
    }

    [Test]
    public void OptionsInOneColumn_AreDivided_AndAbsentAnswerIsReported()
    {
        var draft = Import("Вопрос;Варианты;Ответ\nСтолица Франции;\"Лондон; Париж\";Париж\nСтолица Италии;\"Лондон; Париж\";Рим\n");

        Assert.That(GetQuestion(draft).Right, Is.EqualTo(new[] { "B" }));
        Assert.That(GetMessages(draft), Is.EqualTo(new[] { "Строка 3: ответа «Рим» нет среди вариантов" }));
        Assert.That(GetQuestion(draft, 1).Right, Is.EqualTo(new[] { "Рим" }), "The text is kept, so the mistake can be found and corrected");
    }

    [Test]
    public void QuestionsWithoutThemes_AreDistributed()
    {
        var text = new StringBuilder("Вопрос;Ответ\n");

        for (var i = 1; i <= 88; i++)
        {
            text.Append($"Вопрос {i};Ответ {i}\n");
        }

        var rows = DelimitedText.Parse(text.ToString(), ';');
        var options = new TableImportOptions { Structure = new StructureOptions { QuestionsPerTheme = 4, RoundCount = 4 } };
        var draft = TableImporter.Import(rows, ColumnRecognizer.RecognizeHeader(rows[0]), options);

        Assert.That(draft.Rounds.Select(round => round.Themes.Count), Is.EqualTo(new[] { 6, 6, 5, 5 }));
        Assert.That(draft.Rounds[1].Themes[0].Questions.Select(question => question.Model.Price), Is.EqualTo(new[] { 200, 400, 600, 800 }));
        Assert.That(draft.Rounds[3].Themes[^1].Model.Name, Is.EqualTo("Тема 22"));
    }

    [Test]
    public void DescriptionRows_FillInformation()
    {
        var draft = Import("""
            Раунд;Тема;Вопрос;Ответ;Автор;Комментарий
            ;;;;Иванов;О пакете
            Первый;;;;Петров;О раунде
            Первый;Кино;;;;О теме
            Первый;Кино;Вопрос;Ответ;;О вопросе
            Первый;Пустая тема;;;;
            Второй;;;;;
            """);

        Assert.That(draft.Info!.Info.Authors, Is.EqualTo(new[] { "Иванов" }));
        Assert.That(draft.Info.Info.Comments.Text, Is.EqualTo("О пакете"));
        Assert.That(draft.Rounds[0].Model.Info.Comments.Text, Is.EqualTo("О раунде"));
        Assert.That(draft.Rounds[0].Themes[0].Model.Info.Comments.Text, Is.EqualTo("О теме"));
        Assert.That(GetQuestion(draft).Info.Comments.Text, Is.EqualTo("О вопросе"));
        Assert.That(draft.Rounds.Select(round => round.Themes.Count), Is.EqualTo(new[] { 2, 0 }), "Rounds and themes without questions are kept");
        Assert.That(draft.Problems, Is.Empty);
    }

    #endregion
}
