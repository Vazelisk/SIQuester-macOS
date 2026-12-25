using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;
using NUnit.Framework;
using SIQuester.Mac.Controls;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views.Editors;
using SIQuester.Mac.Views.Spelling;
using SIQuester.Mac.Views.Tree;
using SIQuester.Model;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Corrections in context menus of fields. The user works with the mouse in the real application.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class SpellingMenuTests
{
    private const string Learn = "Добавить в словарь";
    private const string Ignore = "Пропустить";

    /// <summary>
    /// Usual commands of all fields.
    /// </summary>
    private static readonly string[] UsualMenu = ["Вырезать", "Копировать", "Вставить"];

    private FakeSpellingEngine _engine = null!;

    [SetUp]
    public void SetUp() => _engine = FakeSpellingEngine.Install();

    [TearDown]
    public void TearDown() => FakeSpellingEngine.Uninstall();

    private static async Task<(TreeHost Host, QuestionViewModel Question)> StartTreeAsync()
    {
        var host = await TreeHost.StartAsync(TestPackages.CreateSimple(questions: 2), 1100, 700);
        var question = host.Package.Rounds[0].Themes[0].Questions[0];
        question.IsExpanded = true;
        NodeCommands.Show(host.Document, question);
        await host.App.WaitForDictionariesAsync();
        await host.LayoutAsync();
        return (host, question);
    }

    private static async Task TypeAsync(AppHost host, TextBox box, string text)
    {
        box.Focus();
        box.SelectAll();
        TopLevel.GetTopLevel(box)!.KeyTextInput(text);
        await host.WaitForSpellingAsync();
    }

    [AvaloniaTest]
    public async Task QuestionText_IsCorrected()
    {
        var (host, question) = await StartTreeAsync();
        using var _ = host;
        var box = host.GetView(question).FindDescendant<ContentItemView>()!.TextBox!;
        await TypeAsync(host.App, box, "Добрый превет от коровы ");
        Assert.That(SpellingHost.GetUnderlined(box), Is.EqualTo(new[] { "превет" }));

        var menu = await host.App.OpenMenuAsync(box, "превет");
        Assert.That(menu, Is.EqualTo(new[] { "привет", "приветы", "привита", "примет", "предмет", "превед", "-", Learn, Ignore, "-" }.Concat(UsualMenu)));
        Assert.That(host.App.Window.GetMenuItem("привет")!.FontWeight, Is.EqualTo(FontWeight.Bold));
        Assert.That(host.App.Window.GetMenuItem(Learn)!.FontWeight, Is.EqualTo(FontWeight.Normal));
        Assert.That(SpellingHost.GetUnderlined(box), Is.EqualTo(new[] { "превет" }), "The word stays underlined while its menu is opened");
        await host.ScreenshotAsync("spelling-menu-fake");

        await host.App.ClickMenuAsync(host.App.Window, "привет");
        await host.App.WaitForSpellingAsync();

        Assert.Multiple(() =>
        {
            Assert.That(GetText(), Is.EqualTo("Добрый привет от коровы "), "The correction is written at once");
            Assert.That((box.Text, box.IsFocused, box.CaretIndex, box.SelectedText), Is.EqualTo(("Добрый привет от коровы ", true, 13, "")));
            Assert.That(SpellingHost.GetUnderlined(box), Is.Empty);
        });

        host.Undo();
        Assert.That((GetText(), box.Text), Is.EqualTo(("Добрый превет от коровы ", "Добрый превет от коровы ")), "The correction is a separate step");
        host.Undo();
        Assert.That(GetText(), Is.EqualTo("Вопрос 1-1-1"));
        host.App.Window.Redo();
        host.App.Window.Redo();
        Assert.That((GetText(), box.Text), Is.EqualTo(("Добрый привет от коровы ", "Добрый привет от коровы ")));

        string GetText() => question.Model.GetText();
    }

    [AvaloniaTest]
    public async Task Answer_IsCorrected_AndWordsAreAccepted()
    {
        var (host, question) = await StartTreeAsync();
        using var _ = host;
        var box = host.GetView(question).FindDescendant<AnswersView>()!.FindDescendant<TextBox>()!;
        await TypeAsync(host.App, box, "Васья и филльм про ведмедь, превет ");
        Assert.That(SpellingHost.GetUnderlined(box), Is.EqualTo(new[] { "филльм", "ведмедь", "превет" }));

        await host.App.OpenMenuAsync(box, "филльм");
        await host.App.ClickMenuAsync(host.App.Window, "фильм");
        Assert.That(question.Right[0], Is.EqualTo("Васья и фильм про ведмедь, превет "));
        Assert.That((box.IsFocused, box.CaretIndex), Is.EqualTo((true, 13)));

        Assert.That((await host.App.OpenMenuAsync(box, "ведмедь")).Take(4), Is.EqualTo(new[] { "Нет вариантов", "-", Learn, Ignore }));
        Assert.That(host.App.Window.GetMenuItem("Нет вариантов")!.IsEnabled, Is.False);
        await host.App.ClickMenuAsync(host.App.Window, Learn);
        await host.App.WaitForSpellingAsync();
        Assert.That(SpellingHost.GetUnderlined(box), Is.EqualTo(new[] { "превет" }), "The opened field is checked again at once");

        await host.App.OpenMenuAsync(box, "превет");
        await host.App.ClickMenuAsync(host.App.Window, Ignore);
        await host.App.WaitForSpellingAsync();
        Assert.That(SpellingHost.GetUnderlined(box), Is.Empty);
        Assert.That((_engine.Learned.Single(), _engine.Ignored.Single()), Is.EqualTo(("ведмедь", "превет")));

        host.Undo();
        Assert.That(question.Right[0], Is.EqualTo("Васья и филльм про ведмедь, превет "));
        host.Undo();
        Assert.That(question.Right[0], Is.EqualTo("R1T1Q1"));
    }

    /// <summary>
    /// All fields of the application share the same standard menu.
    /// </summary>
    [AvaloniaTest]
    public async Task OtherWordsAndFields_HaveUsualMenu()
    {
        var (host, question) = await StartTreeAsync();
        using var _ = host;
        var box = host.GetView(question).FindDescendant<ContentItemView>()!.TextBox!;
        await TypeAsync(host.App, box, "Добрый превет от коровы ");

        Assert.That(await host.App.OpenMenuAsync(box, "коровы"), Is.EqualTo(UsualMenu));
        await host.PressAsync(Key.Escape);
        Assert.That(await host.App.OpenMenuAsync(box, "превет"), Does.Contain(Learn));
        await host.PressAsync(Key.Escape);
        Assert.That((box.IsFocused, SpellingHost.GetUnderlined(box).Length), Is.EqualTo((true, 1)), "The user has changed his mind");

        // Space between words and the empty place after the text
        Assert.That(await host.App.OpenMenuAsync(box, " от"), Does.Not.Contain(Learn));
        await host.PressAsync(Key.Escape);

        // This field contains the same text, but it is not checked
        var contact = host.Find<TextBox>(host.Package, "contactBox");
        await TypeWithoutCheckAsync(contact);
        Assert.That(await host.App.OpenMenuAsync(contact, "превет"), Is.EqualTo(UsualMenu));
        await host.PressAsync(Key.Escape);
        Assert.That(SpellCheck.Current, Is.Null);

        async Task TypeWithoutCheckAsync(TextBox field)
        {
            field.Focus();
            host.Type("превет");
            await host.LayoutAsync();
        }
    }

    [AvaloniaTest]
    public async Task Names_AreCorrected([Values("package", "round", "theme")] string owner)
    {
        var (host, question) = await StartTreeAsync();
        using var _ = host;
        IItemViewModel node = owner switch { "package" => host.Package, "round" => host.Package.Rounds[0], _ => question.OwnerTheme! };
        var before = node.GetModel().Name;
        var box = host.Find<TextBox>(node, "nameBox");

        await TypeAsync(host.App, box, "Мой филльм ");
        await host.App.OpenMenuAsync(box, "филльм");
        await host.App.ClickMenuAsync(host.App.Window, "фильм");
        Assert.That((node.GetModel().Name, box.IsFocused, box.CaretIndex), Is.EqualTo(("Мой фильм ", true, 9)));

        host.Undo();
        host.Undo();
        Assert.That(node.GetModel().Name, Is.EqualTo(before));
    }

    [AvaloniaTest]
    public async Task Comment_IsCorrected_WithKeyboard()
    {
        var (host, question) = await StartTreeAsync();
        using var _ = host;
        question.Info.Comments.Text = "Это был филльм";
        await host.LayoutAsync();
        var box = host.GetView(question).FindDescendant<InfoView>()!.FindDescendant<TextBox>()!;
        box.Focus();
        box.CaretIndex = 10;
        await host.App.WaitForSpellingAsync();

        // The menu key of external keyboards
        await host.PressAsync(Key.Apps);
        Assert.That(SpellingHost.GetMenu(box).Take(2), Is.EqualTo(new[] { "фильм", "фильма" }));
        await host.PressAsync(Key.Down);
        await host.PressAsync(Key.Enter);
        Assert.That((question.Info.Comments.Text, box.IsFocused), Is.EqualTo(("Это был фильма", true)));
    }

    /// <summary>
    /// The user does not wait for the underline and even does not focus the field.
    /// </summary>
    [AvaloniaTest]
    public async Task FastClick_IsEnough()
    {
        var (host, question) = await StartTreeAsync();
        using var _ = host;
        question.Right[0] = "филльм";
        await host.LayoutAsync();
        var box = host.GetView(question).FindDescendant<AnswersView>()!.FindDescendant<TextBox>()!;
        Assert.That(box.IsFocused, Is.False);

        await host.App.OpenMenuAsync(box, "филльм");
        await host.App.ClickMenuAsync(host.App.Window, "фильм");
        Assert.That((question.Right[0], box.IsFocused), Is.EqualTo(("фильм", true)));
    }

    [AvaloniaTest]
    public async Task ControlClick_OpensMenu()
    {
        var (host, question) = await StartTreeAsync();
        using var _ = host;
        var box = host.GetView(question).FindDescendant<ContentItemView>()!.TextBox!;
        await TypeAsync(host.App, box, "Добрый превет ");
        using var input = MacInputTests.Register();
        await host.App.ClickAsync(host.App.Window, SpellingHost.GetPoint(box, "превет"), modifiers: RawInputModifiers.Control);
        Assert.That(SpellingHost.GetMenu(box), Does.Contain(Learn));
        await host.App.ClickMenuAsync(host.App.Window, "привет");
        Assert.That(question.Model.GetText(), Is.EqualTo("Добрый привет "));

        // The selected text is copied
        box.SelectAll();
        await host.App.ClickAsync(host.App.Window, SpellingHost.GetPoint(box, "Добрый"), modifiers: RawInputModifiers.Control);
        Assert.That((SpellingHost.GetMenu(box).Length, host.App.Window.GetMenuItem("Копировать")!.IsEnabled), Is.EqualTo((3, true)));
        await host.App.ClickMenuAsync(host.App.Window, "Копировать");
        Assert.That(MacClipboardService.TryGetText(), Is.EqualTo("Добрый привет "));

        // A usual click works as before
        await host.App.ClickAsync(host.App.Window, SpellingHost.GetPoint(box, "Добрый"));
        Assert.That((SpellingHost.GetMenu(box).Length, box.SelectedText), Is.EqualTo((0, "")));
    }

    [AvaloniaTest]
    public async Task FieldsOfTilesPanel_AreCorrected()
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(), edit: EditMode.FixedPanel);
        await host.App.WaitForDictionariesAsync();
        var question = host.Question(0, 0, 0);
        await host.SelectAsync(question);

        var answer = FlatHost.Find<AnswersView>(host.Panel).FindDescendant<TextBox>()!;
        await TypeAsync(host.App, answer, "карова ");
        await host.App.OpenMenuAsync(answer, "карова");
        await host.App.ClickMenuAsync(host.Window, "корова");
        Assert.That((question.Right[0], answer.IsFocused), Is.EqualTo(("корова ", true)));

        host.Undo();
        Assert.That(question.Right[0], Is.EqualTo("карова "));

        // The right button in a field without the focus
        await host.ClickAsync(question.OwnerTheme!);
        var name = FlatHost.MainField(host.Panel);
        question.OwnerTheme!.Model.Name = "Мой филльм";
        await host.LayoutAsync();
        Assert.That(name.IsFocused, Is.False);
        await host.App.OpenMenuAsync(name, "филльм");
        await host.App.ScreenshotAsync("spelling-tiles-menu");
        await host.App.ClickMenuAsync(host.Window, "фильм");
        Assert.That((question.OwnerTheme!.Model.Name, name.IsFocused, name.CaretIndex), Is.EqualTo(("Мой фильм", true, 9)));
        host.Undo();
        Assert.That(question.OwnerTheme!.Model.Name, Is.EqualTo("Мой филльм"));
    }

    /// <summary>
    /// Usual commands of the menu in a field which had no focus: the pasted text must get to the package.
    /// </summary>
    [AvaloniaTest]
    public async Task TextPastedFromMenu_IsWritten([Values] bool hasDictionaries)
    {
        if (!hasDictionaries)
        {
            FakeSpellingEngine.Uninstall();
        }

        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(), edit: EditMode.FixedPanel);
        var theme = host.Package.Rounds[0].Themes[0];
        await host.ClickAsync(theme);
        var name = FlatHost.MainField(host.Panel);
        MacClipboardService.SetText("Кино ");
        Assert.That(name.IsFocused, Is.False);

        Assert.That(await host.App.OpenMenuAsync(name, "R1T1"), Is.EqualTo(UsualMenu));
        await host.App.ClickMenuAsync(host.Window, "Вставить");
        await host.App.WaitAsync(() => name.Text!.Contains("Кино"));
        Assert.That(name.IsFocused, Is.True);

        await host.ClickAsync(theme.Questions[0]);
        Assert.That(theme.Model.Name, Does.Contain("Кино"));
    }

    /// <summary>
    /// The field over a tile is closed when it loses the focus, but not because of its own menu.
    /// </summary>
    [AvaloniaTest]
    public async Task NameInTile_IsCorrected()
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(), edit: EditMode.FloatPanel);
        await host.App.WaitForDictionariesAsync();
        var theme = host.Package.Rounds[0].Themes[0];
        await host.ClickAsync(theme);
        var box = host.View.FindDescendant<TextBox>(field => field.Classes.Contains("tileEditor"))!;
        await TypeAsync(host.App, box, "Мой филльм ");
        await host.App.ScreenshotAsync("spelling-tile");

        Assert.That((await host.App.OpenMenuAsync(box, "филльм")).FirstOrDefault(), Is.EqualTo("фильм"));
        await host.App.ClickMenuAsync(host.Window, "фильм");
        Assert.That((theme.Model.Name, box.IsFocused, box.CaretIndex), Is.EqualTo(("Мой фильм ", true, 9)));

        await host.PressAsync(Key.Enter);
        Assert.That(host.AreTilesFocused, Is.True);
        host.Undo();
        Assert.That(theme.Model.Name, Is.EqualTo("Мой филльм "));
    }

    [AvaloniaTest]
    public async Task ImportedText_IsCorrected()
    {
        using var page = await ImportTextPage.OpenAsync();
        await page.Host.WaitForDictionariesAsync();
        var box = page.TextBox;
        box.Focus();
        await page.TypeAsync("Кино\n100. Какой филльм сняли первым?\nОтвет: превет ");
        await page.Host.WaitForSpellingAsync();
        Assert.That(SpellingHost.GetUnderlined(box), Is.EqualTo(new[] { "филльм", "превет" }));
        await page.Host.ScreenshotAsync("spelling-import");

        await page.Host.OpenMenuAsync(box, "филльм");
        await page.Host.ClickMenuAsync(page.Host.Window, "фильм");
        Assert.That(box.Text, Is.EqualTo("Кино\n100. Какой фильм сняли первым?\nОтвет: превет "));
        Assert.That((box.IsFocused, box.CaretIndex), Is.EqualTo((true, 21)));
    }
}
