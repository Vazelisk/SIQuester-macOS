using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using NUnit.Framework;
using SIPackages.Core;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views.Editors;
using SIQuester.Model;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Content list: dragging of items, files from Finder and files of the package.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class ContentDragTests
{
    private static async Task<(EditorHost host, ContentItemsView view)> StartAsync()
    {
        var host = await EditorHost.StartAsync(EditorHost.CreateFrames());
        return (host, await host.ShowAsync(new ContentItemsView(), host.Body));
    }

    [AvaloniaTest]
    public async Task Items_AreReordered_AsSingleStep()
    {
        var (host, view) = await StartAsync();
        using var _ = host;
        var before = host.GetXml();

        EditorHost.Click(view.ItemViews[0]);
        EditorHost.Click(view.ItemViews[1], RawInputModifiers.Shift);
        host.Drag(EditorHost.GetCenter(view.ItemViews[1].Image!), EditorHost.GetPoint(view.ItemViews[3], view.ItemViews[3].Bounds.Width - 10, 40));
        await host.LayoutAsync();

        Assert.That(EditorHost.GetValues(host.Body), Is.EqualTo(new[] { "film01_3.jpg", "film01_4.jpg", "film01_1.jpg", "film01_2.jpg", "film01_5.jpg", "film01_6.jpg" }));
        Assert.That(view.Selection.Items.Select(host.Body.IndexOf), Is.EqualTo(new[] { 2, 3 }));
        Assert.That(host.Document.Images.Files, Has.Count.EqualTo(12));

        host.Undo();
        Assert.That(host.GetXml(), Is.EqualTo(before));
        Assert.That(host.Document.OperationsManager.Undo.CanExecute(null), Is.False, "Dragging is a single undo step");

        host.Redo();
        Assert.That(EditorHost.GetValues(host.Body)[0], Is.EqualTo("film01_3.jpg"));
    }

    [AvaloniaTest]
    public async Task Item_DroppedOnItsPlace_ChangesNothing()
    {
        var (host, view) = await StartAsync();
        using var _ = host;

        host.Drag(EditorHost.GetCenter(view.ItemViews[1].Image!), EditorHost.GetPoint(view.ItemViews[2], 20, 40));
        await host.LayoutAsync();

        Assert.That(EditorHost.GetValues(host.Body)[..3], Is.EqualTo(new[] { "film01_1.jpg", "film01_2.jpg", "film01_3.jpg" }));
        Assert.That(host.Document.Changed, Is.False);
    }

    [AvaloniaTest]
    public async Task Items_AreMovedAndCopied_ToAnotherQuestion()
    {
        var (host, view) = await StartAsync();
        using var _ = host;
        var second = EditorHost.GetBody(host.GetQuestion(1));
        var other = await host.ShowAsync(new ContentItemsView(), second, host.GetQuestion(1));
        await host.LayoutAsync();

        host.Drag(EditorHost.GetCenter(view.ItemViews[5].Image!), EditorHost.GetPoint(other.ItemViews[0], 20, 40));
        await host.LayoutAsync();

        Assert.That(host.Body, Has.Count.EqualTo(5));
        Assert.That(second, Has.Count.EqualTo(7));
        Assert.That(second[0].Model.Value, Is.EqualTo("film01_6.jpg"));
        Assert.That(host.Document.Images.Files, Has.Count.EqualTo(12), "The file is still used");
        Assert.That(host.Document.ActiveNode, Is.EqualTo(host.GetQuestion(1)), "The question with the dropped picture becomes active");

        // Option (Alt) makes a copy
        host.Drag(EditorHost.GetCenter(view.ItemViews[0].Image!), EditorHost.GetPoint(other.ItemViews[1], 20, 40), RawInputModifiers.Alt);
        await host.LayoutAsync();
        Assert.That(host.Body, Has.Count.EqualTo(5));
        Assert.That(EditorHost.GetValues(second)[..3], Is.EqualTo(new[] { "film01_6.jpg", "film01_1.jpg", "film02_1.jpg" }));

        host.Undo();
        host.Undo();
        Assert.That(host.Body, Has.Count.EqualTo(6));
        Assert.That(second, Has.Count.EqualTo(6));
        Assert.That(host.Document.OperationsManager.Undo.CanExecute(null), Is.False);
    }

    [AvaloniaTest]
    public async Task DropPlace_IsMarked()
    {
        var (host, view) = await StartAsync();
        using var _ = host;

        var from = EditorHost.GetCenter(view.ItemViews[0].Image!);
        host.Window.MouseMove(from);
        host.Window.MouseDown(from, MouseButton.Left);
        host.Window.MouseMove(from + new Vector(10, 0));
        host.Window.MouseMove(EditorHost.GetPoint(view.ItemViews[3], 20, 50));
        await host.ScreenshotAsync("editors-drag");
        Assert.That(ItemDrag.IsActive, Is.True);

        host.Press(Key.Escape);
        Assert.That(ItemDrag.IsActive, Is.False);
        host.Window.MouseUp(from, MouseButton.Left);
        Assert.That(host.Document.Changed, Is.False);
    }

    /// <summary>
    /// Creates data of files dragged from Finder.
    /// </summary>
    private static async Task<IDataTransfer> CreateFilesAsync(EditorHost host, params string[] paths)
    {
        var data = new DataTransfer();

        foreach (var path in paths)
        {
            IStorageItem? file = Directory.Exists(path)
                ? await host.Window.StorageProvider.TryGetFolderFromPathAsync(path)
                : await host.Window.StorageProvider.TryGetFileFromPathAsync(path);

            var item = new DataTransferItem();
            item.Set(DataFormat.File, file!);
            data.Add(item);
        }

        return data;
    }

    private static void Drop(EditorHost host, Point point, IDataTransfer data)
    {
        host.Window.DragDrop(point, RawDragEventType.DragEnter, data, DragDropEffects.Copy);
        host.Window.DragDrop(point, RawDragEventType.DragOver, data, DragDropEffects.Copy);
        host.Window.DragDrop(point, RawDragEventType.Drop, data, DragDropEffects.Copy);
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaTest]
    public async Task Files_AreInserted_InNaturalOrder_AsSingleStep()
    {
        var (host, view) = await StartAsync();
        using var _ = host;
        var before = host.GetXml();
        var files = EditorHost.CreatePictures("shot_10.jpg", "shot_2.jpg", "shot_1.jpg", "shot_20.jpg", "Shot_3.jpg", "shot_11.jpg");

        Drop(host, EditorHost.GetPoint(view.ItemViews[1], 20, 40), await CreateFilesAsync(host, files));
        await host.LayoutAsync(200);
        await host.ScreenshotAsync("editors-dropped-files");

        Assert.That(
            EditorHost.GetValues(host.Body),
            Is.EqualTo(new[] { "film01_1.jpg", "shot_1.jpg", "shot_2.jpg", "Shot_3.jpg", "shot_10.jpg", "shot_11.jpg", "shot_20.jpg", "film01_2.jpg", "film01_3.jpg", "film01_4.jpg", "film01_5.jpg", "film01_6.jpg" }));

        Assert.That(host.Body.Select(item => item.Model.Duration), Is.All.EqualTo(TimeSpan.FromSeconds(5)), "New frames are shown for the same time as their neighbours");
        Assert.That(host.Document.Images.Files, Has.Count.EqualTo(18));
        Assert.That(view.Selection.Items, Has.Count.EqualTo(6), "Added pictures are selected");

        host.Undo();
        Assert.That(host.GetXml(), Is.EqualTo(before));
        Assert.That(host.Document.Images.Files, Has.Count.EqualTo(12));
        Assert.That(host.Document.OperationsManager.Undo.CanExecute(null), Is.False, "All files are added by a single step");

        host.Redo();
        Assert.That(host.Body, Has.Count.EqualTo(12));
        Assert.That(host.Document.Images.Files, Has.Count.EqualTo(18));
    }

    [AvaloniaTest]
    public async Task Files_ReplaceEmptyText()
    {
        using var host = await EditorHost.StartAsync(TestPackages.CreateSimple());
        host.Body[0].Model.Value = "";
        var view = await host.ShowAsync(new ContentItemsView(), host.Body);

        // A folder with pictures can be dropped too
        var files = EditorHost.CreatePictures("b.jpg", "a.jpg");
        Drop(host, EditorHost.GetCenter(view), await CreateFilesAsync(host, Path.GetDirectoryName(files[0])!));
        await host.LayoutAsync();

        Assert.That(EditorHost.GetValues(host.Body), Is.EqualTo(new[] { "a.jpg", "b.jpg" }));
        Assert.That(host.Body.Select(item => item.Model.Type), Is.All.EqualTo(ContentTypes.Image));
        Assert.That(host.Body.Select(item => item.Model.IsRef), Is.All.True);

        host.Undo();
        Assert.That(EditorHost.GetValues(host.Body), Is.EqualTo(new[] { "" }));
    }

    /// <summary>
    /// Browsers and Photos can provide the picture itself instead of its file.
    /// </summary>
    [AvaloniaTest]
    public async Task PictureWithoutFile_IsAdded()
    {
        var (host, view) = await StartAsync();
        using var _ = host;
        var before = host.GetXml();
        AppSettings.Default.SetRightAnswerFromFileName = true;

        using var picture = new Bitmap(EditorHost.CreatePictures("picture.jpg")[0]);
        var item = new DataTransferItem();
        item.SetBitmap(picture);
        var data = new DataTransfer();
        data.Add(item);

        Drop(host, EditorHost.GetPoint(view.ItemViews[0], view.ItemViews[0].Bounds.Width - 5, 40), data);
        await host.WaitAsync(() => view.ItemViews.Count == 7 && view.ItemViews[1].Image?.Source != null);
        Assert.That(host.Body[1].Model.Type, Is.EqualTo(ContentTypes.Image));
        Assert.That(host.Body[1].Model.Value, Does.EndWith(".png"));
        Assert.That(host.Question.Right, Is.EqualTo(new[] { "Фильм 1", "Film 1" }), "A generated name is not an answer");

        host.Undo();
        Assert.That(host.GetXml(), Is.EqualTo(before));
        Assert.That(host.Document.OperationsManager.Undo.CanExecute(null), Is.False);
    }

    [AvaloniaTest]
    public async Task UnsupportedFiles_AreReported_AndPackagesAreIgnored()
    {
        var (host, view) = await StartAsync();
        using var _ = host;
        var folder = TestEnvironment.CreateFolder();
        var document = Path.Combine(folder, "scan.pdf");
        File.WriteAllText(document, "test");
        var picture = EditorHost.CreatePictures("new.jpg")[0];
        var sound = Path.Combine(folder, "Песня.MP3");
        File.WriteAllBytes(sound, [1, 2, 3]);

        Drop(host, EditorHost.GetPoint(view.ItemViews[5], 150, 40), await CreateFilesAsync(host, document, picture, sound));
        await host.LayoutAsync();
        Assert.That(EditorHost.GetValues(host.Body)[6..], Is.EqualTo(new[] { "new.jpg", "Песня.MP3" }));
        Assert.That(host.Body[7].Model.Placement, Is.EqualTo(ContentPlacements.Background));
        Assert.That(host.Body[7].Model.Duration, Is.EqualTo(TimeSpan.Zero));
        Assert.That(host.App.Messages, Has.Count.EqualTo(1));
        Assert.That(host.App.Messages[0], Does.Contain("scan.pdf"));

        // Nothing can be added from this list, so the window decides what to do with it
        var handled = new List<bool>();
        host.Window.AddHandler(DragDrop.DragOverEvent, (_, e) => handled.Add(e.Handled), Avalonia.Interactivity.RoutingStrategies.Bubble, true);

        foreach (var path in new[] { document, TestPackages.CreateSimple(), picture })
        {
            var data = await CreateFilesAsync(host, path);
            host.Window.DragDrop(EditorHost.GetCenter(view.ItemViews[0]), RawDragEventType.DragEnter, data, DragDropEffects.Copy);
            host.Window.DragDrop(EditorHost.GetCenter(view.ItemViews[0]), RawDragEventType.DragOver, data, DragDropEffects.Copy);
        }

        Assert.That(handled, Is.EqualTo(new[] { false, false, true }));
    }

    [AvaloniaTest]
    public async Task SameFile_IsNotAddedTwice()
    {
        var (host, view) = await StartAsync();
        using var _ = host;
        var picture = EditorHost.CreatePictures("poster.jpg")[0];

        ContentOperations.AddFiles(host.Body, 6, [picture]);
        await host.WaitAsync(() => host.Document.Images.Files.All(file => file.MediaSource != null));
        ContentOperations.AddFiles(host.Body, 7, [picture]);
        Assert.That(EditorHost.GetValues(host.Body)[6..], Is.EqualTo(new[] { "poster.jpg", "poster.jpg" }));
        Assert.That(host.Document.Images.Files, Has.Count.EqualTo(13));

        // Another picture with the same name gets another name
        File.WriteAllBytes(picture, EditorHost.CreatePicture(9));
        ContentOperations.AddFiles(host.Body, 8, [picture]);
        Assert.That(host.Document.Images.Files, Has.Count.EqualTo(14));
        Assert.That(host.Body[8].Model.Value, Is.Not.EqualTo("poster.jpg"));
    }

    [AvaloniaTest]
    public async Task PackageFile_IsDropped_FromSidePanel()
    {
        var (host, view) = await StartAsync();
        using var _ = host;

        // The side panel is developed separately, so a simple source is used
        var file = host.Document.Images.Files.First(item => item.Name == "film02_1.jpg");
        var source = new Avalonia.Controls.Border { Width = 100, Height = 40, Background = Avalonia.Media.Brushes.Gray };
        source.PointerPressed += (_, e) => ItemDrag.Prepare(source, file, file.Name, e);
        await host.ShowAsync(source, new object());

        host.Drag(EditorHost.GetCenter(source), EditorHost.GetPoint(view.ItemViews[2], 20, 40));
        await host.LayoutAsync();

        Assert.That(EditorHost.GetValues(host.Body)[1..4], Is.EqualTo(new[] { "film01_2.jpg", "film02_1.jpg", "film01_3.jpg" }));
        Assert.That(host.Document.Images.Files, Has.Count.EqualTo(12));

        host.Undo();
        Assert.That(host.Body, Has.Count.EqualTo(6));
        Assert.That(host.Document.OperationsManager.Undo.CanExecute(null), Is.False);
    }

    [AvaloniaTest]
    public async Task Items_AreMoved_ToAnotherPackage_WithFiles()
    {
        var (host, view) = await StartAsync();
        using var _ = host;
        var source = host.Document;

        host.App.Main.Open.Execute(EditorHost.CreateFrames(1, 2));
        await host.WaitAsync(() => host.App.Main.ActiveDocument != null && host.App.Main.ActiveDocument != source);
        var target = host.App.Document;
        var targetBody = EditorHost.GetBody(target.Package.Rounds[0].Themes[0].Questions[0]);

        // Both packages contain different files with the same names
        File.WriteAllBytes(source.Images.Files[3].MediaSource!.Uri, EditorHost.CreatePicture(50));
        var added = ContentOperations.Transfer([host.Body[0], host.Body[3]], targetBody, 1, false);

        Assert.That(added, Has.Count.EqualTo(2));
        Assert.That(targetBody, Has.Count.EqualTo(4));
        Assert.That(EditorHost.GetValues(targetBody)[0], Is.EqualTo("film01_1.jpg"));
        Assert.That(EditorHost.GetValues(targetBody)[1], Is.EqualTo("film01_1.jpg"), "The same file is shared");
        Assert.That(EditorHost.GetValues(targetBody)[2], Is.EqualTo("film01_4.jpg"));
        Assert.That(target.Images.Files.Select(file => file.Name), Does.Contain("film01_4.jpg"));
        Assert.That(host.Body, Has.Count.EqualTo(4));
        Assert.That(source.Images.Files, Has.Count.EqualTo(10));

        target.OperationsManager.Undo.Execute(null);
        source.OperationsManager.Undo.Execute(null);
        Assert.That(targetBody, Has.Count.EqualTo(2));
        Assert.That(target.Images.Files, Has.Count.EqualTo(2));
        Assert.That(host.Body, Has.Count.EqualTo(6));
        Assert.That(source.Images.Files, Has.Count.EqualTo(12));
    }
}
