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
using SIQuester.Mac.Views.Editors;
using SIQuester.Mac.Views.Flat;
using SIQuester.Mac.Views.Sidebar;
using SIQuester.Model;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Files from Finder, media of the side panel and content fragments dropped on tiles.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class FlatViewDropTests
{
    private static ContentItem[] Content(QuestionViewModel question) => [.. question.Model.GetContent()];

    private static async Task<IDataTransfer> CreateFilesAsync(FlatHost host, params string[] paths)
    {
        var data = new DataTransfer();

        foreach (var path in paths)
        {
            var file = await host.Window.StorageProvider.TryGetFileFromPathAsync(path) ?? throw new FileNotFoundException(path);
            data.Add(DataTransferItem.CreateFile(file));
        }

        return data;
    }

    private static string? Hint(FlatHost host) =>
        host.View.FindDescendant<Border>(border => border.Classes.Contains("dropHint") && border.IsVisible)?.FindDescendant<TextBlock>()?.Text;

    /// <summary>
    /// Creates files in one folder: Finder passes them in any order.
    /// </summary>
    private static string[] CreatePictures(params string[] names)
    {
        var folder = TestEnvironment.CreateFolder();

        return [.. names.Select(name =>
        {
            var path = Path.Combine(folder, name);
            File.WriteAllBytes(path, TestPackages.Picture);
            return path;
        })];
    }

    private static async Task<string?> DropAsync(FlatHost host, Point point, string[] files, string? screenshot = null)
    {
        var data = await CreateFilesAsync(host, files);
        host.Window.DragDrop(point, RawDragEventType.DragEnter, data, DragDropEffects.Copy);
        host.Window.DragDrop(point, RawDragEventType.DragOver, data, DragDropEffects.Copy);
        await host.LayoutAsync();
        var hint = Hint(host);

        if (screenshot != null)
        {
            await host.App.ScreenshotAsync(screenshot);
        }

        host.Window.DragDrop(point, RawDragEventType.Drop, data, DragDropEffects.Copy);
        await host.LayoutAsync();
        Assert.That(Hint(host), Is.Null);
        return hint;
    }

    [AvaloniaTest]
    public async Task Files_AreAddedToQuestion_InNaturalOrder()
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(1, 1, 2), edit: EditMode.FixedPanel);
        var question = host.Question(0, 0, 1);
        var before = host.GetXml();
        AppSettings.Default.UseImageDuration = true;
        AppSettings.Default.ImageDurationSeconds = 7;

        var hint = await DropAsync(host, host.PointOf(host.Cell(question)), CreatePictures("кадр10.png", "кадр2.png", "кадр1.png"), "flat-drop-question");

        Assert.That(hint, Is.EqualTo("Добавить в вопрос 200"));
        Assert.That(Content(question).Select(item => item.Value), Is.EqualTo(new[] { "Вопрос 1-1-2", "кадр1.png", "кадр2.png", "кадр10.png" }));
        Assert.That(Content(question).Skip(1).All(item => item is { Type: ContentTypes.Image, IsRef: true, Duration.TotalSeconds: 7 }));
        Assert.That(host.Document.Images.Files, Has.Count.EqualTo(3));
        Assert.That(host.Document.ActiveNode, Is.EqualTo(question));

        host.Undo();
        Assert.That(host.GetXml(), Is.EqualTo(before), "All files are a single undo step");
        Assert.That(host.Document.Images.Files, Is.Empty);
        Assert.That(host.Document.OperationsManager.Undo.CanBeExecuted, Is.False);
    }

    [AvaloniaTest]
    public async Task Files_CreateQuestions_InTheme()
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(1, 2, 2));
        var theme = host.Package.Rounds[0].Themes[1];
        theme.AddQuestion.Execute(null); // A blank question is filled first
        await host.LayoutAsync();
        var before = host.GetXml();

        var hint = await DropAsync(host, host.PointOf(host.Cell(theme)), CreatePictures("b.png", "c.png", "a.png"), "flat-drop-theme");

        Assert.That(hint, Is.EqualTo("Новые вопросы в теме «R1T2»: 3"));
        Assert.That(theme.Questions.Select(question => question.Model.Price), Is.EqualTo(new[] { 100, 200, 300, 400, 500 }));
        Assert.That(theme.Questions.Skip(2).Select(question => Content(question).Single().Value), Is.EqualTo(new[] { "a.png", "b.png", "c.png" }));
        Assert.That(host.Document.ActiveNode, Is.EqualTo(theme.Questions[2]));
        Assert.That(host.View.FindCell(theme.Questions[4]), Is.Not.Null);

        host.Undo();
        Assert.That(host.GetXml(), Is.EqualTo(before));
    }

    [AvaloniaTest]
    public async Task Files_MakeEmptyQuestionUsual()
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(1, 1, 3));
        var question = host.Question(0, 0, 1);
        question.SwitchEmpty.Execute(null);
        await host.LayoutAsync();

        await DropAsync(host, host.PointOf(host.Cell(question)), CreatePictures("a.png"));
        Assert.That(question.Model.Price, Is.EqualTo(200));
        Assert.That(Content(question).Single().Value, Is.EqualTo("a.png"));

        host.Undo();
        Assert.That(question.Model.Price, Is.EqualTo(Question.InvalidPrice));
    }

    [AvaloniaTest]
    public async Task OtherFiles_AreLeftToPageAndWindow()
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(1, 1, 2));
        var tile = host.PointOf(host.Cell(host.Question(0, 0, 0)));
        var tabs = host.App.Main.DocList;

        // There is no theme and no question under the package name
        Assert.That(await DropAsync(host, host.PointOf(host.Cell(host.Package)), CreatePictures("a.png")), Is.Null);

        Assert.That(await DropAsync(host, tile, [TestPackages.CreateSimple(1, 1, 1)]), Is.Null);
        await host.App.WaitAsync(() => tabs.Count == 2);

        host.Window.Activate(host.Document);
        await host.LayoutAsync();
        var text = Path.Combine(TestEnvironment.CreateFolder(), "notes.txt");
        File.WriteAllText(text, "text");
        Assert.That(await DropAsync(host, tile, [text]), Is.Null);
        await host.App.WaitAsync(() => tabs.Count == 3);

        Assert.That(host.Document.Changed, Is.False);
    }

    [AvaloniaTest]
    public async Task LargeFiles_AreRefused_WithOneMessage()
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(1, 1, 1));
        host.Package.HasQualityControl = true;
        var folder = TestEnvironment.CreateFolder();
        var files = Enumerable.Range(1, 12).Select(i => Path.Combine(folder, $"{i}.png")).ToArray();

        foreach (var file in files)
        {
            File.WriteAllBytes(file, new byte[1024 * 1024 + 1]);
        }

        await DropAsync(host, host.PointOf(host.Cell(host.Package.Rounds[0].Themes[0])), files);
        Assert.That(host.App.Messages, Has.Count.EqualTo(1));
        Assert.That(host.App.Messages[0], Does.Contain("10.png").And.Contain("и ещё 2"));
        Assert.That(host.Package.Rounds[0].Themes[0].Questions, Has.Count.EqualTo(1), "Blank questions must not appear");
    }

    [AvaloniaTest]
    public async Task Hint_ExplainsDrop_AndDisappears()
    {
        using var host = await FlatHost.StartAsync();
        host.Document.SideIndex = 2;
        host.Document.IsSideOpened = true;
        await host.LayoutAsync();

        var card = host.PointOf(FlatHost.Find<ListBoxItem>(FlatHost.Find<MediaStorageView>(host.Window), item => item.DataContext is MediaFileItem), 0.3, 0.3);
        var question = host.PointOf(host.Cell(host.Question(0, 0, 0)));

        await host.DragAsync(card, question, drop: false);
        Assert.That(Hint(host), Is.EqualTo("Добавить в вопрос 100"));
        await host.App.ScreenshotAsync("flat-drop-media");

        host.Window.MouseMove(host.PointOf(host.Cell(host.Package.Rounds[1].Themes[0])), RawInputModifiers.LeftMouseButton);
        Assert.That(Hint(host), Is.EqualTo("Новый вопрос в теме «Тема 1»: 1"));

        // The hint disappears when the item leaves the tiles
        host.Window.MouseMove(new Point(300, 40), RawInputModifiers.LeftMouseButton);
        host.Window.MouseMove(new Point(310, 40), RawInputModifiers.LeftMouseButton);
        Assert.That(Hint(host), Is.Null);

        host.Window.MouseMove(question, RawInputModifiers.LeftMouseButton);
        Assert.That(Hint(host), Is.Not.Null);
        await host.PressAsync(Key.Escape);
        Assert.That(Hint(host), Is.Null, "Dragging is cancelled");
        host.Window.MouseUp(question, MouseButton.Left);
        await host.LayoutAsync();
        Assert.That(host.Document.Changed, Is.False);
    }

    [AvaloniaTest]
    public async Task Picture_IsMoved_FromPanelToOtherQuestion()
    {
        using var host = await FlatHost.StartAsync(edit: EditMode.FixedPanel);
        var (from, to) = (host.Question(0, 1, 2), host.Question(0, 0, 0));
        var images = host.Document.Images.Files.Select(file => file.Model.Name).ToArray();
        var before = host.GetXml();
        await host.ClickAsync(from);

        var picture = FlatHost.Find<ContentItemView>(FlatHost.Find<NodeEditPanel>(host.View), item => item.Item.Model.Type == ContentTypes.Image);
        await host.DragAsync(host.PointOf(picture), host.PointOf(host.Cell(to)));
        Assert.That(Content(to).Select(item => item.Type), Is.EqualTo(new[] { ContentTypes.Text, ContentTypes.Image }));
        Assert.That(Content(from).Select(item => item.Type), Is.EqualTo(new[] { ContentTypes.Text }));
        Assert.That(host.Document.Images.Files.Select(file => file.Model.Name), Is.EquivalentTo(images), "The file must stay in the package");
        Assert.That(host.Document.ActiveNode, Is.EqualTo(from), "The user goes on with the same question");

        // The rest of the content is copied to an empty question
        var empty = host.Question(0, 0, 8);
        var text = FlatHost.Find<ContentItemView>(FlatHost.Find<NodeEditPanel>(host.View));
        await host.DragAsync(host.PointOf(text, 0.01), host.PointOf(host.Cell(empty)), RawInputModifiers.Alt);
        Assert.That(Content(empty).Select(item => item.Placement), Is.EqualTo(new[] { ContentPlacements.Replic }));
        Assert.That(Content(from), Has.Length.EqualTo(1));
        Assert.That(host.Document.ActiveNode, Is.EqualTo(from));

        host.Undo();
        host.Undo();
        Assert.That(host.GetXml(), Is.EqualTo(before));
        Assert.That(host.Document.OperationsManager.Undo.CanBeExecuted, Is.False);
    }
}
