using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;
using NUnit.Framework;
using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views;
using SIQuester.Mac.Views.Editors;
using SIQuester.Mac.Views.Flat;
using SIQuester.Mac.Views.Sidebar;
using SIQuester.Model;
using SIQuester.ViewModel;
using static SIQuester.Mac.Tests.FlatHost;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Tiles together with other parts of the document page: search, toolbars, side panel, dialogs, other documents, clipboard.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class FlatPageTests
{
    private const RawInputModifiers Command = RawInputModifiers.Control; // The headless platform uses the Windows configuration
    private const int ImagesTab = 2;

    private static ContentItem[] Content(QuestionViewModel question) => [.. question.Model.GetContent()];

    private static DocumentView Page(FlatHost host) => host.View.FindAncestor<DocumentView>()!;

    [AvaloniaTest]
    public async Task Search_ShowsFoundTile_AndEscapeReturnsToIt()
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(4, 12, 5), FlatScale.Question);
        await host.PressAsync(Key.F, Command);
        Page(host).toolbar.searchBox.Focus();
        await host.TypeAsync("R3T7Q4");
        await host.PressAsync(Key.Enter);
        var question = host.Question(2, 6, 3);
        await host.App.WaitAsync(() => host.Document.ActiveNode == question);
        await host.LayoutAsync();

        Assert.That(host.Cell(question).Classes, Does.Contain("selected"));
        Assert.That((host.Window.InputHitTest(host.PointOf(host.Cell(question))) as Visual).FindAncestor<FlatCellView>()?.Node, Is.EqualTo(question), "The tile must be visible");

        await host.PressAsync(Key.Escape);
        Assert.That(host.AreTilesFocused);
        await host.PressAsync(Key.Right);
        Assert.That(host.Document.ActiveNode, Is.EqualTo(host.Question(2, 6, 4)));
    }

    [AvaloniaTest]
    public async Task SidePanelImage_IsDragged_ToQuestionAndTheme()
    {
        using var host = await FlatHost.StartAsync();
        host.Document.SideIndex = ImagesTab;
        host.Document.IsSideOpened = true;
        await host.LayoutAsync();
        var before = host.GetXml();
        var fileCount = host.Document.Images.Files.Count;

        var card = Find<ListBoxItem>(Find<MediaStorageView>(host.Window), item => item.DataContext is MediaFileItem);
        var name = ((MediaFileItem)card.DataContext!).Name;
        var question = host.Question(0, 0, 0);

        await host.DragAsync(host.PointOf(card, 0.3, 0.3), host.PointOf(host.Cell(question)));
        Assert.That(Content(question).Select(item => item.Value), Is.EqualTo(new[] { "Это текст вопроса", name }));
        Assert.That(host.Document.ActiveNode, Is.EqualTo(question));

        var theme = host.Package.Rounds[0].Themes[3];
        var count = theme.Questions.Count;
        await host.DragAsync(host.PointOf(card, 0.3, 0.3), host.PointOf(host.Cell(theme)));
        Assert.That(theme.Questions, Has.Count.EqualTo(count + 1));
        Assert.That(Content(theme.Questions[^1]).Single().Value, Is.EqualTo(name));
        Assert.That(host.Document.Images.Files, Has.Count.EqualTo(fileCount), "The file is used, not copied");

        host.Undo();
        host.Undo();
        Assert.That(host.GetXml(), Is.EqualTo(before));
    }

    [AvaloniaTest]
    public async Task Question_IsDragged_ToOtherPackage_OverItsTab()
    {
        using var host = await FlatHost.StartAsync();
        var source = host.Document;
        var question = host.Question(0, 1, 2); // Contains a picture
        host.App.Main.Open.Execute(TestPackages.CreateSimple(1, 1, 2));
        await host.App.WaitAsync(() => host.App.Main.ActiveDocument is { } document && document != source);
        await host.LayoutAsync();
        var target = host.App.Main.ActiveDocument!;
        var tabs = host.Window.FindControl<ListBox>("tabs")!;

        await host.ClickAsync(tabs.ContainerFromItem(source)!);
        Assert.That(host.App.Main.ActiveDocument, Is.EqualTo(source));

        await host.DragAsync(host.PointOf(host.Cell(question)), host.PointOf(tabs.ContainerFromItem(target)!), drop: false);
        await host.LayoutAsync();
        Assert.That(host.App.Main.ActiveDocument, Is.EqualTo(target), "The other document is shown while the pointer is over its tab");

        var theme = target.Package.Rounds[0].Themes[0];
        var point = host.PointOf(FindView(host.App, target).FindCell(theme.Questions[0])!, 0.9);
        host.Window.MouseMove(point, RawInputModifiers.LeftMouseButton);
        host.Window.MouseUp(point, MouseButton.Left);
        await host.LayoutAsync();

        Assert.That(theme.Questions.Select(item => item.Right[0]), Is.EqualTo(new[] { "R1T1Q1", "Изображение", "R1T1Q2" }));
        Assert.That(target.Images.Files, Has.Count.EqualTo(1), "The picture is copied together with the question");
        Assert.That(source.Package.Rounds[0].Themes[1].Questions, Does.Not.Contain(question));

        host.Undo();
        Assert.That(theme.Questions, Has.Count.EqualTo(2));
        Assert.That(target.Images.Files, Is.Empty);
    }

    [AvaloniaTest]
    public async Task ContextToolbar_WorksWithTiles()
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(1, 1, 2), edit: EditMode.FixedPanel);
        var question = host.Question(0, 0, 0);
        var toolbar = Page(host).contextToolbar;
        await host.ClickAsync(question);

        // A command which adds a field moves the focus to it
        await host.ClickAsync(DocumentTestPage.FindButton(toolbar, "Авторы"));
        await host.LayoutAsync();
        await host.TypeAsync("Иван Петров");
        await host.PressAsync(Key.Escape);
        Assert.That(question.Info.Authors, Is.EqualTo(new[] { "Иван Петров" }));
        Assert.That(host.AreTilesFocused);

        // Commands of the edited list appear when the text of the question gets the focus
        await host.PressAsync(Key.Enter);
        Assert.That(host.Document.ActiveItem, Is.InstanceOf<ContentItemsViewModel>());
        await host.ClickAsync(DocumentTestPage.FindButton(toolbar, "Добавить устный текст"));
        await host.LayoutAsync();
        await host.TypeAsync("Внимание на экран");
        await host.PressAsync(Key.Escape);
        Assert.That(Content(question).Select(item => (item.Value, item.Placement)), Is.EqualTo(new[] { ("Вопрос 1-1-1", ContentPlacements.Screen), ("Внимание на экран", ContentPlacements.Replic) }));

        await host.ClickAsync(question);
        Assert.That(host.Document.ActiveItem, Is.Null, "Commands act on the question again");
    }

    [AvaloniaTest]
    public async Task CopiedFile_IsPasted_ToSelectedTile()
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(1, 1, 2));
        var question = host.Question(0, 0, 1);
        var file = await host.Window.StorageProvider.TryGetFileFromPathAsync(TestPackages.CreatePicture("кадр.png"));
        await host.Window.Clipboard!.SetFileAsync(file);

        await host.ClickAsync(question);
        await host.PressAsync(Key.V, Command);
        await host.App.WaitAsync(() => Content(question).Length == 2);
        Assert.That(Content(question)[1], Has.Property(nameof(ContentItem.Type)).EqualTo(ContentTypes.Image).And.Property(nameof(ContentItem.Value)).EqualTo("кадр.png"));

        host.Undo();
        Assert.That(Content(question), Has.Length.EqualTo(1));
        Assert.That(host.Document.Images.Files, Is.Empty);
    }

    [AvaloniaTest]
    public async Task Preview_ReturnsFocus_ToTiles()
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(1, 1, 3));
        await host.ClickAsync(host.Question(0, 0, 1));
        await host.ChooseAsync(host.Question(0, 0, 1), "Предпросмотр вопроса");
        await host.App.WaitAsync(() => host.Document.Dialog != null);
        await host.LayoutAsync();

        await host.PressAsync(Key.Escape);
        await host.App.WaitAsync(() => host.Document.Dialog == null);
        await host.LayoutAsync();
        Assert.That(host.AreTilesFocused);
        await host.PressAsync(Key.Right);
        Assert.That(host.Document.ActiveNode, Is.EqualTo(host.Question(0, 0, 2)));

        // Space opens the preview as in the tree
        await host.PressAsync(Key.Space);
        await host.App.WaitAsync(() => host.Document.Dialog != null);
        await host.PressAsync(Key.Escape);
        await host.App.WaitAsync(() => host.Document.Dialog == null);

        await host.ClickAsync(host.Package.Rounds[0].Themes[0]);
        await host.PressAsync(Key.Space);
        Assert.That(host.Document.Dialog, Is.Null, "Only questions are shown");
    }

    [AvaloniaTest]
    public async Task Views_AreSwitched_WithoutLosingPlace()
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(4, 12, 5), edit: EditMode.FixedPanel);
        var question = host.Question(2, 6, 3);
        host.Document.Navigate.Execute(question);
        await host.App.WaitAsync(() => host.Document.ActiveNode == question);

        // The text being typed must not be lost
        await host.PressAsync(Key.Enter);
        await host.TypeAsync("Новый текст");
        await host.PressAsync(Key.Escape);
        await host.PressAsync(Key.Up); // The previous theme is selected and left again
        await host.PressAsync(Key.Down);
        await host.PressAsync(Key.Enter);
        await host.TypeAsync("Новый текст!");
        AppSettings.Default.View = ViewMode.TreeFull;
        await host.LayoutAsync();
        Assert.That(question.Model.GetText(), Is.EqualTo("Новый текст!"));
        Assert.That(host.Document.ActiveNode, Is.EqualTo(question));
        Assert.That(host.Package.Rounds.SelectMany(round => round.Themes).Where(theme => theme.IsExpanded), Is.EqualTo(new[] { question.OwnerTheme }), "Themes visited in tiles stay collapsed in the tree");

        AppSettings.Default.View = ViewMode.Flat;
        await host.LayoutAsync();
        Assert.That(host.Cell(question).Classes, Does.Contain("selected"));
        Assert.That(host.AreTilesFocused);
        Assert.That(Find<NodeEditPanel>(host.View).Node, Is.EqualTo(question));

        await host.PressAsync(Key.Back);
        Assert.That(host.Package.Rounds[2].Themes[6].Questions, Has.Count.EqualTo(4));
    }

    [AvaloniaTest]
    public async Task SelectedPicture_IsDeleted_InsteadOfQuestion()
    {
        using var host = await FlatHost.StartAsync(edit: EditMode.FixedPanel);
        var question = host.Question(0, 1, 2);
        await host.ClickAsync(question);
        var count = Content(question).Length;

        await host.ClickAsync(Find<ContentItemsView>(Find<NodeEditPanel>(host.View)).ItemViews[0]);
        host.Window.DeleteActive();
        await host.LayoutAsync();
        Assert.That(Content(question), Has.Length.EqualTo(count - 1));
        Assert.That(host.Package.Rounds[0].Themes[1].Questions, Does.Contain(question));

        // Escape returns to tiles, then the same key acts on the question
        await host.PressAsync(Key.Escape);
        await host.PressAsync(Key.Escape);
        Assert.That(host.AreTilesFocused);
        host.Window.DeleteActive();
        Assert.That(host.Package.Rounds[0].Themes[1].Questions, Does.Not.Contain(question));
    }
}
