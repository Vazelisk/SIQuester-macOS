using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using NUnit.Framework;
using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Model;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Commands of the active node and of the edited list.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class ContextToolbarTests
{
    private static string[] GetHints(Control row, bool enabledOnly = false) =>
        [.. row.FindAll<Button>()
            .Where(button => button.IsEffectivelyVisible && (!enabledOnly || button.IsEffectivelyEnabled))
            .Select(button => (string)ToolTip.GetTip(button)!)];

    private static string? GetTitle(Control row) => row.FindAll<TextBlock>().First().Text;

    private static ContentItemsViewModel GetContent(QuestionViewModel question, string parameter = QuestionParameterNames.Question) =>
        question.Parameters.First(item => item.Key == parameter).Value.ContentValue!;

    private static async Task SelectAsync(DocumentTestPage page, object? item)
    {
        page.Document.ActiveItem = item;
        await page.Host.LayoutAsync();
    }

    private static readonly string[] InfoHints = ["Авторы", "Источники", "Комментарии"];

    [AvaloniaTest]
    public async Task NodeRow_ShowsCommandsInOriginalOrder()
    {
        using var page = await DocumentTestPage.OpenAsync(TestPackages.CreateSimple());
        var row = page.View.contextToolbar.nodeRow;
        var package = page.Document.Package;

        Assert.That(GetTitle(row), Is.EqualTo("Пакет"));
        Assert.That(GetHints(row), Is.EqualTo((string[])[
            "Добавить раунд (⌘↩)", "Сгенерировать темы при помощи GPT", "Задать стоимости", "Поменять язык", "Задать логотип",
            .. InfoHints, "Копировать данные", "Вставить данные"]));

        await page.NavigateAsync(package.Rounds[0]);
        Assert.That(GetTitle(row), Is.EqualTo("Раунд"));
        Assert.That(GetHints(row), Is.EqualTo((string[])[
            "Добавить тему (⌘↩)", "Дублировать раунд (⌘D)", "Удалить раунд (⌘⌫)", "Задать стоимости", .. InfoHints]));

        await page.NavigateAsync(package.Rounds[0].Themes[0]);
        Assert.That(GetTitle(row), Is.EqualTo("Тема"));
        Assert.That(GetHints(row), Is.EqualTo((string[])[
            "Добавить вопрос (⌘↩)", "Добавить пустой вопрос", "Сгенерировать вопросы при помощи GPT", "Дублировать тему (⌘D)", "Удалить тему (⌘⌫)",
            "Отсортировать вопросы по стоимости", "Перемешать вопросы и стоимости", "Задать стоимости", .. InfoHints]));

        await page.NavigateAsync(package.Rounds[0].Themes[0].Questions[0]);
        Assert.That(GetTitle(row), Is.EqualTo("Вопрос"));
        Assert.That(GetHints(row), Is.EqualTo((string[])[
            "Добавить текст (⌘↩)", "Дублировать вопрос (⌘D)", "Удалить вопрос (⌘⌫)", "Сделать пустым", "Тип вопроса", "Тип ответа", "Добавить сложный ответ",
            "Неправильные ответы", "Задать время на ответ", "Предпросмотр вопроса (⌘P)", .. InfoHints, "Комментарии ведущему"]));
    }

    [AvaloniaTest]
    public async Task NodeRow_FollowsStateOfNode()
    {
        using var page = await DocumentTestPage.OpenAsync(TestPackages.CreateSimple());
        var row = page.View.contextToolbar.nodeRow;
        var question = page.Document.Package.Rounds[0].Themes[0].Questions[0];

        Assert.That(GetHints(row, true), Has.None.Contains("GPT").And.None.EqualTo("Авторы"), "GPT is off, the package has an author");
        AppSettings.Default.UseGPT = true;
        await page.Host.LayoutAsync();
        Assert.That(GetHints(row, true), Has.Some.Contains("GPT"));

        await page.NavigateAsync(question);
        question.Parameters.AddAnswer(new StepParameterViewModel(question, new StepParameter { Type = StepParameterTypes.Content, ContentValue = [] }));
        question.Wrong.Add("Неверно");
        question.AnswerDuration = 10;
        question.Info.Comments.Text = "Комментарий";
        await page.Host.LayoutAsync();

        Assert.That(GetHints(row), Does.Contain("Удалить сложный ответ").And.Not.Contain("Добавить сложный ответ"));
        Assert.That(GetHints(row, true), Has.No.Member("Неправильные ответы").And.No.Member("Задать время на ответ").And.No.Member("Комментарии"));

        question.SetAnswerType.Execute(StepParameterValues.SetAnswerTypeType_ManagedByClient);
        await page.Host.LayoutAsync();
        Assert.That(GetHints(row), Has.No.Member("Неправильные ответы"));

        question.SwitchEmpty.Execute(null);
        await page.Host.LayoutAsync();
        Assert.That(GetHints(row), Is.EqualTo(new[] { "Добавить текст (⌘↩)", "Дублировать вопрос (⌘D)", "Удалить вопрос (⌘⌫)", "Сделать непустым" }));
        Assert.That(GetHints(row, true), Has.No.Member("Добавить текст (⌘↩)"), "There is nothing to add a text to");
    }

    [AvaloniaTest]
    public async Task ItemRow_ShowsCommandsOfContent()
    {
        using var page = await DocumentTestPage.OpenDemoAsync();
        var row = page.View.contextToolbar.itemRow;
        var question = page.Document.Package.Rounds[0].Themes[1].Questions.First(item => GetContent(item).Any(content => content.Model.Type == ContentTypes.Image));
        var content = GetContent(question);
        Assert.That(page.View.contextToolbar.itemHint.IsVisible, Is.True);

        await page.NavigateAsync(question);
        await SelectAsync(page, content);
        Assert.That(page.View.contextToolbar.itemHint.IsVisible, Is.False);
        Assert.That(GetTitle(row), Is.EqualTo("Содержимое вопроса"));

        string[] hints =
        [
            "Переместить выше", "Добавить текст", "Добавить устный текст", "Добавить изображение", "Добавить аудио", "Добавить видео", "Добавить HTML",
            "Поменять тип (на устный или обратно)", "Удалить", "Указать временной интервал", "Объединить со следующим (играть одновременно)",
            "Свернуть медиа", "Развернуть медиа", "Выгрузить медиа…", "Перейти к файлу", "Переместить ниже"
        ];

        Assert.That(GetHints(row), Is.EqualTo(hints));
        Assert.That(GetHints(row, true), Is.EqualTo(new[]
        {
            "Добавить текст", "Добавить устный текст", "Добавить изображение", "Добавить аудио", "Добавить видео", "Добавить HTML",
            "Поменять тип (на устный или обратно)", "Удалить"
        }), "Commands of an item are not available without a current item");

        content.CurrentItem = content.First(item => item.Model.Type == ContentTypes.Image);
        content.CurrentItem.Model.WaitForFinish = true;
        content.CurrentItem.Model.Duration = TimeSpan.Zero;
        await page.Host.LayoutAsync();
        Assert.That(GetHints(row, true), Is.SupersetOf(new[] { "Указать временной интервал", "Объединить со следующим (играть одновременно)", "Свернуть медиа", "Выгрузить медиа…", "Перейти к файлу" }));

        page.Click(DocumentTestPage.FindButton(row, "Объединить со следующим"));
        Assert.That(content.CurrentItem.Model.WaitForFinish, Is.False);
        await page.Host.LayoutAsync();
        Assert.That(GetHints(row), Does.Contain("Отсоединить от следующего"));

        page.Click(DocumentTestPage.FindButton(row, "Свернуть медиа"));
        Assert.That(content.CurrentItem.IsExpanded, Is.False);

        page.Click(DocumentTestPage.FindButton(row, "Перейти к файлу"));
        Assert.That((page.Document.IsSideOpened, page.Document.SideIndex, page.Document.Images.CurrentFile?.Name), Is.EqualTo((true, 2, content.CurrentItem.Model.Value)));
    }

    [AvaloniaTest]
    public async Task ItemRow_ShowsCommandsOfOptionAndAnswers()
    {
        using var page = await DocumentTestPage.OpenAsync(TestPackages.CreateSimple());
        var row = page.View.contextToolbar.itemRow;
        var question = page.Document.Package.Rounds[0].Themes[0].Questions[0];
        await page.NavigateAsync(question);

        string[] media = ["Добавить изображение", "Добавить аудио", "Добавить видео", "Добавить HTML"];
        string[] answers(params string[] items) => ["Переместить левее", "Добавить ответ", .. items, "Удалить ответ", "Дополнительно", "Переместить правее"];

        await SelectAsync(page, question.Right);
        Assert.That(GetTitle(row), Is.EqualTo("Правильные ответы"));
        Assert.That(GetHints(row), Is.EqualTo(answers(media)));
        Assert.That(GetHints(row, true), Has.No.Member("Удалить ответ"), "The last right answer cannot be removed");

        question.AddComplexAnswer.Execute(null);
        await page.Host.LayoutAsync(200);
        Assert.That(GetTitle(row), Is.EqualTo("Сложный ответ"), "The user is going to fill it");

        await SelectAsync(page, question.Right);
        Assert.That(GetHints(row), Is.EqualTo(answers()), "The question already has a complex answer");

        await SelectAsync(page, question.Wrong);
        Assert.That(GetTitle(row), Is.EqualTo("Неправильные ответы"));
        Assert.That(GetHints(row), Is.EqualTo(answers()));

        question.SetAnswerType.Execute(StepParameterValues.SetAnswerTypeType_Select);
        await SelectAsync(page, question.AnswerOptions!.GroupValue![0].Value.ContentValue);
        Assert.That(GetTitle(row), Is.EqualTo("Вариант ответа"));
        Assert.That(GetHints(row), Is.EqualTo(new[]
        {
            "Переместить выше", "Добавить текст", "Добавить изображение", "Удалить", "Свернуть медиа", "Развернуть медиа", "Выгрузить медиа…", "Перейти к файлу", "Переместить ниже"
        }));
    }

    [AvaloniaTest]
    public async Task ItemRow_ShowsCommandsOfAuthorsAndLogo()
    {
        using var page = await DocumentTestPage.OpenDemoAsync();
        var row = page.View.contextToolbar.itemRow;
        var package = page.Document.Package;

        await SelectAsync(page, package.Info.Authors);
        Assert.That(GetTitle(row), Is.EqualTo("Авторы"));
        Assert.That(GetHints(row), Is.EqualTo(new[] { "Переместить левее", "Добавить", "Удалить", "Переместить правее" }), "There is nobody to refer to");

        page.Document.Authors.Collection.Add(new AuthorInfo { Id = "id1", Name = "Иван", Surname = "Петров" });
        await page.Host.LayoutAsync();
        Assert.That(GetHints(row), Is.EqualTo(new[] { "Переместить левее", "Добавить", "Ссылка", "Удалить", "Переместить правее" }));

        await page.ChooseAsync(await page.OpenMenuAsync(DocumentTestPage.FindButton(row, "Ссылка")), "Иван Петров");
        Assert.That(package.Info.Authors, Is.EqualTo(new[] { "@id1" }));

        await SelectAsync(page, package.Rounds[0].Info.Sources);
        Assert.That(GetTitle(row), Is.EqualTo("Источники"));
        Assert.That(GetHints(row), Has.No.Member("Ссылка"));

        await SelectAsync(page, package);
        Assert.That((GetTitle(row), GetHints(row).Single()), Is.EqualTo(("Логотип пакета", "Удалить логотип")));
        page.Click(DocumentTestPage.FindButton(row, "Удалить логотип"));
        Assert.That(package.Model.Logo, Is.Empty);
        page.Undo();
        Assert.That(package.Model.Logo, Is.Not.Empty);
    }

    [AvaloniaTest]
    public async Task Rows_KeepTheirHeight()
    {
        using var page = await DocumentTestPage.OpenAsync(TestPackages.CreateSimple());
        var height = page.View.contextToolbar.Bounds.Height;
        var question = page.Document.Package.Rounds[0].Themes[0].Questions[0];

        foreach (var (node, item) in new (IItemViewModel, object?)[] { (question, question.Right), (question, GetContent(question)), (question.OwnerTheme!, null), (question.OwnerTheme!.OwnerRound!, null) })
        {
            await page.NavigateAsync(node);
            await SelectAsync(page, item);
            Assert.That(page.View.contextToolbar.Bounds.Height, Is.EqualTo(height));
        }
    }

    [AvaloniaTest]
    public async Task AllCommands_FitNarrowWindow()
    {
        using var page = await DocumentTestPage.OpenAsync(TestPackages.CreateSimple(), 760);
        var question = page.Document.Package.Rounds[0].Themes[0].Questions[0];
        await page.NavigateAsync(question);

        foreach (var item in new object[] { GetContent(question), question.Right })
        {
            await SelectAsync(page, item);
            var buttons = page.View.contextToolbar.FindAll<Button>().Where(button => button.IsEffectivelyVisible).ToArray();
            Assert.That(buttons.All(page.IsReachable), Is.True);
        }

        await page.Host.ScreenshotAsync("context-narrow");
    }
}
