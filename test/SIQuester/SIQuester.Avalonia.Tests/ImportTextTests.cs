using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using NUnit.Framework;
using SIPackages;
using SIQuester.Mac.Controls;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views.Workspaces.TextImport;
using SIQuester.Model;
using System.Text;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Import of a text: from the source to the created package.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class ImportTextTests
{
    private const string Text = """
        Кубок города

        Раунд 1

        Кино
        100. Кто снял «Титаник»?
        Ответ: Джеймс Кэмерон
        Зачёт: Кэмерон
        200. Кто снял «Аватар»?
        Ответ: он же
        Комментарий: да, снова он

        Финал

        Музыка
        100. Сколько клавиш у рояля?
        Ответ: 88
        Источник: книга
        200. Сколько струн у скрипки?
        Ответ: 4
        """;

    private static readonly string[] Result =
    [
        "[Раунд 1] Кино",
        "100: Кто снял «Титаник»? = Джеймс Кэмерон / Кэмерон",
        "200: Кто снял «Аватар»? = Он же #Да, снова он",
        "[Финал] Музыка",
        "100: Сколько клавиш у рояля? = 88 ^Книга",
        "200: Сколько струн у скрипки? = 4",
    ];

    private static string CreateFile(string name, string text, Encoding encoding)
    {
        var path = Path.Combine(TestEnvironment.CreateFolder(), name);
        File.WriteAllText(path, text, encoding);
        return path;
    }

    [AvaloniaTest]
    public async Task PastedText_BecomesPackage()
    {
        using var page = await ImportTextPage.OpenAsync();
        var start = page.View.Get<Button>("startButton");
        Assert.That(page.TextBox.IsFocused, Is.True);
        Assert.That(start.IsEffectivelyEnabled, Is.False, "There is nothing to import");

        await page.StartAsync(Text);
        Assert.That(page.Model.IsReading, Is.True);
        Assert.That(page.View.Get<TextBlock>("summary").Text, Is.EqualTo("2 темы, 4 вопроса"));
        Assert.That(page.View.Get<Button>("goButton").IsEffectivelyEnabled, Is.False, "There are no templates");

        await page.ClickAsync("autoButton");
        Assert.That(page.Reading.Fragments.Select(item => item.IsRead), Is.All.True);
        Assert.That(page.View.Get<TextBlock>("summary").Text, Is.EqualTo("2 раунда, 2 темы, 4 вопроса"));

        await page.ClickAsync("goButton");
        var package = await page.GetPackageAsync();
        Assert.That(ImportTextPage.Describe(package), Is.EqualTo(Result));
        Assert.That(package.Info.Comments.Text, Is.EqualTo("Кубок города"));
        Assert.That(package.Name, Is.EqualTo("Безымянный"));
        Assert.That(package.Language, Is.EqualTo("ru-RU"));

        // The document is new: the user is asked to save it
        Assert.That(page.Host.Document.Changed, Is.True);
        Assert.That(page.Host.Document.Header, Is.EqualTo("Безымянный*"));
        Assert.That(page.Host.Main.DocList, Has.Count.EqualTo(1), "The page is replaced with the document");

        Assert.That(page.Host.Messages, Is.EqualTo(new[]
        {
            "Импорт завершён: 2 раунда, 2 темы, 4 вопроса.\nНачало текста помещено в комментарии к пакету."
        }));
    }

    [AvaloniaTest]
    public async Task Import_IsDoneFromKeyboard()
    {
        using var page = await ImportTextPage.OpenAsync();
        await page.PasteAsync(page.TextBox, Text);

        page.Host.Press(Key.Enter, RawInputModifiers.Control);
        Assert.That(page.TextBox.Text, Is.EqualTo(Text.ReplaceLineEndings("\n")), "The combination does not change the text");
        await page.Host.WaitAsync(() => page.View.Get<Button>("autoButton").IsFocused);

        page.Host.Press(Key.Enter);
        await page.Reading.Checking;
        Assert.That(page.Reading.Templates.HasQuestion, Is.True);

        page.Host.Press(Key.Enter, RawInputModifiers.Control);
        Assert.That(ImportTextPage.Describe(await page.GetPackageAsync()), Is.EqualTo(Result));
    }

    [AvaloniaTest]
    public async Task AutomaticSetting_FindsTemplatesAtOnce()
    {
        using var page = await ImportTextPage.OpenAsync();
        AppSettings.Default.AutomaticTextImport = true;
        await page.StartAsync(Text);
        Assert.That(page.Reading.Fragments.Select(item => item.IsRead), Is.All.True);
        await page.Host.WaitAsync(() => page.View.Get<Button>("goButton").IsFocused);
    }

    [AvaloniaTest]
    public async Task File_IsReadInItsEncoding()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var text = Text.ReplaceLineEndings("\n");
        var windows = Encoding.GetEncoding("windows-1251");

        using var page = await ImportTextPage.OpenAsync(CreateFile("Старые вопросы.txt", Text.ReplaceLineEndings("\r\n"), windows));
        var encodingBox = page.View.Get<OptionPicker>("encodingBox");
        Assert.That(page.TextBox.Text, Is.EqualTo(text));
        Assert.That(encodingBox.Value, Is.EqualTo("windows-1251"));

        // The next file is in another encoding
        await page.DropAsync(CreateFile("Новые вопросы.txt", Text, new UTF8Encoding(false)));
        Assert.That(page.TextBox.Text, Is.EqualTo(text));
        Assert.That(encodingBox.Value, Is.EqualTo("utf-8"));

        await page.DropAsync(CreateFile("Вопросы.TXT", Text, new UnicodeEncoding(false, false)));
        Assert.That(page.TextBox.Text, Is.EqualTo(text));
        Assert.That(encodingBox.Value, Is.EqualTo("utf-16"));

        // The user can select the encoding himself
        await page.DropAsync(CreateFile("Очень старые вопросы.txt", Text, Encoding.GetEncoding("x-mac-cyrillic")));
        Assert.That(page.TextBox.Text, Is.Not.EqualTo(text));
        encodingBox.SelectedItem = encodingBox.Items.OfType<OptionItem>().Single(item => item.Key == "x-mac-cyrillic");
        await page.Host.LayoutAsync();
        Assert.That(page.TextBox.Text, Is.EqualTo(text));
        Assert.That(page.Host.Messages, Is.Empty, "Nothing has been changed by the user, there is nothing to ask about");

        await page.ClickAsync("startButton");
        await page.ClickAsync("autoButton");
        await page.ClickAsync("goButton");
        Assert.That((await page.GetPackageAsync()).Name, Is.EqualTo("Очень старые вопросы"));
        Assert.That(page.Host.Document.Header, Is.EqualTo("Очень старые вопросы*"));
    }

    [AvaloniaTest]
    public async Task ChangedText_IsReplacedOnlyAfterConfirmation()
    {
        using var page = await ImportTextPage.OpenAsync(CreateFile("Первый.txt", Text, Encoding.UTF8));
        var second = CreateFile("Второй.txt", "1. Другой\n2. Текст", Encoding.UTF8);
        var encodingBox = page.View.Get<OptionPicker>("encodingBox");

        page.TextBox.Focus();
        page.TextBox.CaretIndex = 0;
        await page.TypeAsync("Моя правка. ");
        var text = page.TextBox.Text;

        page.Host.Answer = (_, buttons) => buttons.First(button => !button.IsDefault).Result;
        await page.DropAsync(second);
        encodingBox.SelectedItem = encodingBox.Items.OfType<OptionItem>().Single(item => item.Key == "windows-1251");
        await page.Host.LayoutAsync();
        Assert.That(page.Host.Messages, Has.Count.EqualTo(2));
        Assert.That(page.TextBox.Text, Is.EqualTo(text));
        Assert.That(encodingBox.Value, Is.EqualTo("utf-8"));
        Assert.That(page.View.Get<TextBlock>("fileName").Text, Is.EqualTo("Первый.txt"));

        // A corrected fragment is also the work of the user
        await page.ClickAsync("startButton");
        await page.DropAsync(second);
        Assert.That(page.Model.IsReading, Is.True);

        page.Host.Answer = null;
        await page.DropAsync(second);
        Assert.That(page.Host.Messages, Has.Count.EqualTo(4));
        Assert.That(page.Model.IsReading, Is.False, "The new text is shown");
        Assert.That(page.TextBox.Text, Is.EqualTo("1. Другой\n2. Текст"));
        Assert.That(page.View.Get<TextBlock>("fileName").Text, Is.EqualTo("Второй.txt"));
    }

    [AvaloniaTest]
    public async Task BrokenPriceOrder_IsExplained()
    {
        using var page = await ImportTextPage.OpenAsync(width: 760, height: 600);
        var header = string.Concat(Enumerable.Repeat("Длинное вступление к пакету\n", 60));
        await page.StartAsync(header + "Кино\n100. Первый\n200. Второй\n350. Третий\n400. Четвёртый");

        var message = page.View.Get<SelectableTextBlock>("message");
        Assert.That(page.Model.IsReading, Is.False);
        Assert.That(message.Text, Is.EqualTo("Ошибка при поиске вопросов. Строка 64: ожидается стоимость 300 или начало новой темы, а найдено 350"));
        await page.Host.WaitAsync(() => page.TextBox.SelectedText == "350");
        await page.Host.ScreenshotAsync("import-numbering");

        // The number is visible, not only selected
        var scroll = page.TextBox.FindDescendant<ScrollViewer>()!;
        Assert.That(scroll.Offset.Y, Is.GreaterThan(500));

        // The user corrects the selected number
        page.Host.Window.KeyTextInput("300");
        await page.ClickAsync("continueButton");
        Assert.That(page.Model.IsReading, Is.True);
        Assert.That(page.Reading.Fragments, Has.Count.EqualTo(5));
        await page.ClickAsync("backButton");

        // A number which is not a price
        await page.StartAsync("Т\n100. Вопрос\n200. Вопрос\n250. Не вопрос\n300. Вопрос");
        await page.ClickAsync("textNumberButton");
        Assert.That(page.Reading.Fragments.Select(item => item.Text), Is.EqualTo(new[] { "Т", "\n100. Вопрос", "\n200. Вопрос\n250. Не вопрос", "\n300. Вопрос" }));
        await page.ClickAsync("backButton");

        // The decision is remembered when the text is changed in another place
        page.TextBox.CaretIndex = 0;
        await page.TypeAsync("Новое название: ");
        await page.ClickAsync("startButton");
        Assert.That(page.Reading.Fragments, Has.Count.EqualTo(4));
        await page.ClickAsync("backButton");

        // A price which breaks the order
        await page.StartAsync("Т\n100. Вопрос\n200. Вопрос\n500. Вопрос");
        await page.ClickAsync("priceNumberButton");
        Assert.That(page.Reading.Fragments.Skip(1).Select(item => item.Caption), Is.EqualTo(new[] { "Тема 1 · 100", "Тема 1 · 200", "Тема 1 · 500" }));
    }

    [AvaloniaTest]
    public async Task TextWithoutQuestions_IsNotLost()
    {
        using var page = await ImportTextPage.OpenAsync();
        await page.StartAsync("Просто текст");
        Assert.That(page.View.Get<SelectableTextBlock>("message").Text, Does.StartWith("Вопросы не найдены"));
        Assert.That(page.View.Get<Button>("continueButton").IsEffectivelyVisible, Is.False);
        Assert.That(page.TextBox.Text, Is.EqualTo("Просто текст"));
    }

    [AvaloniaTest]
    public async Task Example_IsImportedWithoutCorrections()
    {
        using var page = await ImportTextPage.OpenAsync(width: 760, height: 600);
        await page.ClickAsync("helpButton");
        await page.Host.ScreenshotAsync("import-help");

        var help = (Flyout)page.View.Get<Button>("helpButton").Flyout!;
        await page.ClickAsync(((Control)help.Content!).FindDescendant<Button>()!);
        Assert.That(help.IsOpen, Is.False);
        Assert.That(page.TextBox.Text, Is.EqualTo(ImportHelp.Example));

        await page.ClickAsync("startButton");
        await page.ClickAsync("autoButton");
        await page.ClickAsync("goButton");
        var package = await page.GetPackageAsync();
        Assert.That(ImportTextPage.Describe(package), Has.Length.EqualTo(6));
        Assert.That(package.Info.Comments.Text, Is.Empty);
        Assert.That(page.Host.Messages, Is.EqualTo(new[] { "Импорт завершён: 1 раунд, 2 темы, 4 вопроса." }));
    }

    [AvaloniaTest]
    public async Task CreatedPackage_IsSaved()
    {
        using var page = await ImportTextPage.OpenAsync();
        await page.StartAsync(Text);
        await page.ClickAsync("autoButton");
        await page.ClickAsync("goButton");
        await page.GetPackageAsync();

        var path = Path.Combine(TestEnvironment.CreateFolder(), "Импорт.siq");
        await page.Host.Document.SaveAsInternalAsync(path);
        Assert.That(page.Host.Document.Changed, Is.False);

        using var saved = SIDocument.Load(File.OpenRead(path));
        Assert.That(ImportTextPage.Describe(saved.Package), Is.EqualTo(Result));
    }
}
