using Avalonia.Headless.NUnit;
using NUnit.Framework;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Tests;

/// <summary>
/// The page of the text import is closed before the import is finished.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class ImportTextClosingTests
{
    [AvaloniaTest]
    [TestCase(true)]
    [TestCase(false)]
    public async Task ClosedPage_OffersWhatHasBeenRead(bool isAccepted)
    {
        using var page = await ImportTextRepairTests.OpenProblemAsync();
        page.Host.Answer = (_, buttons) => buttons.First(button => button.IsDefault == isAccepted).Result;
        page.Host.Main.DocList[0].Close.Execute(null);
        await page.Host.LayoutAsync();

        Assert.That(page.Host.Messages, Is.EqualTo(new[] { "Импорт не завершён. Распознано: 4 вопроса. Открыть их как новый пакет? Остальной текст попадёт в комментарии к темам" }));
        Assert.That(page.Host.Main.DocList, Has.Count.EqualTo(isAccepted ? 1 : 0));

        if (isAccepted)
        {
            Assert.That((await page.GetPackageAsync()).Rounds[0].Themes.Select(theme => $"{theme.Name} {theme.Questions.Count}"), Is.EqualTo(new[] { "Кино 2", "Музыка 2" }));
            Assert.That(page.Host.Document.Changed, Is.True);
        }
    }

    [AvaloniaTest]
    public async Task ClosedApplication_OffersWhatHasBeenRead()
    {
        using var page = await ImportTextRepairTests.OpenProblemAsync();
        page.Host.Answer = (_, buttons) => buttons.FirstOrDefault(button => button.IsCancel && buttons.Count == 3)?.Result ?? buttons.First(button => button.IsDefault).Result;
        page.Host.Window.Close();
        await page.Host.WaitAsync(() => page.Host.Messages.Count == 2);

        Assert.That(page.Host.Messages[0], Does.StartWith("Импорт не завершён"));
        Assert.That(page.Host.Messages[1], Does.Contain("сохранить"));
        Assert.That(page.Host.Main.DocList.OfType<QDocument>().Single().QuestionCount, Is.EqualTo(4), "Closing is cancelled, the new package stays opened");
    }

    [AvaloniaTest]
    public async Task ClosedPage_DoesNotAsk_WhenNothingIsLost()
    {
        using var page = await ImportTextPage.OpenAsync();
        await page.StartAsync(ImportTextPage.TextWithProblems);
        page.Host.Main.DocList[0].Close.Execute(null);
        await page.Host.LayoutAsync();
        Assert.That(page.Host.Messages, Is.Empty);
        Assert.That(page.Host.Main.DocList.OfType<QDocument>(), Is.Empty);
    }
}
