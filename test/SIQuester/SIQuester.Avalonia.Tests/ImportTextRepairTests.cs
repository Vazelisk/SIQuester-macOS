using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using NUnit.Framework;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views.Workspaces.TextImport;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Step-by-step repair of fragments which do not match templates of the imported text.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class ImportTextRepairTests
{
    private static string? GetStatus(ImportTextPage page) => page.View.Get<SelectableTextBlock>("status").Text;

    private static string? GetSummary(ImportTextPage page) => page.View.Get<TextBlock>("summary").Text;

    private static bool IsShown(ImportTextPage page, string button) => page.View.Get<Button>(button).IsEffectivelyVisible;

    /// <summary>
    /// Opens the text with problems and goes to the first of them.
    /// </summary>
    internal static async Task<ImportTextPage> OpenProblemAsync(string text = ImportTextPage.TextWithProblems)
    {
        var page = await ImportTextPage.OpenAsync();
        await page.StartAsync(text);
        await page.ClickAsync("autoButton");
        Assert.That(page.View.Get<Button>("goButton").Content, Is.EqualTo("Исправить ошибки"));

        await page.ClickAsync("goButton");
        await page.Host.WaitAsync(() => page.FragmentBox.IsFocused);
        return page;
    }

    /// <summary>
    /// The final question often has no price, so it sticks to the previous one.
    /// </summary>
    [AvaloniaTest]
    public async Task QuestionWithoutPrice_IsMarked()
    {
        using var page = await ImportTextPage.OpenAsync();
        await page.StartAsync("Раунд 1\n\nКино\n100. В1\nОтвет: О1\n200. В2\nОтвет: О2\n\nФинал\n\nЛитература\nВопрос финала\nОтвет: Толстой");
        await page.ClickAsync("autoButton");

        Assert.That(GetSummary(page), Does.EndWith("Проверьте: 1 фрагмент"));
        var item = page.Reading.Fragments.Single(item => item.IsDoubtful);
        Assert.That((item.IsRead, item.IsProblem, item.Fragment.Price), Is.EqualTo((true, false, 200)));

        Assert.That(page.View.Get<TextBlock>("info").Text, Does.StartWith("Проверьте фрагменты со знаком «!»"));
        Assert.That(page.View.Get<Button>("goButton").Content, Is.EqualTo("Создать пакет"), "This is only a warning");
        await page.Host.ScreenshotAsync("import-doubtful");
    }

    [AvaloniaTest]
    public async Task Problems_AreRepairedOneByOne()
    {
        using var page = await OpenProblemAsync();

        // The first problem: the text of the fragment is corrected
        Assert.That(page.Reading.Current!.Caption, Is.EqualTo("Тема 1 · 300"));
        Assert.That(GetSummary(page), Is.EqualTo("1 раунд, 2 темы, 6 вопросов. Не распознано: 2 фрагмента"));
        Assert.That(GetStatus(page), Is.EqualTo(
            "Следующий фрагмент шаблона не обнаружен: ⏎Ответ:\n[Не подошедший шаблон: ⏎Ответ: {Ответ}]\nВ оригинальном тексте чтение закончилось там, где заканчивается подсветка текста."));
        Assert.That(page.Reading.Current.Highlights.Select(range => page.FragmentBox.Text!.Substring(range.Start, range.Length)),
            Is.EqualTo(new[] { "\n300. Вопрос без ответа", "300", "Вопрос без ответа" }));
        Assert.That(page.Reading.Templates.Items.Select(template => template.Kind), Is.EqualTo(new[] { TemplateKind.Question }), "Other templates do not affect the fragment");
        Assert.That(IsShown(page, "autoButton"), Is.False, "Templates cannot be replaced any more");

        await page.TypeAsync("\nОтвет: ответ");
        Assert.That(GetStatus(page), Is.EqualTo("Фрагмент распознан"));
        Assert.That(IsShown(page, "skipButton"), Is.False);

        // The second one is in the last fragment of the theme: names of the next theme belong to it
        page.Host.Press(Key.Enter, RawInputModifiers.Control);
        await page.Host.WaitAsync(() => page.Reading.Current.Caption == "Тема 1 · 400");
        Assert.That(page.Reading.Templates.Items.Select(template => template.Kind), Is.EqualTo(new[] { TemplateKind.Question, TemplateKind.Round, TemplateKind.Theme }));
        Assert.That(page.View.Get<Button>("goButton").Content, Is.EqualTo("Продолжить"));
        await page.Host.ScreenshotAsync("import-repair");

        await page.ClickAsync("skipButton");
        Assert.That(GetStatus(page), Is.EqualTo("Нераспознанный кусок текста будет добавлен в комментарии к теме"));
        Assert.That(GetSummary(page), Is.EqualTo("1 раунд, 2 темы, 5 вопросов. Пропущено: 1 фрагмент"));
        Assert.That(page.Host.Main.ActiveDocument, Is.Null, "The package is created only by its button");
        await page.Host.ScreenshotAsync("import-skipped");

        // The decision can be changed
        await page.ClickAsync("returnButton");
        Assert.That(page.Reading.ProblemCount, Is.EqualTo(1));
        await page.ClickAsync("skipButton");

        await page.ClickAsync("goButton");
        var package = await page.GetPackageAsync();
        Assert.That(ImportTextPage.Describe(package), Is.EqualTo(new[]
        {
            "[Раунд 1] Кино #?: 400. Ещё один вопрос без ответа",
            "100: Кто снял «Титаник»? = Джеймс Кэмерон",
            "200: Назовите фильм о восстании рабов, получивший пять «Оскаров» в 2001 году, и его режиссёра = Гладиатор #Ридли Скотт",
            "300: Вопрос без ответа = Ответ",
            "[Раунд 1] Музыка",
            "100: У этого инструмента обычно шесть струн = Гитара ^Книга",
            "200: У рояля их 88 = Клавиши"
        }));
        Assert.That(package.Info.Comments.Text, Is.EqualTo("Кубок города. Собрано из писем участников."));
        Assert.That(page.Host.Messages[^1], Is.EqualTo(
            "Импорт завершён: 1 раунд, 2 темы, 5 вопросов.\nНачало текста помещено в комментарии к пакету.\nПропущенные фрагменты помещены в комментарии."));
    }

    [AvaloniaTest]
    public async Task ChangedTemplate_BecomesNewVariant()
    {
        var text = ImportTextPage.TextWithProblems.Replace("300. Вопрос без ответа", "300. Вопрос >> первый ответ").Replace("400. Ещё один вопрос без ответа", "400. Ещё вопрос >> второй ответ");
        using var page = await OpenProblemAsync(text);
        var variants = page.Reading.Templates.Items[0].Variants.Count;

        var template = page.TemplateBox(TemplateKind.Question);
        template.Focus();
        template.SelectAll();
        await page.TypeAsync("\n{Стоимость}. {Вопрос} >> {Ответ}");
        Assert.That(page.Reading.Templates.Items[0].Variants, Has.Count.EqualTo(variants + 1), "Previous variants are kept");
        Assert.That(page.Reading.ProblemCount, Is.EqualTo(0), "One template corrects all similar fragments");

        await page.ClickAsync("goButton");
        Assert.That(ImportTextPage.Describe(await page.GetPackageAsync()), Has.Some.EqualTo("300: Вопрос = Первый ответ").And.Some.EqualTo("400: Ещё вопрос = Второй ответ")
            .And.Some.EqualTo("100: Кто снял «Титаник»? = Джеймс Кэмерон"));
    }

    [AvaloniaTest]
    public async Task SkippedFragments_KeepNamesOfThemes()
    {
        using var page = await OpenProblemAsync();
        await page.ClickAsync("skipAllButton");
        Assert.That(page.Reading.Fragments.Count(item => item.IsSkipped), Is.EqualTo(2));
        Assert.That(IsShown(page, "skipAllButton"), Is.False);

        await page.ClickAsync("goButton");
        Assert.That(ImportTextPage.Describe(await page.GetPackageAsync()).Where(line => line.StartsWith('[')), Is.EqualTo(new[]
        {
            "[Раунд 1] Кино #?: 300. Вопрос без ответа⏎?: 400. Ещё один вопрос без ответа",
            "[Раунд 1] Музыка"
        }));
    }

    [AvaloniaTest]
    public async Task SkippedFragment_IsUsed_WhenTemplatesSuitIt()
    {
        using var page = await OpenProblemAsync();
        await page.ClickAsync("skipButton");
        Assert.That(page.Reading.Current!.Caption, Is.EqualTo("Тема 1 · 400"), "The next problem is shown");

        var template = page.TemplateBox(TemplateKind.Question);
        template.Focus();
        template.SelectAll();
        await page.TypeAsync("\n{Стоимость}. {Вопрос}");
        Assert.That(page.Reading.SkippedCount, Is.EqualTo(0));
        Assert.That(page.Reading.ProblemCount, Is.EqualTo(0));
    }

    [AvaloniaTest]
    public async Task Undo_ActsOnlyOnCurrentFragment()
    {
        using var page = await OpenProblemAsync();
        await page.TypeAsync("\nОтвет: да");
        var list = page.View.Get<ListBox>("fragments");
        await page.ClickAsync(list.ContainerFromIndex(1)!);
        Assert.That(page.FragmentBox.Text, Is.EqualTo("\n100. Кто снял «Титаник»?\nОтвет: Джеймс Кэмерон"));

        page.FragmentBox.Focus();
        page.Host.Press(Key.Z, RawInputModifiers.Control);
        await page.Host.LayoutAsync();
        Assert.That(page.FragmentBox.Text, Is.EqualTo("\n100. Кто снял «Титаник»?\nОтвет: Джеймс Кэмерон"), "The text of another fragment must not appear here");

        page.FragmentBox.CaretIndex = page.FragmentBox.Text!.Length;
        await page.TypeAsync("!");
        page.Host.Press(Key.Z, RawInputModifiers.Control);
        Assert.That(page.Reading.Fragments[1].Text, Does.EndWith("Кэмерон"));
        Assert.That(page.Reading.Fragments[3].Text, Does.EndWith("Ответ: да"));
    }

    [AvaloniaTest]
    public async Task Return_KeepsCorrectionsAndTemplates()
    {
        using var page = await OpenProblemAsync();
        await page.TypeAsync("\nОтвет: да");
        await page.ClickAsync("backButton");
        Assert.That(page.TextBox.Text, Is.EqualTo(ImportTextPage.TextWithProblems.ReplaceLineEndings("\n").Replace("300. Вопрос без ответа", "300. Вопрос без ответа\nОтвет: да")));
        await page.Host.WaitAsync(() => page.TextBox.IsFocused);

        await page.ClickAsync("startButton");
        Assert.That(GetSummary(page), Does.EndWith("Не распознано: 1 фрагмент"));
        Assert.That(IsShown(page, "autoButton"), Is.True);
    }

    [AvaloniaTest]
    public async Task Problem_IsScrolledIntoView_InLongText()
    {
        var text = TextImportEngineTests.CreateSnsText(40).Replace("Ответ: О305", "Отв О305");
        using var page = await OpenProblemAsync(text);
        Assert.That(page.Reading.Current!.Caption, Is.EqualTo("Тема 30 · 50"));

        var list = page.View.Get<ListBox>("fragments");
        await page.Host.WaitAsync(() => list.ContainerFromItem(page.Reading.Current) != null);
        var item = list.ContainerFromItem(page.Reading.Current)!;
        var top = item.TranslatePoint(default, list)!.Value.Y;
        Assert.That(top, Is.GreaterThanOrEqualTo(0));
        Assert.That(top + item.Bounds.Height, Is.LessThanOrEqualTo(list.Bounds.Height + 1));
    }
}
