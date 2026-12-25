using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Platform.Storage;
using NUnit.Framework;
using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views;
using SIQuester.Mac.Views.Flat;
using SIQuester.Model;
using SIQuester.ViewModel;
using System.Net;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Menus of the document toolbar and files dropped from Finder.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class DocumentActionsTests
{
    private static ContentItemsViewModel GetContent(QuestionViewModel question) =>
        question.Parameters.First(item => item.Key == QuestionParameterNames.Question).Value.ContentValue!;

    [AvaloniaTest]
    public async Task Menus_ContainOriginalCommands()
    {
        using var page = await DocumentTestPage.OpenAsync(TestPackages.CreateSimple());

        var saveMenu = await page.OpenMenuAsync(page.View.toolbar.saveMenuButton);
        Assert.That(DocumentTestPage.GetTitles(saveMenu), Is.EqualTo(new[]
        {
            "Сохранить как…", "Сохранить как шаблон…", "Таблица (PDF)…", "Таблица для редактирования (CSV)…", "YAML…", "Выбрать темы…"
        }));

        await page.Host.ScreenshotAsync("menu-save");
        await page.ChooseAsync(saveMenu, "Выбрать темы…");
        Assert.That(page.Document.Dialog, Is.InstanceOf<SelectThemesViewModel>());
        page.Press(Key.Escape);
        await page.Host.LayoutAsync();

        var actions = await page.OpenMenuAsync(page.View.toolbar.actionsButton);
        Assert.That(DocumentTestPage.GetTitles(actions), Is.EqualTo(new[]
        {
            "Вырезать", "Копировать", "Вставить",
            "Оформить для Теле- и Комп-SIGame", "Поправить для Теле- и Комп-SIGame", "Оформить для Спорт-SIGame", "Оформить для \"Миллионера\"", "Викифицировать",
            "Присоединить пакет…",
            "Свернуть всё медиа", "Развернуть всё медиа", "Загрузить всё внешнее медиа в пакет"
        }));
        await page.Host.ScreenshotAsync("menu-actions");

        await page.ChooseAsync(actions, "Оформить для Спорт-SIGame");
        Assert.That(page.Document.Package.Rounds[0].Themes[0].Questions.Select(question => question.Model.Price), Is.EqualTo(new[] { 10, 20, 30 }));
    }

    [AvaloniaTest]
    public async Task ExternalFiles_AreDownloaded_WhileDocumentIsEdited()
    {
        const string address = "http://localhost:18476/";
        using var page = await DocumentTestPage.OpenAsync(TestPackages.CreateSimple());
        using var server = new HttpListener();
        server.Prefixes.Add(address);
        server.Start();
        var gate = new TaskCompletionSource();
        var serving = ServeAsync();

        var questions = page.Document.Package.Rounds[0].Themes[0].Questions;
        string[] links = [$"{address}кадр 1.jpg?size=10", $"{address}missing.jpg", $"{address}page.jpg"];

        foreach (var (question, link) in questions.Zip(links))
        {
            GetContent(question).Add(new ContentItemViewModel(new ContentItem { Type = ContentTypes.Image, Value = link }));
        }

        var before = PackageAssert.GetXml(page.Document);
        page.Document.DownloadAllExternalMedia.Execute(null);
        page.Document.DownloadAllExternalMedia.Execute(null); // Impatient second click
        await page.Host.LayoutAsync();
        Assert.That((page.View.downloading.IsEffectivelyVisible, page.View.page.IsEnabled), Is.EqualTo((true, true)));

        gate.SetResult();
        await page.Host.WaitAsync(() => page.Host.Messages.Count > 0);
        await page.Host.LayoutAsync();
        Assert.That(page.View.downloading.IsVisible, Is.False);

        Assert.That(page.Host.Messages, Is.EqualTo(new[]
        {
            string.Join($"{Environment.NewLine}{Environment.NewLine}", "Загружено файлов: 1", $"R1:R1T1:200: {links[1]}: Файл удалён или перемещён", $"R1:R1T1:300: {links[2]}: Это веб-страница, а не файл")
        }));

        Assert.That(questions.Select(question => GetContent(question)[1].Model).Select(item => (item.IsRef, item.Value)), Is.EqualTo(new[] { (true, "кадр 1.jpg"), (false, links[1]), (false, links[2]) }));
        Assert.That(questions[0].Info.Sources, Is.EqualTo(new[] { links[0] }));
        Assert.That(page.Document.Images.GetLength("кадр 1.jpg"), Is.EqualTo(TestPackages.Picture.Length));
        PackageAssert.IsSingleStep(page.Document, before);
        server.Stop();
        await serving;

        async Task ServeAsync()
        {
            while (server.IsListening)
            {
                HttpListenerContext context;

                try
                {
                    context = await server.GetContextAsync();
                }
                catch (Exception exc) when (exc is HttpListenerException or ObjectDisposedException)
                {
                    return;
                }

                await gate.Task;
                var path = context.Request.Url!.AbsolutePath;
                context.Response.StatusCode = path == "/missing.jpg" ? 404 : 200;
                context.Response.ContentType = path == "/page.jpg" ? "text/html" : "image/jpeg";
                await context.Response.OutputStream.WriteAsync(TestPackages.Picture);
                context.Response.Close();
            }
        }
    }

    [AvaloniaTest]
    public async Task Table_ContainsTypedText()
    {
        using var page = await DocumentTestPage.OpenAsync(TestPackages.CreateSimple());
        using var dialogs = new FakeWizardDialogs { SavePath = Path.Combine(TestEnvironment.CreateFolder(), "вопросы.csv") };
        var package = page.Document.Package;

        page.Click(page.View.contentHost.FindAll<TextBox>().First(box => box.Text == package.Model.Name));
        page.Press(Key.A, RawInputModifiers.Control);
        page.Type("Новое имя");
        await page.ChooseAsync(await page.OpenMenuAsync(page.View.toolbar.saveMenuButton), "Таблица для редактирования (CSV)…");

        Assert.That(await File.ReadAllTextAsync(dialogs.SavePath), Does.Contain("R1T1Q1").And.Contain("Вопрос 1-1-3"));
        Assert.That(package.Model.Name, Is.EqualTo("Новое имя"), "The text is written before the command");
    }

    [AvaloniaTest]
    public async Task Cut_MovesNodeToClipboard()
    {
        using var page = await DocumentTestPage.OpenAsync(TestPackages.CreateSimple());
        var theme = page.Document.Package.Rounds[0].Themes[0];

        string[] answers() => [.. theme.Questions.Select(question => question.Right[0])];

        var actions = await page.OpenMenuAsync(page.View.toolbar.actionsButton);
        Assert.That(actions[0].IsEnabled, Is.False, "The package cannot be cut");
        page.Press(Key.Escape);

        await page.NavigateAsync(theme.Questions[0]);
        await page.ChooseAsync(await page.OpenMenuAsync(page.View.toolbar.actionsButton), "Вырезать");
        Assert.That(answers(), Is.EqualTo(new[] { "R1T1Q2", "R1T1Q3" }));

        page.Undo();
        Assert.That(answers(), Is.EqualTo(new[] { "R1T1Q1", "R1T1Q2", "R1T1Q3" }));
        page.Redo();

        await page.NavigateAsync(theme);
        await page.ChooseAsync(await page.OpenMenuAsync(page.View.toolbar.actionsButton), "Вставить");
        await page.Host.WaitAsync(() => theme.Questions.Count == 3);
        Assert.That(answers(), Is.EqualTo(new[] { "R1T1Q2", "R1T1Q3", "R1T1Q1" }));
    }

    [AvaloniaTest]
    public async Task Cut_ProcessesSelectedText_WhenTextIsEdited()
    {
        using var page = await DocumentTestPage.OpenAsync(TestPackages.CreateSimple());
        var question = page.Document.Package.Rounds[0].Themes[0].Questions[0];
        await page.NavigateAsync(question);

        var box = new TextBox { Text = "Первое второе", DataContext = question };
        await page.ShowEditorAsync(box);
        box.Focus();
        (box.SelectionStart, box.SelectionEnd) = (0, 7);

        await page.ChooseAsync(await page.OpenMenuAsync(page.View.toolbar.actionsButton), "Вырезать");
        await page.Host.WaitAsync(() => box.Text == "второе");
        Assert.That(page.Document.QuestionCount, Is.EqualTo(3), "The question stays");
    }

    [AvaloniaTest]
    public async Task Cut_KeepsNode_WhenItCannotBeCopied()
    {
        using var page = await DocumentTestPage.OpenAsync(TestPackages.CreateSimple());
        await page.NavigateAsync(page.Document.Package.Rounds[0].Themes[0].Questions[0]);

        // Any copying error is reported by the document
        page.Document.Error += (_, _) => { };
        var clipboard = Services.MacClipboardService.ClipboardProvider;
        Services.MacClipboardService.ClipboardProvider = () => throw new InvalidOperationException("Буфер обмена недоступен");

        try
        {
            DocumentCommands.CutNode(page.Document);
        }
        finally
        {
            Services.MacClipboardService.ClipboardProvider = clipboard;
        }

        Assert.That(page.Document.QuestionCount, Is.EqualTo(3));
        Assert.That(page.Host.Messages, Is.EqualTo(new[] { "Буфер обмена недоступен" }));
    }

    private static async Task<IDataTransfer> CreateFilesAsync(DocumentTestPage page, params string[] paths)
    {
        var data = new DataTransfer();

        foreach (var path in paths)
        {
            var file = await page.Window.StorageProvider.TryGetFileFromPathAsync(path);
            data.Add(DataTransferItem.CreateFile(file!));
        }

        return data;
    }

    private static async Task DropAsync(DocumentTestPage page, Control target, params string[] paths)
    {
        var data = await CreateFilesAsync(page, paths);
        var point = target.TranslatePoint(new Point(target.Bounds.Width / 2, target.Bounds.Height / 2), page.Window)!.Value;

        page.Window.DragDrop(point, RawDragEventType.DragEnter, data, DragDropEffects.Copy);
        page.Window.DragDrop(point, RawDragEventType.DragOver, data, DragDropEffects.Copy);
        page.Window.DragDrop(point, RawDragEventType.Drop, data, DragDropEffects.Copy);
        await page.Host.LayoutAsync();
    }

    [AvaloniaTest]
    public async Task MediaDroppedOnEditPanel_IsAddedToItsNode()
    {
        using var page = await DocumentTestPage.OpenAsync(TestPackages.CreateSimple());
        var theme = page.Document.Package.Rounds[0].Themes[0];
        AppSettings.Default.Edit = EditMode.FixedPanel;
        await page.ShowViewAsync(ViewMode.Flat);
        await page.NavigateAsync(theme.Questions[0]);
        var before = page.GetXml();

        Control findTitle(string text) => page.View.FindDescendant<NodeEditPanel>()!.FindAll<TextBlock>().First(block => block.IsEffectivelyVisible && block.Text == text);

        await DropAsync(page, findTitle("Вопрос"), TestPackages.CreatePicture("film_10.png"), TestPackages.CreatePicture("film_2.png"));

        Assert.That(
            GetContent(theme.Questions[0]).Select(item => item.Model.Value),
            Is.EqualTo(new[] { "Вопрос 1-1-1", "film_2.png", "film_10.png" }),
            "Files are added in the natural order");

        page.Undo();
        Assert.That(page.GetXml(), Is.EqualTo(before), "All files are added in one undo step");
        Assert.That(page.Document.Images.Files, Is.Empty);

        await page.NavigateAsync(theme);
        await DropAsync(page, findTitle("Тема"), TestPackages.CreatePicture("a.png"), TestPackages.CreatePicture("b.png"));
        Assert.That(theme.Questions.Skip(3).Select(question => GetContent(question)[0].Model.Value), Is.EqualTo(new[] { "a.png", "b.png" }));
        page.Undo();
        Assert.That(page.GetXml(), Is.EqualTo(before));
    }

    [AvaloniaTest]
    public async Task DroppedPackage_IsOpened()
    {
        using var page = await DocumentTestPage.OpenAsync(TestPackages.CreateSimple());
        var question = page.Document.Package.Rounds[0].Themes[0].Questions[0];
        await page.NavigateAsync(question);
        var before = page.GetXml();

        await DropAsync(page, page.FindNode(question)!, TestEnvironment.CopyPackage(TestPackages.CreateSimple(), "other.SIQ"), TestPackages.CreatePicture("a.png"));
        await page.Host.WaitAsync(() => page.Host.Main.ActiveDocument is { FileName: "other" });
        Assert.That(page.GetXml(), Is.EqualTo(before), "Nothing is added to the question under the pointer");
    }

    [AvaloniaTest]
    public async Task OtherDroppedFiles_AreProcessedByTheirType()
    {
        using var page = await DocumentTestPage.OpenAsync(TestPackages.CreateSimple());
        var package = page.Document.Package;
        var question = package.Rounds[0].Themes[0].Questions[0];

        Assert.That(DocumentFileDrop.GetTarget(["a.docx"], question), Is.Null);
        Assert.That(DocumentFileDrop.GetTarget(["a.png"], package), Is.Null);
        Assert.That(DocumentFileDrop.GetTarget(["a.png"], null), Is.Null);

        var text = Path.Combine(TestEnvironment.CreateFolder(), "Вопросы.TXT");
        await File.WriteAllTextAsync(text, "Тема: Проверка");
        DocumentFileDrop.GetTarget([text], null)!();
        await page.Host.WaitAsync(() => page.Host.Main.DocList.OfType<ImportTextViewModel>().Any());
    }
}
