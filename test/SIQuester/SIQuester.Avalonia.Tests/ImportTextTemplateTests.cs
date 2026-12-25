using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using NUnit.Framework;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views.Workspaces.TextImport;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Templates of the text import and their editing.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class ImportTextTemplateTests
{
    private const string Text = "Кино\n100 - Кто снял «Титаник» - Кэмерон\n200 - Кто снял «Дюну» - Вильнёв";

    private static readonly string[] Result = ["[Коллекция тем] Кино", "100: Кто снял «Титаник» = Кэмерон", "200: Кто снял «Дюну» = Вильнёв"];

    private static async Task<ImportTextPage> OpenTemplatesAsync(string text = Text)
    {
        var page = await ImportTextPage.OpenAsync();
        await page.StartAsync(text);
        return page;
    }

    private static Button GetButton(ImportTextPage page, TemplateKind kind, string name) =>
        page.TemplateBox(kind).FindAncestor<TemplateEditor>()!.Get<Button>(name);

    [AvaloniaTest]
    public async Task Templates_AreWrittenByHand()
    {
        using var page = await OpenTemplatesAsync();
        var question = page.TemplateBox(TemplateKind.Question);
        var template = page.Reading.Templates.Items.First(item => item.Kind == TemplateKind.Question);

        // The first object is inserted from the menu, others are typed
        question.Focus();
        page.Host.Press(Key.Enter);
        await page.ClickAsync(GetButton(page, TemplateKind.Question, "objectButton"));
        await page.Host.ScreenshotAsync("import-menu");
        await page.ClickMenuItemAsync(GetButton(page, TemplateKind.Question, "objectButton"), "Стоимость");
        await page.Host.WaitAsync(() => question.IsFocused);
        await page.TypeAsync(" - {Вопрос} - {Отв");
        Assert.That(question.Text, Is.EqualTo("\n{Стоимость} - {Вопрос} - {Отв"));
        Assert.That(template.Error, Is.EqualTo("Не закрыта скобка {"));
        Assert.That(page.View.Get<Button>("goButton").IsEffectivelyEnabled, Is.False);

        await page.TypeAsync("ет}");
        Assert.That(template.Error, Is.Null);
        Assert.That(template.Highlights.Select(range => question.Text!.Substring(range.Start, range.Length)), Is.EqualTo(new[] { "{Стоимость}", "{Вопрос}", "{Ответ}" }));

        page.TemplateBox(TemplateKind.Theme).Focus();
        await page.TypeAsync("{Тема}");
        Assert.That(page.Reading.Fragments.Select(item => item.IsRead), Is.All.True);

        await page.ClickAsync("goButton");
        Assert.That(ImportTextPage.Describe(await page.GetPackageAsync()), Is.EqualTo(Result));
    }

    [AvaloniaTest]
    public async Task OptionalFragment_WrapsSelection()
    {
        using var page = await OpenTemplatesAsync();
        var box = page.TemplateBox(TemplateKind.Question);
        box.Focus();
        await page.TypeAsync("{Ответ}\nИсточник: {Источник}");

        box.SelectionStart = "{Ответ}".Length;
        box.SelectionEnd = box.Text!.Length;
        await page.ClickAsync(GetButton(page, TemplateKind.Question, "optionalButton"));
        Assert.That(box.Text, Is.EqualTo("{Ответ}[\nИсточник: {Источник}]"));

        // Without a selection the caret is placed between the brackets
        box.CaretIndex = box.Text.Length;
        await page.ClickAsync(GetButton(page, TemplateKind.Question, "optionalButton"));
        await page.TypeAsync("{Мусор}");
        Assert.That(box.Text, Is.EqualTo("{Ответ}[\nИсточник: {Источник}][{Мусор}]"));
    }

    [AvaloniaTest]
    public async Task WholeTemplate_IsCutCopiedAndPasted()
    {
        using var page = await OpenTemplatesAsync();
        var question = page.TemplateBox(TemplateKind.Question);
        question.Focus();
        await page.TypeAsync("\n{Вопрос}");

        await page.ClickAsync(GetButton(page, TemplateKind.Question, "copyButton"));
        Assert.That(MacClipboardService.TryGetText()?.ReplaceLineEndings("\n"), Is.EqualTo("\n{Вопрос}"));

        await page.ClickAsync(GetButton(page, TemplateKind.Question, "cutButton"));
        Assert.That(question.Text, Is.Empty);

        await page.ClickAsync(GetButton(page, TemplateKind.Theme, "pasteButton"));
        Assert.That(page.TemplateBox(TemplateKind.Theme).Text, Is.EqualTo("\n{Вопрос}"));
        Assert.That(page.Reading.Templates.Items.First(item => item.Kind == TemplateKind.Theme).Error, Does.StartWith("Неизвестный объект {Вопрос}. Здесь можно использовать: Тема, Автор"));
    }

    [AvaloniaTest]
    public async Task Variants_AreAddedSelectedAndRemoved()
    {
        using var page = await OpenTemplatesAsync(Text + "\n300. Кто снял «Начало»?\nОтвет: Нолан");
        page.TemplateBox(TemplateKind.Theme).Focus();
        await page.TypeAsync("{Тема}");
        var box = page.TemplateBox(TemplateKind.Question);
        box.Focus();
        await page.TypeAsync("\n{Стоимость} - {Вопрос} - {Ответ}");
        Assert.That(page.Reading.ProblemCount, Is.EqualTo(1));
        Assert.That(GetButton(page, TemplateKind.Question, "variantsButton").IsVisible, Is.False);

        await page.ClickAsync(GetButton(page, TemplateKind.Question, "addButton"));
        await page.Host.WaitAsync(() => box.IsFocused);
        box.SelectAll();
        await page.TypeAsync("\n{Стоимость}. {Вопрос}\nОтвет: {Ответ}");
        Assert.That(page.Reading.ProblemCount, Is.EqualTo(0), "Both formats are read");

        var variants = GetButton(page, TemplateKind.Question, "variantsButton");
        await page.ClickAsync(variants);
        await page.ClickMenuItemAsync(variants, "⏎{Стоимость} - {Вопрос} - {Ответ}");
        Assert.That(box.Text, Is.EqualTo("\n{Стоимость} - {Вопрос} - {Ответ}"));

        box.Focus();
        page.Host.Press(Key.Z, RawInputModifiers.Control);
        Assert.That(box.Text, Is.EqualTo("\n{Стоимость} - {Вопрос} - {Ответ}"), "The text of another variant must not appear here");

        await page.ClickAsync(variants);
        await page.ClickMenuItemAsync(variants, "Удалить этот вариант");
        Assert.That(box.Text, Is.EqualTo("\n{Стоимость}. {Вопрос}\nОтвет: {Ответ}"));
        Assert.That(variants.IsVisible, Is.False);
        Assert.That(page.Reading.ProblemCount, Is.EqualTo(2));
    }
}
