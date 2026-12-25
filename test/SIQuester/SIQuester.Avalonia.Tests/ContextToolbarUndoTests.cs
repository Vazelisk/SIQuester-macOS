using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using NUnit.Framework;
using SIPackages.Core;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Model;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Every command of the context toolbar is a single undo step.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class ContextToolbarUndoTests
{
    private static ContentItemsViewModel GetContent(QuestionViewModel question) =>
        question.Parameters.First(item => item.Key == QuestionParameterNames.Question).Value.ContentValue!;

    /// <summary>
    /// Opens a package without its editors: they react to commands and undo in their own way, and only commands are checked here.
    /// </summary>
    private static async Task<DocumentTestPage> OpenAsync(string package)
    {
        var page = await DocumentTestPage.OpenAsync(package);
        await page.ShowEditorAsync(new Panel());
        return page;
    }

    /// <summary>
    /// Gets the content of the package. Empty items are not written to XML, so lists are compared separately.
    /// </summary>
    private static string GetState(DocumentTestPage page) => page.GetXml() + string.Join(';', page.Document.Package.Rounds
        .SelectMany(round => round.Themes.SelectMany(theme => theme.Questions.Cast<IItemViewModel>().Prepend(theme)).Prepend(round))
        .Prepend(page.Document.Package)
        .Select(node => $"{node.Info.Authors.Count},{node.Info.Sources.Count},{(node as QuestionViewModel)?.Right.Count},{(node as QuestionViewModel)?.Wrong.Count}"));

    /// <summary>
    /// Checks that everything changed by the command can be reverted and repeated in one step.
    /// </summary>
    private static async Task CheckSingleStepAsync(DocumentTestPage page, string hint, Func<Task> execute)
    {
        var before = GetState(page);
        await execute();
        await page.Host.LayoutAsync();
        var after = GetState(page);
        Assert.That(after, Is.Not.EqualTo(before), $"\"{hint}\" must change the package");

        page.Undo();
        Assert.That(GetState(page), Is.EqualTo(before), $"\"{hint}\" must be a single undo step");

        page.Redo();
        Assert.That(GetState(page), Is.EqualTo(after), $"\"{hint}\" must be repeated");
        page.Undo();
    }

    private static Task ClickSingleStepAsync(DocumentTestPage page, string hint) => CheckSingleStepAsync(page, hint, () =>
    {
        page.Click(DocumentTestPage.FindButton(page.View.contextToolbar, hint));
        return Task.CompletedTask;
    });

    private static Task ChooseSingleStepAsync(DocumentTestPage page, string hint, string item) =>
        CheckSingleStepAsync(page, $"{hint}: {item}", async () =>
            await page.ChooseAsync(await page.OpenMenuAsync(DocumentTestPage.FindButton(page.View.contextToolbar, hint)), item));

    [AvaloniaTest]
    public async Task CommandsOfNodes_AreSingleSteps()
    {
        using var page = await OpenAsync(TestPackages.CreateSimple(2, 2, 3));
        var package = page.Document.Package;

        foreach (var hint in new[] { "Добавить раунд", "Поменять язык", "Источники", "Комментарии" })
        {
            await page.NavigateAsync(package);
            await ClickSingleStepAsync(page, hint);
        }

        AppSettings.Default.CreateQuestionsWithTheme = true;

        foreach (var hint in new[] { "Добавить тему", "Дублировать раунд", "Удалить раунд", "Авторы" })
        {
            await page.NavigateAsync(package.Rounds[0]);
            await ClickSingleStepAsync(page, hint);
        }

        foreach (var hint in new[] { "Добавить вопрос", "Добавить пустой вопрос", "Дублировать тему", "Удалить тему", "Источники" })
        {
            await page.NavigateAsync(package.Rounds[0].Themes[0]);
            await ClickSingleStepAsync(page, hint);
        }

        foreach (var node in new IItemViewModel[] { package, package.Rounds[0], package.Rounds[0].Themes[0] })
        {
            await page.NavigateAsync(node);
            await ChooseSingleStepAsync(page, "Задать стоимости", "10 +10");
        }
    }

    [AvaloniaTest]
    public async Task CommandsOfQuestion_AreSingleSteps()
    {
        using var page = await OpenAsync(TestPackages.CreateSimple());
        var question = page.Document.Package.Rounds[0].Themes[0].Questions[1];

        foreach (var hint in new[]
        {
            "Добавить текст", "Дублировать вопрос", "Сделать пустым", "Добавить сложный ответ", "Неправильные ответы", "Задать время на ответ",
            "Авторы", "Источники", "Комментарии ведущему", "Удалить вопрос"
        })
        {
            await page.NavigateAsync(question);
            await ClickSingleStepAsync(page, hint);
        }

        foreach (var (hint, item) in new[]
        {
            ("Тип вопроса", "С секретом"), ("Тип вопроса", "Для всех"), ("Тип вопроса", "Другой"), ("Тип ответа", "Выбор из вариантов"), ("Тип ответа", "Число")
        })
        {
            await page.NavigateAsync(question);
            await ChooseSingleStepAsync(page, hint, item);
        }
    }

    [AvaloniaTest]
    public async Task CommandsOfContent_AreSingleSteps()
    {
        using var page = await OpenAsync(TestPackages.CreateSimple());
        var question = page.Document.Package.Rounds[0].Themes[0].Questions[0];
        await page.NavigateAsync(question);
        var content = GetContent(question);

        async Task checkAsync(string hint, int position)
        {
            page.Document.ActiveItem = null;
            page.Document.ActiveItem = content;
            content.CurrentPosition = position;
            await page.Host.LayoutAsync();
            await ClickSingleStepAsync(page, hint);
        }

        await checkAsync("Добавить текст", 0);
        await checkAsync("Поменять тип", 0);
        await checkAsync("Указать временной интервал", 0);
        await checkAsync("Удалить", 0);

        // An empty text is replaced with the oral one: two changes of the list
        content[0].Model.Value = "";
        await checkAsync("Добавить устный текст", 0);
    }
}
