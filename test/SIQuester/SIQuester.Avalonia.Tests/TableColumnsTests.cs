using NUnit.Framework;
using SIPackages.Core;
using SIQuester.Mac.Tools.Wizards;
using SIQuester.Mac.Tools.Wizards.Table;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Tables of film authors: original titles, posters, texts spoilt by a spreadsheet.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class TableColumnsTests
{
    private static PackageDraft Import(string text)
    {
        var rows = DelimitedText.Parse(text, '\t');
        var header = ColumnRecognizer.FindHeader(rows);
        return TableImporter.Import(rows, ColumnRecognizer.RecognizeHeader(rows[header]), new TableImportOptions { HeaderRow = header });
    }

    [TestCase("Фильм\tОригинал\tПостер\nРио\tRIO\tposter01.jpg")]
    [TestCase("Название (рус)\tНазвание (англ)\tОбложка\nРио\tRIO\tposter01.jpg")]
    [TestCase("На русском\tНа английском\tPoster\nРио\tRIO\tposter01.jpg")]
    public void OriginalTitle_AndPoster_AreRecognized(string text)
    {
        var question = Import(text).Questions.Single().Model;
        Assert.That(question.Right, Is.EqualTo(new[] { "Рио", "RIO" }));
        Assert.That(question.Parameters[QuestionParameterNames.Answer].ContentValue!.Single().Value, Is.EqualTo("poster01.jpg"));
    }

    [Test]
    public void SpoiltText_IsReported()
    {
        var draft = Import("Вопрос\tОтвет\tКомментарий\n#ИМЯ?\tРио\t\nНазовите фильм\t#N/A\t#1 в прокате\n");
        Assert.That(draft.Problems.Where(problem => problem.IsError).Select(problem => problem.Message), Is.EqualTo(new[]
        {
            "Строка 2: в столбце «Вопрос» вместо текста стоит ошибка таблицы «#ИМЯ?»",
            "Строка 3: в столбце «Ответ» вместо текста стоит ошибка таблицы «#N/A»"
        }));
    }
}
