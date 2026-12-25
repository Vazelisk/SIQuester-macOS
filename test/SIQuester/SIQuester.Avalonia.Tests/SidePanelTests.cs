using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using NUnit.Framework;
using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Controls;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views.Sidebar;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Side panel: tabs, authors and sources, statistics.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class SidePanelTests
{
    private const int AuthorsTab = 0;
    private const int SourcesTab = 1;
    private const int StatisticsTab = 6;

    private static async Task<T> OpenTabAsync<T>(DocumentTestPage page, int index) where T : Control
    {
        page.Document.SideIndex = index;
        page.Document.IsSideOpened = true;
        await page.Host.LayoutAsync();
        return page.View.FindDescendant<T>() ?? throw new InvalidOperationException("The tab is not shown");
    }

    private static SidePanelView GetPanel(DocumentTestPage page) => page.View.FindDescendant<SidePanelView>()!;

    [AvaloniaTest]
    public async Task Panel_IsOpenedAndClosed()
    {
        using var page = await DocumentTestPage.OpenDemoAsync();
        Assert.That(page.View.FindDescendant<SidePanelView>(), Is.Null);

        page.Click(page.View.toolbar.sidePanelButton);
        await page.Host.LayoutAsync();
        Assert.That(page.Document.IsSideOpened, Is.True);

        var panel = GetPanel(page);
        Assert.That(panel.Bounds.Width, Is.EqualTo(300));
        Assert.That(panel.TranslatePoint(default, page.View)!.Value.X, Is.Zero, "The panel is on the left as in the original");

        // The width set by the user is kept
        var splitter = page.View.splitter.TranslatePoint(new Point(2, 200), page.Window)!.Value;
        page.Window.MouseDown(splitter, MouseButton.Left);
        page.Window.MouseMove(splitter + new Point(80, 0));
        page.Window.MouseUp(splitter + new Point(80, 0), MouseButton.Left);
        await page.Host.LayoutAsync();
        Assert.That(panel.Bounds.Width, Is.EqualTo(380).Within(2));

        page.Click(panel.closeButton);
        await page.Host.LayoutAsync();
        Assert.That((page.Document.IsSideOpened, page.View.toolbar.sidePanelButton.IsChecked), Is.EqualTo((false, (bool?)false)));
        Assert.That(page.View.contentHost.TranslatePoint(default, page.View)!.Value.X, Is.Zero);

        page.Document.IsSideOpened = true;
        await page.Host.LayoutAsync();
        Assert.That(panel.Bounds.Width, Is.EqualTo(380).Within(2));
    }

    [AvaloniaTest]
    public async Task CopiedFiles_ArePasted_ToListOfFiles()
    {
        using var page = await DocumentTestPage.OpenAsync(EditorHost.CreateFrames());
        var before = page.Document.Images.Files.Count;
        var media = await OpenTabAsync<MediaStorageView>(page, 2);
        page.Click(media.FindDescendant<ListBoxItem>()!);

        var data = new DataTransfer();

        foreach (var file in EditorHost.CreatePictures("постер 1.jpg", "постер 2.jpg"))
        {
            var item = new DataTransferItem();
            item.SetFile((await page.Window.StorageProvider.TryGetFileFromPathAsync(new Uri(file)))!);
            data.Add(item);
        }

        await page.Window.Clipboard!.SetDataAsync(data);
        page.Press(Key.V, RawInputModifiers.Control);
        await page.Host.WaitAsync(() => page.Document.Images.Files.Count == before + 2);
        Assert.That(page.Document.Images.Files.Select(file => file.Model.Name), Does.Contain("постер 1.jpg").And.Contain("постер 2.jpg"));
        Assert.That(page.Document.Package.Rounds[0].Themes[0].Questions[0].GetContent().Count(), Is.EqualTo(6), "Questions are not changed");
    }

    [AvaloniaTest]
    public async Task Tabs_FollowDocument()
    {
        using var page = await DocumentTestPage.OpenDemoAsync();
        page.Document.IsSideOpened = true;
        await page.Host.LayoutAsync();
        var panel = GetPanel(page);

        var hints = panel.tabs.Items.OfType<ListBoxItem>().Select(ToolTip.GetTip);
        Assert.That(hints, Is.EqualTo(new[] { "Авторы", "Источники", "Изображения", "Аудио", "Видео", "HTML", "Статистика" }));

        for (var i = 0; i < panel.tabs.ItemCount; i++)
        {
            page.Click((Control)panel.tabs.Items[i]!);
            await page.Host.LayoutAsync();
            Assert.That(page.Document.SideIndex, Is.EqualTo(i));
            Assert.That(panel.title.Text, Is.EqualTo(ToolTip.GetTip((Control)panel.tabs.Items[i]!)));
            Assert.That(panel.content.Child!.IsEffectivelyVisible, Is.True);
            await page.Host.ScreenshotAsync($"side-{i}");
        }

        page.Document.SideIndex = 2;
        await page.Host.LayoutAsync();
        Assert.That((panel.tabs.SelectedIndex, panel.content.Child), Is.EqualTo((2, (object)panel.FindDescendant<MediaStorageView>()!)));

        // Nothing is lost when the panel is closed and opened again
        var view = panel.FindDescendant<MediaStorageView>()!;
        page.Click(view.directionButton);
        page.Document.IsSideOpened = false;
        await page.Host.LayoutAsync();
        page.Document.Images.AddFile(TestPackages.CreatePicture("новая.png"));
        await page.Host.LayoutAsync();
        page.Document.IsSideOpened = true;
        await page.Host.LayoutAsync();
        Assert.That((page.Document.SideIndex, panel.tabs.SelectedIndex, panel.content.Child), Is.EqualTo((2, 2, (Control)view)));
        Assert.That(((MediaFileItem)view.list.Items[^1]!).Name, Does.StartWith("07281bfc"), "The descending order is kept");
        Assert.That(view.list.Items.OfType<MediaFileItem>().Select(item => item.Name), Does.Contain("новая.png"));
    }

    [AvaloniaTest]
    public async Task Authors_AreEditedWithUndo()
    {
        using var page = await DocumentTestPage.OpenAsync(TestPackages.CreateSimple());
        var view = await OpenTabAsync<TextsStorageView>(page, AuthorsTab);
        var authors = page.Document.Authors.Collection;
        Assert.That(view.emptyText.IsVisible, Is.True);

        page.Click(view.addButton);
        await page.Host.LayoutAsync();
        Assert.That(page.Focused, Is.InstanceOf<CardTextBox>(), "The user is going to type a surname");

        page.Type("Иванов");
        Assert.That(authors[0].Surname, Is.Null.Or.Empty, "The text is written when the field loses the focus");
        page.Press(Key.Enter);
        Assert.That(authors[0].Surname, Is.EqualTo("Иванов"));

        // Visiting of a field changes nothing: empty fields stay null
        var before = page.GetXml();
        var fields = view.list.GetVisualDescendants().OfType<CardTextBox>().ToArray();
        Assert.That(fields, Has.Length.EqualTo(5));

        foreach (var field in fields[1..])
        {
            page.Press(Key.Tab);
            Assert.That(page.Focused, Is.EqualTo(field), "Tab goes to the next field of the card");
        }

        Assert.That(authors[0].Name, Is.Null);
        Assert.That(page.GetXml(), Is.EqualTo(before));

        page.Click(view.addButton);
        await page.Host.LayoutAsync();
        page.Type("Петров");
        page.Click(view.upButton);
        await page.Host.LayoutAsync();
        Assert.That(authors.Select(author => author.Surname), Is.EqualTo(new[] { "Петров", "Иванов" }), "The typed text is written before moving");
        Assert.That((view.upButton.IsEnabled, view.downButton.IsEnabled), Is.EqualTo((false, true)));
        await page.Host.ScreenshotAsync("side-authors");

        page.Undo();
        Assert.That(authors.Select(author => author.Surname), Is.EqualTo(new[] { "Иванов", "Петров" }));
        Assert.That(page.Document.Document.Authors.Select(author => author.Surname), Is.EqualTo(new[] { "Иванов", "Петров" }));

        page.Undo();
        page.Undo();
        Assert.That(authors, Has.Count.EqualTo(1));
    }

    [AvaloniaTest]
    public async Task RemovedAuthor_IsTracked_AfterUndo()
    {
        using var page = await DocumentTestPage.OpenAsync(TestPackages.CreateSimple());
        var author = new AuthorInfo { Id = "id1", Surname = "Иванов" };
        page.Document.Authors.Collection.Add(author);
        page.Document.Authors.Add.Execute(null);
        var added = page.Document.Authors.Collection[1];

        var view = await OpenTabAsync<TextsStorageView>(page, AuthorsTab);
        view.list.SelectedIndex = 1;
        await page.Host.LayoutAsync();
        page.Click(DocumentTestPage.FindButton(view.list.ContainerFromIndex(1)!, "Удалить"));
        Assert.That(page.Document.Authors.Collection, Is.EqualTo(new[] { author }));

        page.Undo();
        Assert.That(page.Document.Authors.Collection, Has.Count.EqualTo(2));

        page.Document.Changed = false;
        added.City = "Москва";
        Assert.That(page.Document.Changed, Is.True, "Changes of the restored author must be saved");
        page.Undo();
        Assert.That(added.City, Is.Null.Or.Empty);
    }

    [AvaloniaTest]
    public async Task LinkedSource_IsReplacedWithText_WhenItIsRemoved()
    {
        using var page = await DocumentTestPage.OpenAsync(TestPackages.CreateSimple());
        var source = new SourceInfo { Id = "id1", Author = "Толстой Л. Н.", Title = "Война и мир", Year = 1869 };
        page.Document.Sources.Collection.Add(source);

        var questions = page.Document.Package.Rounds[0].Themes[0].Questions;
        questions[0].Info.Sources.Add("@id1#, стр. 5");
        questions[2].Info.Sources.Add("Другой источник");
        questions[2].Info.Sources.Add("@id1");

        var view = await OpenTabAsync<TextsStorageView>(page, SourcesTab);
        var card = view.list.ContainerFromIndex(0)!;
        Assert.That(card.FindAll<NumberBox>().Single().Value, Is.EqualTo(1869));

        page.Click(DocumentTestPage.FindButton(card, "Перейти к использованию"));
        await page.Host.WaitAsync(() => page.Document.ActiveNode == questions[0]);
        page.Click(DocumentTestPage.FindButton(card, "Перейти к использованию"));
        await page.Host.WaitAsync(() => page.Document.ActiveNode == questions[2]);
        await page.Host.ScreenshotAsync("side-sources");

        view.list.SelectedIndex = 0;
        await page.Host.LayoutAsync();
        var before = page.GetXml();

        page.Host.Answer = (_, buttons) => buttons.First(button => button.Title == "Нет").Result;
        page.Click(DocumentTestPage.FindButton(card, "Удалить"));
        Assert.That(page.GetXml(), Is.EqualTo(before));
        Assert.That(page.Host.Messages.Single(), Does.Contain("Война и мир").And.Contain("(2)"));

        page.Host.Answer = null;
        page.Click(DocumentTestPage.FindButton(card, "Удалить"));
        Assert.That(page.Document.Sources.Collection, Is.Empty);
        Assert.That(questions[0].Info.Sources, Is.EqualTo(new[] { $"{source}, стр. 5" }));
        Assert.That(questions[2].Info.Sources, Is.EqualTo(new[] { "Другой источник", source.ToString() }));

        page.Undo();
        Assert.That(page.GetXml(), Is.EqualTo(before), "The card and all links are restored in one step");
    }

    [AvaloniaTest]
    public async Task Statistics_IsCreatedOnDemand_AndNavigates()
    {
        using var page = await DocumentTestPage.OpenDemoAsync();
        var document = page.Document;
        document.Images.AddFile(TestPackages.CreatePicture("лишняя.png"));
        document.Audio.AddFile(TestPackages.CreatePicture("лишний.mp3"));

        var question = document.Package.Rounds[0].Themes[1].Questions[0];
        var content = question.Parameters.First(item => item.Key == QuestionParameterNames.Question).Value.ContentValue!;
        content.Add(new ContentItemViewModel(new ContentItem { Type = ContentTypes.Image, IsRef = true, Value = "нет.png" }));

        var view = await OpenTabAsync<StatisticsView>(page, StatisticsTab);
        var statistics = document.Statistics;
        await page.Host.WaitAsync(() => statistics.Result.Length > 0);
        await page.Host.LayoutAsync();
        await page.Host.ScreenshotAsync("side-statistics");

        Assert.That(view.resultText.Text, Does.StartWith("Число раундов: 2").And.Contain("Число вопросов: 35"));
        Assert.That(view.progress.IsVisible, Is.False);

        async Task clickAsync(string warning)
        {
            var button = view.warnings.FindAll<Button>().Single(item => item.FindAll<TextBlock>().Any(block => block.Text?.Contains(warning) == true));
            page.Click(button);
            await page.Host.LayoutAsync();
        }

        // The tree had the focus before the click. It follows the active node after the navigation and must not deselect the item
        Assert.That(page.View.contentHost.IsKeyboardFocusWithin, Is.True);
        await clickAsync("нет.png");
        await page.Host.WaitAsync(() => document.ActiveNode == question);
        await page.Host.LayoutAsync();
        Assert.That((document.ActiveItem, content.CurrentItem?.Model.Value), Is.EqualTo(((object)content, "нет.png")));

        // The keyboard continues to work with the opened file
        await clickAsync("лишний.mp3");
        Assert.That((document.SideIndex, document.Audio.CurrentFile?.Name), Is.EqualTo((3, "лишний.mp3")));
        await page.Host.WaitAsync(() => page.Focused is ListBoxItem { DataContext: MediaFileItem { Name: "лишний.mp3" } });
        page.Press(Key.Back, RawInputModifiers.Control);
        Assert.That(document.Audio.Files.Select(file => file.Name), Does.Not.Contain("лишний.mp3"));
    }

    [AvaloniaTest]
    public async Task Warnings_AreAvailableFromKeyboard()
    {
        using var page = await DocumentTestPage.OpenAsync(TestPackages.CreateSimple());
        page.Document.Images.AddFile(TestPackages.CreatePicture("лишняя.png"));
        var view = await OpenTabAsync<StatisticsView>(page, StatisticsTab);
        await page.Host.WaitAsync(() => page.Document.Statistics.Warnings.Length > 0);
        await page.Host.LayoutAsync();

        view.warnings.FindDescendant<Button>()!.Focus(NavigationMethod.Tab);
        page.Press(Key.Enter);
        await page.Host.WaitAsync(() => page.Focused is ListBoxItem { DataContext: MediaFileItem { Name: "лишняя.png" } });
        Assert.That(page.Document.SideIndex, Is.EqualTo(2));
    }

    [AvaloniaTest]
    public async Task Statistics_IsRefreshed()
    {
        using var page = await DocumentTestPage.OpenAsync(TestPackages.CreateSimple());
        var view = await OpenTabAsync<StatisticsView>(page, StatisticsTab);
        await page.Host.WaitAsync(() => page.Document.Statistics.Result.Length > 0);
        Assert.That(view.outdatedText.IsVisible, Is.False);

        page.Document.Package.Rounds[0].Themes[0].Questions[0].Right[0] = "";
        page.Document.Package.Rounds[0].Themes[0].Questions[1].Right[0] = "Скобка (не закрыта";
        Assert.That(view.outdatedText.IsVisible, Is.True);

        page.Click(view.refreshButton);
        await page.Host.WaitAsync(() => view.resultText.Text!.Contains("100: Отсутствует правильный ответ"));
        Assert.That(view.outdatedText.IsVisible, Is.False);
        Assert.That(view.resultText.Text, Does.Contain("Некорректная расстановка скобок"));

        // Changes made while another tab is opened are noticed too
        page.Document.SideIndex = AuthorsTab;
        await page.Host.LayoutAsync();
        page.Document.Package.Model.Name = "Другое имя";
        page.Document.SideIndex = StatisticsTab;
        await page.Host.LayoutAsync();
        Assert.That(view.IsEffectivelyVisible && view.outdatedText.IsVisible, Is.True);

        page.Click(view.bracketsBox);
        await page.Host.WaitAsync(() => !view.resultText.Text!.Contains("скобок"));
        page.Click(view.authorsBox);
        await page.Host.WaitAsync(() => view.resultText.Text!.Contains("Отсутствуют авторы"));

        page.Click(view.copyButton);
        Assert.That(MacClipboardService.TryGetText(), Is.EqualTo(page.Document.Statistics.Result.Trim()));

        page.Document.Statistics.OnError(new InvalidOperationException("Ошибка проверки"));
        Assert.That(page.Host.Messages, Is.EqualTo(new[] { "Ошибка проверки" }));
    }

    [AvaloniaTest]
    public async Task UnusedFiles_AreDeletedInOneStep()
    {
        using var page = await DocumentTestPage.OpenDemoAsync();
        var document = page.Document;
        document.Images.AddFile(TestPackages.CreatePicture("лишняя1.png"));
        document.Images.AddFile(TestPackages.CreatePicture("лишняя2.png"));
        document.Html.AddFile(TestPackages.CreatePicture("лишняя.html"));
        var (images, html) = (document.Images.Files.Count, document.Html.Files.Count);

        var view = await OpenTabAsync<StatisticsView>(page, StatisticsTab);
        page.Click(view.removeUnusedButton);

        Assert.That(page.Host.Messages.Single(), Is.EqualTo(
            "Вы действительно хотите удалить все неиспользуемые в пакете медиафайлы: Изображение: лишняя1.png, Изображение: лишняя2.png, HTML: лишняя.html?"));
        Assert.That((document.Images.Files.Count, document.Html.Files.Count), Is.EqualTo((images - 2, html - 1)));

        page.Undo();
        Assert.That((document.Images.Files.Count, document.Html.Files.Count), Is.EqualTo((images, html)));
        page.Redo();

        page.Click(view.removeUnusedButton);
        Assert.That(page.Host.Messages.Last(), Is.EqualTo("Неиспользуемых файлов нет"));
    }

    /// <summary>
    /// Questions made by other editors can have scripts. They are not shown here, but their files must not be lost.
    /// </summary>
    [AvaloniaTest]
    public async Task FilesOfScripts_AreNotDeleted()
    {
        using var page = await DocumentTestPage.OpenAsync(TestPackages.CreateSimple());
        var document = page.Document;
        var question = document.Package.Rounds[0].Themes[0].Questions[1];

        var step = new Step();
        step.Parameters["content"] = new StepParameter
        {
            Type = StepParameterTypes.Content,
            ContentValue = [new ContentItem { Type = ContentTypes.Image, IsRef = true, Value = "сценарий.png" }]
        };

        question.Model.Script = new Script();
        question.Model.Script.Steps.Add(step);
        document.Images.AddFile(TestPackages.CreatePicture("сценарий.png"));
        document.Images.AddFile(TestPackages.CreatePicture("лишняя.png"));

        var view = await OpenTabAsync<StatisticsView>(page, StatisticsTab);
        page.Click(view.removeUnusedButton);

        Assert.That(document.Images.Files.Select(file => file.Name), Is.EqualTo(new[] { "сценарий.png" }));
        Assert.That(MediaUsage.Collect(document).Get(document.Images.Files[0]).Single().Node, Is.SameAs(question));
    }
}
