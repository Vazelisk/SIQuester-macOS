using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using NUnit.Framework;
using SIQuester.Mac.Services;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views.Workspaces.TextImport;
using System.Text.Json;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Ready templates of the text import and texts from different programs.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class ImportTextFormatTests
{
    private const string Text = "Кино\n100 - Кто снял «Титаник» - Кэмерон\n200 - Кто снял «Дюну» - Вильнёв";

    private static async Task<ImportTextPage> OpenAsync(string text)
    {
        var page = await ImportTextPage.OpenAsync();
        await page.StartAsync(text);
        return page;
    }

    [AvaloniaTest]
    public async Task StandardAndLastTemplates_AreLoaded()
    {
        using (var page = await OpenAsync(TextImportEngineTests.CreateSnsText(2, 3)))
        {
            await page.ClickAsync("snsButton");
            Assert.That(page.TemplateBox(TemplateKind.Theme).Text, Is.EqualTo("\nТема: {Тема}[\nАвтор: {Автор}]"));
            await page.ClickAsync("goButton");
            Assert.That((await page.GetPackageAsync()).Rounds[0].Themes.Select(theme => theme.Questions.Count), Is.EqualTo(new[] { 3, 3 }));
        }

        // The user changes templates and imports another text of the same author later
        using (var page = await OpenAsync(Text))
        {
            page.TemplateBox(TemplateKind.Question).Focus();
            await page.TypeAsync("\n{Стоимость} - {Вопрос} - {Ответ}");
            page.TemplateBox(TemplateKind.Theme).Focus();
            await page.TypeAsync("{Тема}");
            await page.ClickAsync("goButton");
            await page.GetPackageAsync();
        }

        using (var page = await OpenAsync(Text))
        {
            await page.ClickAsync("lastButton");
            await page.ClickAsync("goButton");
            Assert.That(ImportTextPage.Describe(await page.GetPackageAsync()), Is.EqualTo(new[] { "[Коллекция тем] Кино", "100: Кто снял «Титаник» = Кэмерон", "200: Кто снял «Дюну» = Вильнёв" }));
        }

        // Names of objects depend on the interface language, so templates written in another one are useless
        var file = Path.Combine(AppEnvironment.DataFolder, "textimport.json");
        File.WriteAllText(file, JsonSerializer.Serialize(new TemplateSet { Variants = new Dictionary<TemplateKind, IReadOnlyList<string>> { [TemplateKind.Question] = ["{Question}"] } }));

        using (var page = await OpenAsync(Text))
        {
            Assert.That(page.View.Get<Button>("lastButton").IsVisible, Is.False);
        }
    }

    [AvaloniaTest]
    public async Task SeparateAnswers_AreJoinedWithQuestions()
    {
        const string SeparateText = "Столицы\n10. Франция\n20. Италия\n30. Польша\nОтветы:\n10. Париж\n20. Рим\n30. Варшава\n\nРеки\n10. Египет\n20. Англия\nОтветы:\n10. Нил\n20. Темза";
        using var page = await OpenAsync(SeparateText);
        var logicBox = page.View.Get<CheckBox>("logicBox");
        Assert.That(page.Reading.Templates.Items, Has.Count.EqualTo(4));

        // The correction of the fragment survives the change of the order
        page.Reading.Current = page.Reading.Fragments[1];
        await page.Host.LayoutAsync();
        page.FragmentBox.Focus();
        page.FragmentBox.CaretIndex = page.FragmentBox.Text!.Length;
        await page.TypeAsync(" (страна)");

        await page.ClickAsync(logicBox);
        Assert.That(page.Reading.Templates.Items.Select(template => template.Name), Is.EqualTo(new[] { "Пакет", "Раунд", "Тема", "Вопрос", "Разделитель", "Ответ" }));
        await page.ClickAsync(logicBox);

        await page.ClickAsync("autoButton");
        Assert.That(logicBox.IsChecked, Is.False, "The order is found automatically");
        Assert.That(page.Reading.Fragments[4].Caption, Is.EqualTo("Тема 1 · ответ 10"));
        Assert.That(page.View.Get<TextBlock>("summary").Text, Is.EqualTo("2 темы, 5 вопросов"));
        await page.Host.ScreenshotAsync("import-separate");

        await page.ClickAsync("goButton");
        Assert.That(ImportTextPage.Describe(await page.GetPackageAsync()), Is.EqualTo(new[]
        {
            "[Коллекция тем] Столицы", "10: Франция (страна) = Париж", "20: Италия = Рим", "30: Польша = Варшава",
            "[Коллекция тем] Реки", "10: Египет = Нил", "20: Англия = Темза",
        }));
    }

    [AvaloniaTest]
    public async Task ButtonPastesText_FromWordProcessors()
    {
        var file = Path.Combine(TestEnvironment.CreateFolder(), "Файл.txt");
        await File.WriteAllTextAsync(file, Text);
        using var page = await ImportTextPage.OpenAsync(file);

        // Line breaks and invisible characters of word processors and web pages
        MacClipboardService.SetText("Т\u2028\u200B100. Вопрос\u2028Ответ: да\v\uFEFF200. Воп\u00ADрос\rОтвет: нет");
        await page.ClickAsync("pasteButton");
        Assert.That(page.View.Get<TextBlock>("fileName").IsEffectivelyVisible, Is.False, "The text does not belong to the file");

        await page.ClickAsync("startButton");
        await page.ClickAsync("autoButton");
        await page.ClickAsync("goButton");
        Assert.That(ImportTextPage.Describe(await page.GetPackageAsync()), Is.EqualTo(new[] { "[Коллекция тем] Т", "100: Вопрос = Да", "200: Вопрос = Нет" }));
        Assert.That(page.Host.Document.Document.Package.Name, Is.EqualTo("Безымянный"));
    }

    [AvaloniaTest]
    public async Task Markdown_IsRemoved()
    {
        using var page = await ImportTextPage.OpenAsync();
        await page.StartAsync("## Кино\n\n**100.** Кто снял «Титаник»?\n**Ответ:** Кэмерон\n\n**200.** Замените х**ню словом\n**Ответ:** ерунда");
        await page.ClickAsync("autoButton");
        await page.ClickAsync("goButton");
        Assert.That(ImportTextPage.Describe(await page.GetPackageAsync()), Is.EqualTo(new[]
        {
            "[Коллекция тем] Кино", "100: Кто снял «Титаник»? = Кэмерон", "200: Замените х**ню словом = Ерунда"
        }));
    }
}
