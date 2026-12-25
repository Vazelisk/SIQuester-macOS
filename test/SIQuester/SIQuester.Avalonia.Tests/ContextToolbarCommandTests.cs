using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using NUnit.Framework;
using SIPackages.Core;
using SIQuester.Mac.Controls;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views.Editors;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Menus of the context toolbar and editing during which its buttons are pressed: the focus and the selection are kept.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class ContextToolbarCommandTests
{
    [AvaloniaTest]
    public async Task AdditionalCommands_ProcessSelectedText()
    {
        using var page = await DocumentTestPage.OpenAsync(TestPackages.CreateSimple());
        var question = page.Document.Package.Rounds[0].Themes[0].Questions[0];
        question.Right[0] = "Лев Толстой (писатель)";
        await page.NavigateAsync(question);

        var editor = new TextListEditor { DataContext = question };
        EditScope.SetNode(editor, question);
        EditScope.SetItem(editor, question.Right);
        editor.Items = question.Right;
        await page.ShowEditorAsync(editor);

        var box = editor.FindDescendant<TextBox>()!;
        box.Focus();
        (box.SelectionStart, box.SelectionEnd) = (4, 11);
        await page.Host.LayoutAsync();
        Assert.That(page.Document.ActiveItem, Is.EqualTo(question.Right));

        var before = page.GetXml();
        var menu = await page.OpenMenuAsync(DocumentTestPage.FindButton(page.View.contextToolbar.itemRow, "Дополнительно"));

        Assert.That(DocumentTestPage.GetTitles(menu), Is.EqualTo(new[]
        {
            "Выделенное -> Новый ответ", "Выделенное -> Новый источник", "Выделенное -> Новый комментарий",
            "Последнее слово в новый ответ", "Содержимое внутри скобок вынести в комментарий", "A и B => A и B + B и A"
        }));

        Assert.That(menu.Select(item => item.IsEnabled), Is.EqualTo(new[] { true, true, true, true, true, false }));

        await page.ChooseAsync(menu, "Выделенное -> Новый ответ");
        Assert.That(question.Right, Is.EqualTo(new[] { "Лев(писатель)", "Толстой" }));

        page.Undo();
        Assert.That(page.GetXml(), Is.EqualTo(before), "The selected text is removed and added as an answer in one step");
        Assert.That(box.ClearSelectionOnLostFocus, Is.True);
    }

    /// <summary>
    /// The button does the same as the menu and the shortcut: the copy stands after the question, and prices stay in order.
    /// </summary>
    [AvaloniaTest]
    public async Task DuplicateButton_InsertsCopyAfterQuestion()
    {
        using var page = await DocumentTestPage.OpenAsync(TestPackages.CreateSimple());
        var theme = page.Document.Package.Rounds[0].Themes[0];
        await page.NavigateAsync(theme.Questions[0]);
        page.Click(DocumentTestPage.FindButton(page.View.contextToolbar, "Дублировать вопрос"));
        await page.Host.LayoutAsync();
        Assert.That(theme.Questions.Select(question => $"{question.Model.Price} {question.Right[0]}"), Is.EqualTo(new[] { "100 R1T1Q1", "200 R1T1Q1", "300 R1T1Q2", "400 R1T1Q3" }));
        Assert.That(page.Document.ActiveNode, Is.SameAs(theme.Questions[1]));
    }

    [AvaloniaTest]
    public async Task Buttons_KeepFocusAndWriteTypedText()
    {
        using var page = await DocumentTestPage.OpenAsync(TestPackages.CreateSimple());
        var question = page.Document.Package.Rounds[0].Themes[0].Questions[0];
        await page.NavigateAsync(question);

        var editor = new TextListEditor { DataContext = question };
        EditScope.SetNode(editor, question);
        EditScope.SetItem(editor, question.Right);
        editor.Items = question.Right;
        await page.ShowEditorAsync(editor);

        var box = editor.FindDescendant<TextBox>()!;
        box.Focus();
        box.CaretIndex = box.Text!.Length;
        page.Type(" и ещё");
        await page.Host.LayoutAsync();

        page.Click(DocumentTestPage.FindButton(page.View.contextToolbar.nodeRow, "Задать время"));
        Assert.That(question.Right, Is.EqualTo(new[] { "R1T1Q1 и ещё" }), "The typed text is written before the command");
        Assert.That(page.Focused, Is.EqualTo(box));
        Assert.That(page.Document.ActiveItem, Is.EqualTo(question.Right));

        page.Click(DocumentTestPage.FindButton(page.View.contextToolbar.itemRow, "Добавить ответ"));
        await page.Host.LayoutAsync();
        Assert.That(question.Right, Is.EqualTo(new[] { "R1T1Q1 и ещё", "" }));
        Assert.That(page.Focused, Is.EqualTo(editor.FindAll<TextBox>().Last()), "The new answer gets the focus");
    }

    [AvaloniaTest]
    public async Task TypeMenus_MarkCurrentTypes()
    {
        using var page = await DocumentTestPage.OpenAsync(TestPackages.CreateSimple());
        var question = page.Document.Package.Rounds[0].Themes[0].Questions[0];
        await page.NavigateAsync(question);
        var row = page.View.contextToolbar.nodeRow;

        var types = await page.OpenMenuAsync(DocumentTestPage.FindButton(row, "Тип вопроса"));
        await page.Host.ScreenshotAsync("context-question-type");

        Assert.That(DocumentTestPage.GetTitles(types), Is.EqualTo(new[]
        {
            "По умолчанию", "С кнопкой", "Со ставкой", "С секретом", "С секретом и стоимостью, объявляемой до передачи", "С секретом без вопроса",
            "Для себя", "Для всех", "Для всех со ставкой", "Другой"
        }));

        Assert.That(DocumentTestPage.GetTitles(types.Where(item => item.IsChecked)), Is.EqualTo(new[] { "По умолчанию" }));
        await page.ChooseAsync(types, "Для всех");
        Assert.That(question.TypeName, Is.EqualTo(QuestionTypes.ForAll));

        types = await page.OpenMenuAsync(DocumentTestPage.FindButton(row, "Тип вопроса"));
        Assert.That(DocumentTestPage.GetTitles(types.Where(item => item.IsChecked)), Is.EqualTo(new[] { "Для всех" }));
        page.Press(Key.Escape);

        question.TypeName = "custom";
        types = await page.OpenMenuAsync(DocumentTestPage.FindButton(row, "Тип вопроса"));
        Assert.That(DocumentTestPage.GetTitles(types.Where(item => item.IsChecked)), Is.EqualTo(new[] { "Другой (custom)" }));
        await page.ChooseAsync(types, "Другой (custom)");
        Assert.That(question.TypeName, Is.EqualTo("custom"), "An unknown type must not be lost");

        await page.ChooseAsync(await page.OpenMenuAsync(DocumentTestPage.FindButton(row, "Тип ответа")), "Точка (на изображении)");
        Assert.That(question.IsPointAnswer, Is.True);
        var answerTypes = await page.OpenMenuAsync(DocumentTestPage.FindButton(row, "Тип ответа"));
        Assert.That(DocumentTestPage.GetTitles(answerTypes.Where(item => item.IsChecked)), Is.EqualTo(new[] { "Точка (на изображении)" }));
    }

    [AvaloniaTest]
    public async Task ItemButtons_ProcessAllSelectedPictures()
    {
        using var page = await DocumentTestPage.OpenAsync(EditorHost.CreateFrames(1, 4));
        var question = page.Document.Package.Rounds[0].Themes[0].Questions[0];
        var before = page.GetXml();
        await page.NavigateAsync(question);
        question.IsExpanded = true;
        await page.Host.WaitAsync(() => page.View.FindDescendant<ContentItemsView>() is { ItemViews.Count: 4 } shown && page.IsReachable(shown.ItemViews[2]));

        var pictures = page.View.FindDescendant<ContentItemsView>()!.ItemViews;
        page.Click(pictures[0]);
        page.Click(pictures[2], modifiers: RawInputModifiers.Shift);
        await page.Host.LayoutAsync();
        page.Click(DocumentTestPage.FindButton(page.View.contextToolbar.itemRow, "Удалить"));
        Assert.That(question.GetContent().Select(item => item.Model.Value), Is.EqualTo(new[] { "film01_4.jpg" }));

        page.Undo();
        Assert.That(page.GetXml(), Is.EqualTo(before), "All pictures are removed in one undo step");
    }

    [AvaloniaTest]
    public async Task LogoMenu_OffersPackageImages()
    {
        using var page = await DocumentTestPage.OpenDemoAsync();
        var package = page.Document.Package;
        var row = page.View.contextToolbar.nodeRow;

        var menu = await page.OpenMenuAsync(DocumentTestPage.FindButton(row, "Задать логотип"));
        Assert.That(DocumentTestPage.GetTitles(menu), Is.EqualTo((string[])["(файл…)", .. page.Document.Images.Files.Select(file => file.Name).Order(StringComparer.CurrentCultureIgnoreCase)]));
        Assert.That(DocumentTestPage.GetTitles(menu.Where(item => item.IsChecked)), Is.EqualTo(new[] { package.Model.LogoItem!.Value }));

        var name = page.Document.Images.Files.First(file => file.Name != package.Model.LogoItem.Value).Name;
        await page.ChooseAsync(menu, name);
        Assert.That(package.Model.Logo, Is.EqualTo($"@{name}"));

        for (var i = 0; i < 20; i++)
        {
            page.Document.Images.AddFile(TestPackages.CreatePicture($"picture{i}.png"));
        }

        menu = await page.OpenMenuAsync(DocumentTestPage.FindButton(row, "Задать логотип"));
        Assert.That(menu, Has.Count.EqualTo(17), "Hundreds of images are not listed in the menu");
        await page.ChooseAsync(menu, $"Все изображения ({page.Document.Images.Files.Count})…");
        Assert.That((page.Document.IsSideOpened, page.Document.SideIndex, page.Document.Images.CurrentFile?.Name), Is.EqualTo((true, 2, name)));
    }
}
