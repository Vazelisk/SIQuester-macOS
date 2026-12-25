using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using NUnit.Framework;
using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views.Tree;
using SIQuester.Model;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Drag and drop in the tree.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class TreeViewDragTests
{
    private static async Task<TreeHost> StartAsync(int rounds = 2, int themes = 2, int questions = 3)
    {
        var host = await TreeHost.StartAsync(TestPackages.CreateSimple(rounds, themes, questions));

        foreach (var theme in host.Package.Rounds[0].Themes)
        {
            theme.IsExpanded = true;
        }

        await host.LayoutAsync();
        return host;
    }

    private static string[] Answers(ThemeViewModel theme) => [.. theme.Questions.Select(question => question.Right.FirstOrDefault() ?? "")];

    private static int[] Prices(ThemeViewModel theme) => [.. theme.Questions.Select(question => question.Model.Price)];

    [AvaloniaTest]
    public async Task Question_IsMovedInsideTheme()
    {
        using var host = await StartAsync();
        var theme = host.Package.Rounds[0].Themes[0];
        var before = host.GetXml();

        // The upper half of a row is the place before it, the lower half is the place after it
        await host.DragAsync(host.GetPoint(host.Find<TreeGrip>(theme.Questions[0])), host.GetEmptyPoint(theme.Questions[2], 0.8));
        Assert.That(Answers(theme), Is.EqualTo(new[] { "R1T1Q2", "R1T1Q3", "R1T1Q1" }));
        Assert.That(Prices(theme), Is.EqualTo(new[] { 100, 200, 300 }));
        Assert.That(host.Document.ActiveNode, Is.EqualTo(theme.Questions[2]));

        await host.DragAsync(host.GetEmptyPoint(theme.Questions[2]), host.GetEmptyPoint(theme.Questions[1], 0.2));
        Assert.That(Answers(theme), Is.EqualTo(new[] { "R1T1Q2", "R1T1Q1", "R1T1Q3" }));

        host.Undo();
        host.Undo();
        Assert.That(host.GetXml(), Is.EqualTo(before), "Every move is one undo step");
    }

    [AvaloniaTest]
    public async Task Question_IsMovedToAnotherTheme_OrCopied()
    {
        using var host = await StartAsync();
        var (source, target) = (host.Package.Rounds[0].Themes[0], host.Package.Rounds[0].Themes[1]);

        // The header of an expanded theme is the place before its first question
        await host.DragAsync(host.GetEmptyPoint(source.Questions[1]), host.GetEmptyPoint(target));
        Assert.That(Answers(source), Is.EqualTo(new[] { "R1T1Q1", "R1T1Q3" }));
        Assert.That(Answers(target), Is.EqualTo(new[] { "R1T1Q2", "R1T2Q1", "R1T2Q2", "R1T2Q3" }));
        Assert.That(Prices(target), Is.EqualTo(new[] { 100, 200, 300, 400 }));

        // Option copies
        await host.DragAsync(host.GetEmptyPoint(source.Questions[0]), host.GetEmptyPoint(target.Questions[3], 0.9), RawInputModifiers.Alt);
        Assert.That(Answers(source), Is.EqualTo(new[] { "R1T1Q1", "R1T1Q3" }));
        Assert.That(Answers(target)[^1], Is.EqualTo("R1T1Q1"));

        // A collapsed theme gets the question to the end
        var collapsed = host.Package.Rounds[1].Themes[0];
        await host.DragAsync(host.GetPoint(host.Find<TreeGrip>(source.Questions[0])), host.GetEmptyPoint(collapsed));
        Assert.That(Answers(collapsed), Is.EqualTo(new[] { "R2T1Q1", "R2T1Q2", "R2T1Q3", "R1T1Q1" }));
        Assert.That(Prices(collapsed), Is.EqualTo(new[] { 200, 400, 600, 800 }));
    }

    [AvaloniaTest]
    public async Task Question_IsDroppedIntoEmptyTheme()
    {
        using var host = await StartAsync();
        var round = host.Package.Rounds[0];
        round.Themes.Add(new ThemeViewModel(new Theme { Name = "Пустая" }));
        await host.LayoutAsync();

        await host.DragAsync(host.GetEmptyPoint(round.Themes[0].Questions[0]), host.GetEmptyPoint(round.Themes[2]));
        Assert.That(Answers(round.Themes[2]), Is.EqualTo(new[] { "R1T1Q1" }));
        Assert.That(round.Themes[2].IsExpanded, Is.True);
    }

    [AvaloniaTest]
    public async Task Prices_AreKept_WhenRecalculationIsTurnedOff()
    {
        using var host = await StartAsync();
        AppSettings.Default.ChangePriceOnMove = false;
        var theme = host.Package.Rounds[0].Themes[0];

        await host.DragAsync(host.GetEmptyPoint(theme.Questions[0]), host.GetEmptyPoint(theme.Questions[2], 0.8));
        Assert.That(Prices(theme), Is.EqualTo(new[] { 200, 300, 100 }));
    }

    [AvaloniaTest]
    public async Task ThemeAndRound_AreMoved()
    {
        using var host = await StartAsync();
        var package = host.Package;
        var before = host.GetXml();

        // The area of a theme includes its questions: the lower part is the place after all of them
        await host.DragAsync(host.GetEmptyPoint(package.Rounds[1].Themes[1]), host.GetEmptyPoint(package.Rounds[0].Themes[0].Questions[2]));
        Assert.That(package.Rounds[0].Themes.Select(theme => theme.Model.Name), Is.EqualTo(new[] { "R1T1", "R2T2", "R1T2" }));
        Assert.That(Prices(package.Rounds[0].Themes[1]), Is.EqualTo(new[] { 100, 200, 300 }), "Prices depend on the round");
        Assert.That(package.Rounds[0].Themes[0].IsExpanded, Is.True);

        await host.DragAsync(host.GetEmptyPoint(package.Rounds[1]), host.GetEmptyPoint(package.Rounds[0], 0.3));
        Assert.That(package.Rounds.Select(round => round.Model.Name), Is.EqualTo(new[] { "R2", "R1" }));

        host.Undo();
        host.Undo();
        Assert.That(host.GetXml(), Is.EqualTo(before));
    }

    [AvaloniaTest]
    public async Task UselessAndCancelledDrag_ChangesNothing()
    {
        using var host = await StartAsync();
        var theme = host.Package.Rounds[0].Themes[0];

        await host.DragAsync(host.GetEmptyPoint(theme.Questions[1]), host.GetEmptyPoint(theme.Questions[1], 0.9));
        await host.DragAsync(host.GetEmptyPoint(theme.Questions[1]), host.GetEmptyPoint(theme.Questions[0], 0.9));
        await host.DragAsync(host.GetEmptyPoint(theme.Questions[1]), host.GetEmptyPoint(host.Package.Rounds[1]));
        await host.DragAsync(host.GetEmptyPoint(theme), host.GetEmptyPoint(theme.Questions[2]));

        // Selection of text inside a field is not dragging
        var box = host.Find<TextBox>(theme, "nameBox");
        await host.DragAsync(host.GetPoint(box, 0.1), host.GetEmptyPoint(host.Package.Rounds[0].Themes[1]));

        // Escape cancels dragging
        var window = host.App.Window;
        var (from, to) = (host.GetEmptyPoint(theme.Questions[0]), host.GetEmptyPoint(theme.Questions[2], 0.9));
        window.MouseDown(from, MouseButton.Left);
        window.MouseMove(to, RawInputModifiers.LeftMouseButton);
        Assert.That(ItemDrag.IsActive, Is.True);
        Assert.That(theme.Questions[0].IsDragged, Is.True);
        await host.ScreenshotAsync("drag");
        await host.PressAsync(Key.Escape);
        window.MouseUp(to, MouseButton.Left);
        await host.LayoutAsync();

        Assert.That(theme.Questions[0].IsDragged, Is.False);
        Assert.That(host.Document.Changed, Is.False);
    }

    [AvaloniaTest]
    public async Task DragNearEdge_ScrollsTree()
    {
        using var host = await TreeHost.StartAsync(TestPackages.CreateSimple(3, 10, 2), 1000, 500);
        var theme = host.Package.Rounds[0].Themes[0];
        var from = host.GetEmptyPoint(theme);
        var edge = host.GetPoint(host.View, 0.5, 0.98);
        var window = host.App.Window;

        window.MouseMove(from);
        window.MouseDown(from, MouseButton.Left);
        window.MouseMove(edge, RawInputModifiers.LeftMouseButton);
        await host.App.WaitAsync(() => host.Panel.Offset.Y > 200);

        // The dragged row has left the screen, but it still can be dropped
        window.MouseMove(host.GetPoint(host.View), RawInputModifiers.LeftMouseButton);
        await host.LayoutAsync();
        window.MouseUp(host.GetPoint(host.View), MouseButton.Left);
        await host.LayoutAsync();
        Assert.That(host.Package.Rounds[0].Themes.Select(item => item.Model.Name).ToList().IndexOf("R1T1"), Is.Not.Zero);
        Assert.That(host.Package.Rounds.Sum(round => round.Themes.Count), Is.EqualTo(30));
    }

    [AvaloniaTest]
    public async Task CollapsedRow_IsExpanded_WhenItemStaysOverIt()
    {
        using var host = await StartAsync();
        var source = host.Package.Rounds[0].Themes[0];
        var target = host.Package.Rounds[1].Themes[1];
        var window = host.App.Window;
        var (from, over) = (host.GetEmptyPoint(source.Questions[0]), host.GetEmptyPoint(target));

        window.MouseMove(from);
        window.MouseDown(from, MouseButton.Left);
        window.MouseMove(over, RawInputModifiers.LeftMouseButton);
        await host.App.WaitAsync(() => target.IsExpanded);
        await host.LayoutAsync();
        Assert.That(host.GetEmptyPoint(target).Y, Is.EqualTo(over.Y).Within(1), "The row stays under the pointer");

        // Now a place between questions can be selected
        var to = host.GetEmptyPoint(target.Questions[1], 0.8);
        window.MouseMove(to, RawInputModifiers.LeftMouseButton);
        window.MouseUp(to, MouseButton.Left);
        await host.LayoutAsync();
        Assert.That(Answers(target), Is.EqualTo(new[] { "R2T2Q1", "R2T2Q2", "R1T1Q1", "R2T2Q3" }));

        // Themes cannot be placed inside a theme, so it stays collapsed
        var theme = host.Package.Rounds[1].Themes[0];
        Assert.That(theme.IsExpanded, Is.False);
        await dragAsync(host.Package.Rounds[0].Themes[1], host.GetEmptyPoint(theme));
        Assert.That(theme.IsExpanded, Is.False);

        // The question goes to another tab, so rows on its way do not matter
        await dragAsync(target.Questions[0], host.GetEmptyPoint(theme), new Point(300, 80));
        Assert.That(theme.IsExpanded, Is.False);

        async Task dragAsync(IItemViewModel item, params Point[] points)
        {
            from = host.GetEmptyPoint(item);
            window.MouseMove(from);
            window.MouseDown(from, MouseButton.Left);

            foreach (var point in points)
            {
                window.MouseMove(point, RawInputModifiers.LeftMouseButton);
            }

            await host.LayoutAsync(1000);
            await host.PressAsync(Key.Escape);
            window.MouseUp(points[^1], MouseButton.Left);
        }
    }

    [AvaloniaTest]
    public async Task Question_IsDraggedToAnotherPackage()
    {
        using var host = await StartAsync();
        var theme = host.Package.Rounds[0].Themes[0];
        host.App.Main.Open.Execute(TestPackages.CreateSimple(1, 1, 1));
        await host.App.WaitAsync(() => host.App.Main.DocList.Count == 2 && host.App.Main.ActiveDocument != host.Document);
        await host.LayoutAsync();
        using var target = await TreeHost.AttachAsync(host.App);
        host.App.Window.Activate(host.Document);
        await host.LayoutAsync();

        var window = host.App.Window;
        var from = host.GetEmptyPoint(theme.Questions[0]);
        var tab = window.FindDescendant<ListBoxItem>(item => item.DataContext == target.Document)!;

        window.MouseMove(from);
        window.MouseDown(from, MouseButton.Left);
        window.MouseMove(host.GetPoint(tab), RawInputModifiers.LeftMouseButton);
        await host.LayoutAsync();
        Assert.That(host.App.Main.ActiveDocument, Is.EqualTo(target.Document), "A tab is activated during dragging");

        var to = target.GetEmptyPoint(target.Package.Rounds[0].Themes[0]);
        window.MouseMove(to, RawInputModifiers.LeftMouseButton);
        window.MouseUp(to, MouseButton.Left);
        await host.LayoutAsync();

        Assert.That(Answers(target.Package.Rounds[0].Themes[0]), Is.EqualTo(new[] { "R1T1Q1", "R1T1Q1" }));
        Assert.That(Answers(theme), Is.EqualTo(new[] { "R1T1Q2", "R1T1Q3" }));
    }

    [AvaloniaTest]
    public async Task Media_IsAddedToQuestionAndTheme()
    {
        using var host = await StartAsync();
        var theme = host.Package.Rounds[0].Themes[0];
        var media = host.Document.Images.AddFile(TestPackages.CreatePicture("a.png"));

        // The side panel starts dragging the same way
        var source = new Border
        {
            Background = Brushes.Gray,
            Width = 60,
            Height = 20,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom
        };

        source.PointerPressed += (_, e) => ItemDrag.Prepare(source, media, media.Name, e);
        host.App.Window.FindDescendant<Panel>(panel => panel.Name == "workspaces")!.Children.Add(source);
        await host.LayoutAsync();

        await host.DragAsync(host.GetPoint(source), host.GetEmptyPoint(theme.Questions[0]));
        var content = theme.Questions[0].Model.GetContent().ToArray();
        Assert.That(content.Select(item => item.Type), Is.EqualTo(new[] { ContentTypes.Text, ContentTypes.Image }));
        Assert.That((content[1].Value, content[1].IsRef), Is.EqualTo(("a.png", true)));
        Assert.That(host.Document.ActiveNode, Is.EqualTo(theme.Questions[0]));

        // A theme gets a new question
        await host.DragAsync(host.GetPoint(source), host.GetEmptyPoint(theme));
        Assert.That(theme.Questions, Has.Count.EqualTo(4));
        Assert.That(theme.Questions[3].Model.GetContent().Single().Value, Is.EqualTo("a.png"));
        Assert.That(theme.Questions[3].Model.Price, Is.EqualTo(400));
        host.Undo();
        Assert.That(theme.Questions, Has.Count.EqualTo(3));
        Assert.That(host.Document.Images.Files, Has.Count.EqualTo(1));

        // A question which was empty on purpose becomes a usual one
        theme.Questions[2].SwitchEmpty.Execute(null);
        await host.LayoutAsync();
        await host.DragAsync(host.GetPoint(source), host.GetEmptyPoint(theme.Questions[2]));
        Assert.That(theme.Questions[2].Model.Price, Is.EqualTo(300));
        Assert.That(theme.Questions[2].Model.GetContent().Single().Value, Is.EqualTo("a.png"));
        host.Undo();
        Assert.That(theme.Questions[2].Model.Price, Is.EqualTo(Question.InvalidPrice));
    }

    [AvaloniaTest]
    public async Task MediaOfAnotherPackage_IsCopied()
    {
        using var host = await StartAsync();
        var media = host.Document.Images.AddFile(TestPictures.Create(Path.Combine(TestEnvironment.CreateFolder(), "a.png")));
        host.App.Main.Open.Execute(TestPackages.CreateSimple());
        await host.App.WaitAsync(() => host.App.Main.DocList.Count == 2 && host.App.Main.ActiveDocument != host.Document);
        await host.LayoutAsync();
        using var target = await TreeHost.AttachAsync(host.App);
        var theme = target.Package.Rounds[0].Themes[0];

        ContentCommands.Add(media, theme.Questions[0]);
        ContentCommands.Add(media, theme.Questions[1]);
        Assert.That(target.Document.Images.Files.Select(file => file.Name), Is.EqualTo(new[] { "a.png" }), "The same file is not added twice");
        Assert.That(theme.Questions.Take(2).Select(question => question.Model.GetContent().Last().Value), Is.EqualTo(new[] { "a.png", "a.png" }));

        target.Undo();
        target.Undo();
        Assert.That(target.Document.Images.Files, Is.Empty);
        Assert.That(host.Document.Images.Files, Has.Count.EqualTo(1));
    }

    [AvaloniaTest]
    public async Task ContentItem_IsMovedToAnotherQuestion()
    {
        using var host = await StartAsync();
        var theme = host.Package.Rounds[0].Themes[0];
        var before = host.GetXml();
        var item = NodeCommands.GetBody(theme.Questions[0])![0];

        ContentCommands.Transfer([item], theme.Questions[1], false);
        Assert.That(theme.Questions[1].Model.GetContent().Select(content => content.Value), Is.EqualTo(new[] { "Вопрос 1-1-2", "Вопрос 1-1-1" }));
        Assert.That(theme.Questions[0].Model.GetContent().Single().Value, Is.Empty, "A question always has a body");

        host.Undo();
        Assert.That(host.GetXml(), Is.EqualTo(before));
    }

    #region Files

    [AvaloniaTest]
    public async Task Files_AreAddedToQuestion_InNaturalOrder()
    {
        using var host = await StartAsync();
        var question = host.Package.Rounds[0].Themes[0].Questions[0];
        var before = host.GetXml();
        var names = new[] { "кадр_10.png", "кадр_2.png", "кадр_1.png" };

        await host.DropFilesAsync(host.GetEmptyPoint(question), [.. names.Select(TestPackages.CreatePicture)]);
        Assert.That(question.Model.GetContent().Skip(1).Select(item => item.Value), Is.EqualTo(new[] { "кадр_1.png", "кадр_2.png", "кадр_10.png" }));
        Assert.That(host.Document.Images.Files, Has.Count.EqualTo(3));

        host.Undo();
        Assert.That(host.GetXml(), Is.EqualTo(before), "All files are added in one step");
        Assert.That(host.Document.Images.Files, Is.Empty);
    }

    [AvaloniaTest]
    public async Task Files_CreateQuestionsInTheme_AndUnknownFormatsAreReported()
    {
        using var host = await StartAsync();
        var theme = host.Package.Rounds[1].Themes[0];
        var unknown = TestPackages.CreatePicture("scan.tiff");

        await host.DropFilesAsync(host.GetEmptyPoint(theme), TestPackages.CreatePicture("b.png"), TestPackages.CreatePicture("a.png"), unknown);
        Assert.That(theme.Questions.Skip(3).Select(question => question.Model.GetContent().Single().Value), Is.EqualTo(new[] { "a.png", "b.png" }));
        Assert.That(theme.IsExpanded, Is.True);
        Assert.That(host.Document.ActiveNode, Is.EqualTo(theme.Questions[3]), "New questions are shown");
        Assert.That(host.App.Messages.Single(), Does.Contain("scan.tiff"));

        host.App.Messages.Clear();
        await host.DropFilesAsync(host.GetEmptyPoint(host.Package.Rounds[1]), TestPackages.CreatePicture("c.png"));
        Assert.That(host.Document.Images.Files, Has.Count.EqualTo(2), "A round cannot contain media");
        Assert.That(host.Panel.RealizedViews.Any(view => view.IsDropTarget), Is.False);
    }

    [AvaloniaTest]
    public async Task Packages_AreOpenedByWindow_AndTextsAreImported()
    {
        using var host = await StartAsync();
        await host.DropFilesAsync(host.GetEmptyPoint(host.Package.Rounds[0].Themes[0]), TestPackages.CreateSimple());
        await host.App.WaitAsync(() => host.App.Main.DocList.OfType<QDocument>().Count() == 2);
        host.App.Window.Activate(host.Document);
        await host.LayoutAsync();

        var text = Path.Combine(TestEnvironment.CreateFolder(), "questions.txt");
        await File.WriteAllTextAsync(text, "Тема\r\n1. Вопрос\r\nОтвет: ответ\r\n");
        await host.DropFilesAsync(host.GetEmptyPoint(host.Package.Rounds[0]), text);
        await host.App.WaitAsync(() => host.App.Main.DocList.OfType<ImportTextViewModel>().Any());
    }

    #endregion
}
