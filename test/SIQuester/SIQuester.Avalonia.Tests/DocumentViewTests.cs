using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using NUnit.Framework;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views;
using SIQuester.Model;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Page of a document: toolbar, history buttons, view switching, long operations.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class DocumentViewTests
{
    private static string[] GetHints(DocumentTestPage page, Visual scope) =>
        [.. scope.FindAll<Button>()
            .Where(button => ToolTip.GetTip(button) is string && page.IsReachable(button))
            .Select(button => (string)ToolTip.GetTip(button)!)];

    [AvaloniaTest]
    public async Task Toolbar_ShowsCommandsOfTreeAndTiles()
    {
        using var page = await DocumentTestPage.OpenDemoAsync(1400);

        string[] common =
        [
            "Боковая панель", "Сохранить (⌘S)", "Экспорт и печать", "Изображение пакета", "Сохранение и экспорт", "Отменить (⌘Z)", "Повторить (⇧⌘Z)", "Действия"
        ];

        string[] tools = ["Массовое редактирование (⌘E)", "Найти и заменить (⌥⌘F)", "Проверить пакет (⌘K)", "Уменьшить размер медиа"];

        Assert.That(
            GetHints(page, page.View.toolbar),
            Is.EqualTo((string[])["Показать справку", .. common, "Свернуть всё", "Развернуть всё", "Показать статистику вопросов", .. tools]));

        AppSettings.Default.View = ViewMode.Flat;
        await page.Host.LayoutAsync();

        Assert.That(GetHints(page, page.View.toolbar), Is.EqualTo((string[])["Показать справку", "Способ редактирования", .. common, .. tools]));
        Assert.That(page.IsReachable(page.View.toolbar.scaleSlider), Is.True);

        page.View.toolbar.scaleSlider.Value = 3;
        Assert.That(AppSettings.Default.FlatScale, Is.EqualTo(FlatScale.Question));

        AppSettings.Default.FlatScale = FlatScale.Round;
        Assert.That(page.View.toolbar.scaleSlider.Value, Is.EqualTo(1));

        await page.ChooseAsync(await page.OpenMenuAsync(page.View.toolbar.editModeButton), "Плавающая панель");
        Assert.That(AppSettings.Default.Edit, Is.EqualTo(EditMode.FloatPanel));

        var modes = await page.OpenMenuAsync(page.View.toolbar.editModeButton);
        Assert.That(modes.Select(mode => mode.IsChecked), Is.EqualTo(new[] { false, false, true }));
    }

    [AvaloniaTest]
    public async Task Hints_DoNotMentionWindowsKeys()
    {
        using var page = await DocumentTestPage.OpenDemoAsync();
        var package = page.Document.Package;

        foreach (var node in new IItemViewModel[] { package, package.Rounds[0], package.Rounds[0].Themes[0], package.Rounds[0].Themes[0].Questions[0] })
        {
            await page.NavigateAsync(node);

            var hints = page.View.FindAll<Control>().Select(control => ToolTip.GetTip(control) as string ?? "").ToArray();
            Assert.That(hints, Has.None.Contains("Insert").And.None.Contains("Ctrl"));
        }
    }

    [AvaloniaTest]
    public async Task NarrowWindow_HidesNothing()
    {
        using var page = await DocumentTestPage.OpenDemoAsync(1400);
        var toolbar = page.View.toolbar;
        Assert.That(page.IsReachable(toolbar.moreButton), Is.False, "There is enough space for everything");

        foreach (var mode in new[] { ViewMode.TreeFull, ViewMode.Flat })
        {
            page.Window.Width = 1400;
            AppSettings.Default.View = mode;
            await page.Host.LayoutAsync();
            var hints = GetHints(page, toolbar);

            page.Window.Width = 760;
            await page.Host.LayoutAsync();
            await page.Host.ScreenshotAsync($"document-narrow-{mode}");

            var visible = GetHints(page, toolbar);
            Assert.That(visible, Does.Contain("Другие команды"));
            Assert.That(page.IsReachable(toolbar.searchBox) && page.IsReachable(toolbar.viewBox) && page.IsReachable(toolbar.undoButton), Is.True);

            foreach (var control in new Control[] { toolbar.searchBox, toolbar.editModeButton }.Where(control => control.IsVisible))
            {
                Assert.That(control.TranslatePoint(new Point(control.Bounds.Width, 0), page.Window)!.Value.X, Is.LessThanOrEqualTo(760), "Nothing may be cut off");
            }

            var menu = await page.OpenMenuAsync(toolbar.moreButton);
            var titles = DocumentTestPage.GetTitles(menu);

            Assert.That(hints.Except(visible).Except(titles), Is.Empty, "Every command must be on the toolbar or in the menu");
            Assert.That(titles.Contains("Масштаб"), Is.EqualTo(mode == ViewMode.Flat));
            await page.Host.ScreenshotAsync($"document-narrow-menu-{mode}");
            page.Press(Key.Escape);
        }
    }

    [AvaloniaTest]
    public async Task OverflowMenu_ExecutesCommands()
    {
        using var page = await DocumentTestPage.OpenDemoAsync(760);
        var themes = page.Document.Package.Rounds.SelectMany(round => round.Themes).ToArray();

        await page.ChooseAsync(await page.OpenMenuAsync(page.View.toolbar.moreButton), "Развернуть всё");
        await page.Host.WaitAsync(() => themes.All(theme => theme.IsExpanded));

        await page.ChooseAsync(await page.OpenMenuAsync(page.View.toolbar.moreButton), "Свернуть всё");
        Assert.That(themes.Any(theme => theme.IsExpanded), Is.False);
    }

    [AvaloniaTest]
    public async Task HistoryButtons_FollowHistory()
    {
        using var page = await DocumentTestPage.OpenAsync(TestPackages.CreateSimple());
        var (undo, redo) = (page.View.toolbar.undoButton, page.View.toolbar.redoButton);
        Assert.That((undo.IsEffectivelyEnabled, redo.IsEffectivelyEnabled), Is.EqualTo((false, false)));

        page.Document.Package.Model.Name = "Новое имя";
        Dispatcher.UIThread.RunJobs();
        Assert.That((undo.IsEffectivelyEnabled, redo.IsEffectivelyEnabled), Is.EqualTo((true, false)));

        page.Click(undo);
        Assert.That(page.Document.Package.Model.Name, Is.EqualTo("Тестовый пакет"));
        Assert.That((undo.IsEffectivelyEnabled, redo.IsEffectivelyEnabled), Is.EqualTo((false, true)));

        page.Click(redo);
        Assert.That(page.Document.Package.Model.Name, Is.EqualTo("Новое имя"));
    }

    [AvaloniaTest]
    public async Task TypedText_CanBeUndone_BeforeItIsWritten()
    {
        using var page = await DocumentTestPage.OpenAsync(TestPackages.CreateSimple());
        var package = page.Document.Package;
        var box = new TextBox { DataContext = package, [!TextBox.TextProperty] = new Binding("Model.Name") { Source = package, UpdateSourceTrigger = UpdateSourceTrigger.LostFocus } };
        var filter = new TextBox { DataContext = page.Document.Images };
        await page.ShowEditorAsync(new StackPanel { Background = Brushes.Transparent, Children = { box, filter } });

        box.Focus();
        Assert.That(page.View.toolbar.undoButton.IsEffectivelyEnabled, Is.False);

        page.Type("Ещё ");
        Assert.That(package.Model.Name, Is.EqualTo("Тестовый пакет"), "The text is written when the field loses the focus");
        Assert.That(page.View.toolbar.undoButton.IsEffectivelyEnabled, Is.True);

        page.Click(page.View.toolbar.undoButton);
        Assert.That((package.Model.Name, box.Text), Is.EqualTo(("Тестовый пакет", "Тестовый пакет")));
        Assert.That(page.View.toolbar.undoButton.IsEffectivelyEnabled, Is.False);
        Assert.That(page.View.toolbar.redoButton.IsEffectivelyEnabled, Is.True);

        filter.Focus();
        page.Type("abc");
        Assert.That(page.View.toolbar.undoButton.IsEffectivelyEnabled, Is.False, "Filters are not a part of the package");
    }

    [AvaloniaTest]
    public async Task SavedFile_ContainsTypedText()
    {
        var path = TestPackages.CreateSimple();
        using var page = await DocumentTestPage.OpenAsync(path);
        var box = new TextBox { DataContext = page.Document.Package, [!TextBox.TextProperty] = new Binding("Model.Name") { Source = page.Document.Package, UpdateSourceTrigger = UpdateSourceTrigger.LostFocus } };
        await page.ShowEditorAsync(box);

        box.Focus();
        box.SelectAll();
        page.Type("Сохранённое имя");
        page.Click(page.View.toolbar.saveButton);
        await page.Host.WaitAsync(() => !page.Document.Changed);

        using var saved = SIPackages.SIDocument.Load(File.OpenRead(path));
        Assert.That(saved.Package.Name, Is.EqualTo("Сохранённое имя"));
        Assert.That(page.Focused, Is.EqualTo(box), "Buttons must not take the focus");
    }

    [AvaloniaTest]
    public async Task View_IsCreatedOnDemand_AndOnlyVisibleOneIsAttached()
    {
        using var page = await DocumentTestPage.OpenDemoAsync();
        var tree = page.View.FindDescendant<TreeDocView>();
        Assert.That(tree, Is.Not.Null);
        Assert.That(page.View.FindDescendant<FlatDocView>(), Is.Null);

        var question = page.Document.Package.Rounds[0].Themes[0].Questions[0];
        await page.NavigateAsync(question);
        page.Document.ActiveItem = question.Right;

        page.View.toolbar.viewBox.SelectedIndex = 1;
        await page.Host.LayoutAsync();
        Assert.That(AppSettings.Default.View, Is.EqualTo(ViewMode.Flat));
        Assert.That(page.View.FindDescendant<FlatDocView>(), Is.Not.Null);
        Assert.That(page.View.FindDescendant<TreeDocView>(), Is.Null);
        Assert.That(tree!.DataContext, Is.Null, "The hidden view must not follow the document");
        Assert.That(page.Document.ActiveItem, Is.Null);
        Assert.That(page.Document.ActiveNode, Is.EqualTo(question), "The active node stays");

        AppSettings.Default.View = ViewMode.TreeFull;
        await page.Host.LayoutAsync();
        Assert.That(page.View.FindDescendant<TreeDocView>(), Is.SameAs(tree), "The view is created only once");
    }

    [AvaloniaTest]
    public async Task View_OfInactiveTab_IsUpdatedWhenTabIsOpened()
    {
        using var page = await DocumentTestPage.OpenAsync(TestPackages.CreateSimple());
        page.Host.Main.Open.Execute(TestEnvironment.CopyPackage(TestPackages.CreateSimple(), "other.siq"));
        await page.Host.WaitAsync(() => page.Host.Main.ActiveDocument is { } document && document != page.Document);
        await page.Host.LayoutAsync();

        AppSettings.Default.View = ViewMode.Flat;
        await page.Host.LayoutAsync();
        Assert.That(page.View.contentHost.Child, Is.InstanceOf<TreeDocView>());

        page.Window.Activate(page.Document);
        await page.Host.LayoutAsync();
        Assert.That(page.View.contentHost.Child, Is.InstanceOf<FlatDocView>());
    }

    [AvaloniaTest]
    public async Task EmptyArea_KeepsActiveNode()
    {
        using var page = await DocumentTestPage.OpenAsync(TestPackages.CreateSimple());
        var question = page.Document.Package.Rounds[0].Themes[0].Questions[1];
        var box = new TextBox { Height = 30, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top };
        EditScope.SetNode(box, question);
        EditScope.SetItem(box, question.Right);
        var area = new Border { Background = Brushes.Transparent, Child = box };
        await page.ShowEditorAsync(area);

        page.Click(box);
        Assert.That((page.Document.ActiveNode, page.Document.ActiveItem), Is.EqualTo(((IItemViewModel)question, (object)question.Right)));

        page.Click(area);
        page.Click(page.View.contextToolbar);
        Assert.That((page.Document.ActiveNode, page.Document.ActiveItem), Is.EqualTo(((IItemViewModel)question, (object)question.Right)));
    }

    [AvaloniaTest]
    public async Task LongOperation_BlocksEditing()
    {
        using var page = await DocumentTestPage.OpenAsync(TestPackages.CreateSimple());
        page.Document.IsProgress = true;
        await page.Host.LayoutAsync();
        Assert.That(page.View.progress.IsVisible, Is.True);
        Assert.That(page.View.toolbar.saveButton.IsEffectivelyEnabled, Is.False);

        page.Document.IsProgress = false;
        await page.Host.LayoutAsync();
        Assert.That(page.View.progress.IsVisible, Is.False);
        Assert.That(page.View.toolbar.saveButton.IsEffectivelyEnabled, Is.True);
    }

    [AvaloniaTest]
    public async Task Saving_IsShownQuietly()
    {
        using var page = await DocumentTestPage.OpenAsync(TestPackages.CreateSimple());
        var mark = page.View.breadcrumbs.savingMark;
        var states = new List<(bool IsActive, bool IsPageEnabled)>();
        mark.Classes.CollectionChanged += (_, _) => states.Add((mark.Classes.Contains("active"), page.View.page.IsEnabled));

        page.Document.Package.Model.Name = "Новое имя";
        page.Click(page.View.toolbar.saveButton);
        await page.Host.WaitAsync(() => states.Count == 2);
        Assert.That(states, Is.EqualTo(new[] { (true, true), (false, true) }), "The user can go on editing");
        Assert.That(page.View.progress.IsVisible, Is.False);
        Assert.That(mark.Opacity, Is.Zero, "Fast saving must not blink");

        // Large packages are saved for several seconds
        var height = page.View.breadcrumbs.Bounds.Height;
        mark.Classes.Add("active");
        await page.Host.WaitAsync(() =>
        {
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            return mark.Opacity == 1;
        });

        Assert.That(page.View.breadcrumbs.Bounds.Height, Is.EqualTo(height), "Nothing is moved");
        await page.Host.ScreenshotAsync("document-saving");
    }

    [AvaloniaTest]
    public async Task Help_DescribesAllTypes()
    {
        using var page = await DocumentTestPage.OpenDemoAsync();
        page.Click(page.View.toolbar.helpButton);
        await page.Host.LayoutAsync();
        await page.Host.ScreenshotAsync("document-help");

        var help = (DocumentHelpView)((Flyout)page.View.toolbar.helpButton.Flyout!).Content!;
        var texts = help.FindAll<TextBlock>().Select(block => block.Text).ToArray();

        Assert.That(texts, Is.SupersetOf(new[]
        {
            "Справка", "Типы раундов", "Таблица", "Список тем", "Типы вопросов", "С кнопкой", "Со ставкой", "С секретом", "С секретом без вопроса", "Для себя", "Для всех", "Для всех со ставкой"
        }));

        page.Press(Key.Escape);
        Assert.That(page.View.toolbar.helpButton.Flyout!.IsOpen, Is.False);
    }

    [AvaloniaTest]
    public async Task Counter_ShowsFilledQuestions()
    {
        using var page = await DocumentTestPage.OpenAsync(TestPackages.CreateSimple());
        var toolbar = page.View.toolbar;
        Assert.That((toolbar.filledCount.Text, toolbar.questionCount.Text, toolbar.filledCount.Classes.Contains("complete")), Is.EqualTo(("3", "3", true)));

        page.Document.Package.Rounds[0].Themes[0].AddQuestion.Execute(null);
        await page.Host.LayoutAsync();
        Assert.That((toolbar.filledCount.Text, toolbar.questionCount.Text, toolbar.filledCount.Classes.Contains("complete")), Is.EqualTo(("3", "4", false)));
    }

    [AvaloniaTest]
    public async Task Page_LooksRight()
    {
        using var page = await DocumentTestPage.OpenDemoAsync();
        await page.Host.WaitAsync(() => page.Document.Images.Files.All(file => file.MediaSource != null));
        var question = page.Document.Package.Rounds[0].Themes[1].Questions[2];
        await page.NavigateAsync(question);
        page.Document.ActiveItem = question.Parameters.First(parameter => parameter.Key == "question").Value.ContentValue;
        page.Document.IsSideOpened = true;
        page.Document.SideIndex = 2;

        foreach (var theme in new[] { ThemeOption.Light, ThemeOption.Dark, ThemeOption.DarkGray })
        {
            AppSettings.Default.Theme = theme;
            await page.Host.ScreenshotAsync($"document-{theme}");
        }

        Assert.That(page.View.breadcrumbs.Bounds.Height, Is.GreaterThan(0));
    }
}
