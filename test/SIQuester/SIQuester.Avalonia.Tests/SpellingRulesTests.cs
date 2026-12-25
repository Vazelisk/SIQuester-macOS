using NUnit.Framework;
using SIQuester.Mac.Services.Spelling;
using System.Text;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Selection of words which are checked and of words which are mistakes.
/// </summary>
internal sealed class SpellingRulesTests
{
    /// <summary>
    /// Words which must be checked. Those which can be names are marked with a star.
    /// </summary>
    private static string GetWords(string text, SpellingKind kind = SpellingKind.Text) =>
        string.Join(" ", SpellingRules.Split(text, kind).SelectMany(phrase => phrase).Select(word => word.Value + (word.IsName ? "*" : "")));

    /// <summary>
    /// Finds mistakes with a dictionary which knows everything except the listed words.
    /// </summary>
    private static string[] GetMistakes(string text, SpellingKind kind, params string[] unknownWords) =>
    [
        .. SpellingChecker.Check(text, kind, (word, _) => !unknownWords.Contains(word)).OfType<SpellingMistake>().Select(mistake => text.Substring(mistake.Start, mistake.Length))
    ];

    [TestCase("Назовите фильм.", "Назовите фильм")]
    [TestCase("Name the movie.", "Name the movie")]
    [TestCase("  Пробелы\tи\u00A0табуляции  ", "Пробелы табуляции")]
    [TestCase("фильм,режиссёр;актёр:роль", "фильм режиссёр актёр роль")]
    [TestCase("незачёта/для бота, и/или", "незачёта для бота или")]
    [TestCase("«Скобки» (внутри) [и] {кавычки} \"здесь\"", "Скобки внутри кавычки здесь")]
    [TestCase("", "")]
    [TestCase(" \r\n ... — !", "")]
    public void Words_AreSeparated(string text, string expected) => Assert.That(GetWords(text), Is.EqualTo(expected));

    [TestCase("Сайт https://site.ru/path?слово=текст открыт", "Сайт открыт")]
    [TestCase("Сайт www.site.ru/page открыт", "Сайт открыт")]
    [TestCase("База db.chgk.info и сайт пример.рф", "База сайт")]
    [TestCase("Домены .ru и .com", "Домены")]
    [TestCase("Пишите на author.name+siq@mail.example.com скорее", "Пишите на скорее")]
    [TestCase("Файлы film01_1.jpg, кадр.png, IMG_0001.JPG, song.mp3 и video.m4a", "Файлы")]
    [TestCase("Папка images/frames/shot.jpeg или C:\\Films\\shot.mkv", "Папка или")]
    [TestCase("Автор @dce2f4a2-6b1c-4a39-8b30-0b3e6d1c7f11 и @nickname", "Автор")]
    [TestCase("Метка #продамгараж здесь", "Метка здесь")]
    [TestCase("имя_переменной и snake_case", "")]
    public void TechnicalValues_AreSkipped(string text, string expected) => Assert.That(GetWords(text), Is.EqualTo(expected));

    [TestCase("88 фильмов, 1-й раунд, 2-го числа, 10км, 3D-графика, x64, 100-летие, COVID-19", "фильмов раунд числа")]
    [TestCase("Век XVIII, глава iv, Людовик XIV и XXXVIII съезд", "Век глава iv Людовик* съезд")]
    [TestCase("США, СССР, NASA, ООН и т. д.", "")]
    [TestCase("США-СССР", "")]
    [TestCase("В городе Zоопарк показали MegaKkPark, iPhone и МиГ", "городе показали")]
    [TestCase("А у Б и С", "")]
    [TestCase("Ответ: А. С. Пушкин", "Ответ Пушкин*")]
    [TestCase("ТИТАНИК и КРЕМЛЬ", "ТИТАНИК КРЕМЛЬ*")]
    public void NumbersAndAbbreviations_AreSkipped(string text, string expected) => Assert.That(GetWords(text), Is.EqualTo(expected));

    [TestCase("8 тыс. солдат", "солдат")]
    [TestCase("Англ. referee, от лат. refero (фр.) слово", "referee от refero слово")]
    [TestCase("Садовая ул., дом", "Садовая дом")]
    [TestCase("Собор св. Петра на ул. Садовой", "Собор Петра* на Садовой*")]
    [TestCase("Кот и др.", "Кот")]
    [TestCase("Это был кот.", "Это был кот")]
    [TestCase("Mr. Smith vs. Dr. No", "Smith* No*")]
    public void ShortenedWords_AreSkipped(string text, string expected) => Assert.That(GetWords(text), Is.EqualTo(expected));

    [TestCase("зáмок", "", Description = "A Latin letter with an accent")]
    [TestCase("за\u0301мок и му\u0301ка", "замок мука")]
    [TestCase("пере\u00ADнос", "перенос")]
    [TestCase("и\u0306од е\u0308лка", "йод ёлка", Description = "Letters copied from names of files on a Mac")]
    [TestCase("объ\u2011явление кто\u2010то", "объ-явление кто-то")]
    [TestCase("don't don’t I`ll 'quoted'", "don't don't I'll* quoted")]
    [TestCase("Жанна д’Арк и об'ём", "Жанна об'ём")]
    public void Marks_AreIgnored(string text, string expected) => Assert.That(GetWords(text), Is.EqualTo(expected));

    [Test]
    public void Positions_BelongToSourceText()
    {
        const string text = "Это за\u0301мок,\r\nа не пере\u00ADнос";
        var words = SpellingRules.Split(text, SpellingKind.Text).SelectMany(phrase => phrase).Select(word => text.Substring(word.Start, word.Length));
        Assert.That(words, Is.EqualTo(new[] { "Это", "за\u0301мок", "не", "пере\u00ADнос" }));
    }

    [TestCase("Фильм Титаник снял Кэмерон. Аватар тоже", "Фильм Титаник* снял Кэмерон* Аватар тоже")]
    [TestCase("Кто это? Шрек! Он зелёный", "Кто это Шрек Он зелёный")]
    [TestCase("Однажды в… Америке", "Однажды Америке*")]
    [TestCase("Однажды в... Америке", "Однажды Америке*")]
    [TestCase("100. Превет, это вопрос", "Превет это вопрос", Description = "Text for import")]
    [TestCase("Вышел в 1999 г. Матрица", "Вышел Матрица*")]
    [TestCase("«Аватар» — фильм", "Аватар фильм")]
    [TestCase("Первая строка\nВторая строка", "Первая строка Вторая строка")]
    [TestCase("Превет", "Превет", Description = "The first word of a sentence is checked even if it is the only one")]
    public void Names_AreRecognizedInSentences(string text, string expected) => Assert.That(GetWords(text), Is.EqualTo(expected));

    [TestCase("Гарри Поттер и тайная комната", "Гарри* Поттер* тайная комната")]
    [TestCase("Тимон и Пумба уходят в отрыв", "Тимон* Пумба* уходят отрыв")]
    [TestCase("Мамма Миа!", "Мамма* Миа*")]
    [TestCase("Mr. & Mrs. Bridge", "Bridge*")]
    [TestCase("Титаник.", "Титаник*")]
    [TestCase("1. Титаник", "Титаник*")]
    [TestCase("Потому что он умер. Ответ зачитывается полностью.", "Потому что он умер Ответ зачитывается полностью")]
    public void Names_AreRecognizedInTitles(string text, string expected) => Assert.That(GetWords(text, SpellingKind.Title), Is.EqualTo(expected));

    [Test]
    public void LongAnswer_IsSentence()
    {
        const string text = "Каждый охотник желает знать где сидит фазан и почему он там сидит один";
        Assert.That(GetWords(text, SpellingKind.Title), Does.StartWith("Каждый охотник"));
        Assert.That(GetWords("Каждый охотник желает знать", SpellingKind.Title), Does.StartWith("Каждый* охотник"));
    }

    [TestCase("La vita è bella", "La* vita* bella*")]
    [TestCase("Тіні забутих предків", "Тіні* забутих* предків*")]
    [TestCase("Ελλάδα и 東京", "")]
    public void OtherLanguages_AreNotChecked(string text, string expected) => Assert.That(GetWords(text), Is.EqualTo(expected));

    [Test]
    public void NothingIsChecked_WithoutKind() => Assert.That(SpellingRules.Split("превет", SpellingKind.None), Is.Empty);

    [Test]
    public void Language_IsSelectedByAlphabet()
    {
        var phrases = SpellingRules.Split("Фильм the film", SpellingKind.Text).Select(phrase => string.Join(" ", phrase.Select(word => $"{word.Language}:{word.Value}")));
        Assert.That(phrases, Is.EqualTo(new[] { "ru:Фильм", "en:the en:film", "" }));
    }

    /// <summary>
    /// The interface needs breaks even if there is nothing to check in a long text.
    /// </summary>
    [Test]
    public void TextWithoutWords_IsCheckedInSteps()
    {
        Assert.That(GetStepCount(string.Join("\n", Enumerable.Repeat("100; 200; 300", 1000))), Is.EqualTo(1000), "Table of numbers");
        Assert.That(GetStepCount(string.Concat(Enumerable.Repeat("абвгд", 20_000))), Is.InRange(100, 300), "One very long word");

        static int GetStepCount(string text) => SpellingChecker.Check(text, SpellingKind.Text, (_, _) => throw new InvalidOperationException("Nothing must be requested")).Count();
    }

    [Test]
    public void LongLine_IsDividedBetweenWords()
    {
        // There are no full stops in the first line
        var words = Enumerable.Range(0, 2000).Select(i => new string((char)('а' + i % 32), 2 + i % 9)).ToArray();
        Assert.That(GetWords(string.Join(" ", words)), Is.EqualTo(string.Join(" ", words)));

        // Every part starts with a new sentence, so names inside sentences are recognized as usual
        var sentences = Enumerable.Repeat("Героя этого фильма зовут Васья", 100).ToArray();
        Assert.That(GetWords(string.Join(". ", sentences)), Is.EqualTo(string.Join(" ", sentences.Select(sentence => $"{sentence}*"))));
    }

    [Test]
    public void UnknownWords_AreFound()
    {
        Assert.That(GetMistakes("Какой сегодня превет? Превет, Васья!", SpellingKind.Text, "превет", "Превет", "Васья"), Is.EqualTo(new[] { "превет", "Превет" }));
        Assert.That(GetMistakes("Васья и филльм", SpellingKind.Title, "Васья", "филльм"), Is.EqualTo(new[] { "филльм" }));
        Assert.That(GetMistakes("Васья и филльм", SpellingKind.Text, "Васья", "филльм"), Is.EqualTo(new[] { "Васья", "филльм" }), "The first word of a sentence is checked");
    }

    [Test]
    public void CompoundWord_IsCorrect_WhenPartsAreCorrect()
    {
        Assert.That(GetMistakes("Стоит диван-кровать", SpellingKind.Text, "диван-кровать"), Is.Empty);
        Assert.That(GetMistakes("Сделал ставку ва-банк", SpellingKind.Text, "ва-банк", "ва"), Is.Empty, "Very short parts are not words");
        Assert.That(GetMistakes("Стоит диван-кроваь", SpellingKind.Text, "диван-кроваь", "кроваь"), Is.EqualTo(new[] { "кроваь" }), "Only the wrong part is underlined");
        Assert.That(GetMistakes("Город Нью-Васюки", SpellingKind.Text, "Нью-Васюки", "Васюки"), Is.Empty);
        Assert.That(GetMistakes("теле- и радиопередачи", SpellingKind.Text, "теле"), Is.Empty);
    }

    [Test]
    public void ForeignTitles_AreNotMistakes()
    {
        Assert.That(GetMistakes("Den goda viljan", SpellingKind.Title, "Den", "goda", "viljan"), Is.Empty);
        Assert.That(GetMistakes("Histoire d'une passion", SpellingKind.Title, "Histoire", "d'une"), Is.Empty);
        Assert.That(GetMistakes("The Empire striks Back", SpellingKind.Title, "striks"), Is.EqualTo(new[] { "striks" }));
        Assert.That(GetMistakes("Bohemian rapsody", SpellingKind.Title, "rapsody"), Is.EqualTo(new[] { "rapsody" }));
        Assert.That(GetMistakes("rapsody", SpellingKind.Title, "rapsody"), Is.EqualTo(new[] { "rapsody" }));
        Assert.That(GetMistakes("Выражение amor fati значит любовь к судьбе", SpellingKind.Text, "fati"), Is.Empty, "A term inside a Russian text");
        Assert.That(GetMistakes("От слова pelekan", SpellingKind.Text, "pelekan"), Is.Empty);
    }

    /// <summary>
    /// Another language is recognized only by Latin letters. A Russian text can consist of misprints.
    /// </summary>
    [Test]
    public void AllRussianMisprints_AreFound() =>
        Assert.That(GetMistakes("превет малчик карова сабака", SpellingKind.Text, "превет", "малчик", "карова", "сабака"), Has.Length.EqualTo(4));

    /// <summary>
    /// A field can contain anything. Every word must be inside the text, and words must not overlap.
    /// </summary>
    [Test]
    public void AnyText_IsProcessed()
    {
        const string characters = "аяАЯёЁйazAZé09 .,-—'’`\"«»()/\\@#_:!?…\r\n\t\u0301\u00AD\u2011\uD83D\uDE00Ωі";
        var random = new Random(20261224);

        for (var i = 0; i < 20_000; i++)
        {
            var text = new StringBuilder();

            for (var length = random.Next(30); length > 0; length--)
            {
                text.Append(characters[random.Next(characters.Length)]);
            }

            var source = text.ToString();
            var end = 0;

            foreach (var word in SpellingRules.Split(source, (SpellingKind)random.Next(3)).SelectMany(phrase => phrase))
            {
                var parts = SpellingRules.SplitCompound(source, word).ToArray();

                if (word.Start < end || word.End > source.Length || word.Value.Length < 2 || parts.Any(part => part.Start < word.Start || part.End > word.End))
                {
                    Assert.Fail($"Wrong word {word} in \"{source}\"");
                }

                end = word.End;
            }
        }
    }
}
