using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Threading;
using NUnit.Framework;
using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views;
using SIQuester.Mac.Views.Editors;
using SIQuester.Model;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Everyday work of the user in the whole application: only the mouse, the keyboard and files dropped from Finder.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class EditorScenarioTests
{
    private static readonly string[] Frames = ["Маска_10.jpg", "Маска_2.jpg", "Маска_1.jpg", "Маска_3.jpg", "Маска_9.jpg", "Маска_4.jpg"];

    private static readonly string[] SortedFrames = ["Маска_1.jpg", "Маска_2.jpg", "Маска_3.jpg", "Маска_4.jpg", "Маска_9.jpg", "Маска_10.jpg"];

    /// <summary>
    /// Drops files on the point of the window.
    /// </summary>
    private static async Task DropFilesAsync(MainWindow window, Point point, params string[] names)
    {
        var data = new DataTransfer();

        foreach (var path in EditorHost.CreatePictures(names))
        {
            var item = new DataTransferItem();
            item.Set(DataFormat.File, (await window.StorageProvider.TryGetFileFromPathAsync(new Uri(path)))!);
            data.Add(item);
        }

        window.DragDrop(point, RawDragEventType.DragEnter, data, DragDropEffects.Copy);
        window.DragDrop(point, RawDragEventType.DragOver, data, DragDropEffects.Copy);
        window.DragDrop(point, RawDragEventType.Drop, data, DragDropEffects.Copy);
        Dispatcher.UIThread.RunJobs();
    }

    private static void Drag(MainWindow window, Point from, Point to)
    {
        window.MouseMove(from);
        window.MouseDown(from, MouseButton.Left);
        window.MouseMove(from + new Vector(6, 0), RawInputModifiers.LeftMouseButton);
        window.MouseMove(to, RawInputModifiers.LeftMouseButton);
        window.MouseUp(to, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaTest]
    public async Task Question_IsCreated_InTree()
    {
        using var host = await TreeHost.StartAsync(EditorHost.CreateFrames(), 1280, 800);
        var (window, theme) = (host.App.Window, host.Package.Rounds[0].Themes[0]);
        await host.SelectAsync(theme);
        var before = host.GetXml();

        // A new question is ready for typing at once
        await host.PressAsync(Key.Enter, RawInputModifiers.Control);
        await host.App.WaitAsync(() => theme.Questions.Count == 3 && host.TryGetView(theme.Questions[2])?.FindDescendant<ContentItemsView>()?.ItemViews is [{ TextBox.IsFocused: true }]);
        var question = theme.Questions[2];
        var (content, view) = (EditorHost.GetBody(question), host.Find<ContentItemsView>(question));

        await DropFilesAsync(window, EditorHost.GetCenter(view.ItemViews[0]), Frames);
        await host.App.WaitAsync(() => content.Count == 6 && view.ItemViews.All(item => item.Image?.Source != null));
        Assert.That(EditorHost.GetValues(content), Is.EqualTo(SortedFrames));

        // Added pictures are selected: the duration is typed for all of them
        await host.PressAsync(Key.D5);
        await host.PressAsync(Key.Enter);
        Assert.That(content.Select(item => item.Model.Duration.TotalSeconds), Is.All.EqualTo(5));

        await host.PressAsync(Key.Tab);
        host.Type("Маска");
        await host.PressAsync(Key.Enter);
        host.Type("The Mask");
        await host.App.ScreenshotAsync("editors-scenario-tree");

        // The last frame is too easy for the beginning
        Drag(window, EditorHost.GetCenter(view.ItemViews[0]), EditorHost.GetPoint(view.ItemViews[5], view.ItemViews[5].Bounds.Width - 4, 20));
        await host.LayoutAsync();
        Assert.That(EditorHost.GetValues(content), Is.EqualTo(SortedFrames.Skip(1).Append(SortedFrames[0])));
        Assert.That(question.Right, Is.EqualTo(new[] { "Маска", "The Mask" }));

        // The moved frame stays selected, so its place can be corrected from the keyboard
        await host.PressAsync(Key.Left, RawInputModifiers.Alt);
        Assert.That(EditorHost.GetValues(content)[4], Is.EqualTo("Маска_1.jpg"));

        // Shortcuts of the system menu do not work in tests
        await host.Document.Save.ExecuteAsync(null);
        Assert.That(host.Document.Changed, Is.False);

        using (var saved = SIDocument.Load(new MemoryStream(File.ReadAllBytes(host.Document.Path))))
        {
            var items = saved.Package.Rounds[0].Themes[0].Questions[2].Parameters[QuestionParameterNames.Question].ContentValue!;
            Assert.That(items.Select(item => item.Value), Is.EqualTo(new[] { "Маска_2.jpg", "Маска_3.jpg", "Маска_4.jpg", "Маска_9.jpg", "Маска_1.jpg", "Маска_10.jpg" }));
            Assert.That(items.Select(item => (item.Type, item.IsRef, item.Duration.TotalSeconds)), Is.All.EqualTo((ContentTypes.Image, true, 5.0)));
            Assert.That(saved.Images, Has.Count.EqualTo(18));
        }

        // The keyboard still works in the same place after saving
        await host.PressAsync(Key.Back);
        Assert.That(content, Has.Count.EqualTo(5));

        while (host.Document.OperationsManager.Undo.CanExecute(null))
        {
            host.Undo();
        }

        // Files added before saving leave the package together with their question
        await host.Document.Save.ExecuteAsync(null);
        Assert.That(host.GetXml(), Is.EqualTo(before));
        Assert.That(host.App.Messages, Is.Empty);
    }

    [AvaloniaTest]
    public async Task Question_IsFilled_InTilesPanel()
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(), edit: EditMode.FixedPanel, width: 1100, height: 700);
        var question = host.Question(0, 0, 0);
        var before = host.GetXml();
        await host.ClickAsync(question);
        await host.App.WaitAsync(() => host.View.FindDescendant<ContentItemsView>(view => view.IsEffectivelyVisible) != null);
        var view = host.View.FindDescendant<ContentItemsView>(view => view.IsEffectivelyVisible)!;

        await DropFilesAsync(host.Window, EditorHost.GetCenter(view.ItemViews[0]), Frames);
        await host.App.WaitAsync(() => view.ItemViews.Count == 7 && view.ItemViews.Skip(1).All(item => item.Image?.Source != null));
        Assert.That(EditorHost.GetValues(EditorHost.GetBody(question)).Skip(1), Is.EqualTo(SortedFrames));
        await host.PressAsync(Key.D5);
        await host.PressAsync(Key.Enter);
        await host.App.ScreenshotAsync("editors-scenario-tiles");

        // The text is not necessary any more
        await host.PressAsync(Key.Home);
        await host.PressAsync(Key.Back);
        Assert.That(EditorHost.GetBody(question).Select(item => item.Model.Duration.TotalSeconds), Is.EqualTo(Enumerable.Repeat(5.0, 6)));

        // Another question gets a copy of the first two frames
        await host.PressAsync(Key.Home);
        await host.PressAsync(Key.Right, RawInputModifiers.Shift);
        await host.PressAsync(Key.C, RawInputModifiers.Control);
        var other = host.Question(0, 0, 1);
        await host.ClickAsync(other);
        view = host.View.FindDescendant<ContentItemsView>(view => view.IsEffectivelyVisible && view.Items == EditorHost.GetBody(other))!;
        EditorHost.Click(view.ItemViews[0].TextBox!);
        await host.PressAsync(Key.Escape);
        await host.PressAsync(Key.V, RawInputModifiers.Control);
        await host.App.WaitAsync(() => EditorHost.GetBody(other).Count == 3);
        Assert.That(EditorHost.GetValues(EditorHost.GetBody(other)).Skip(1), Is.EqualTo(SortedFrames.Take(2)));

        while (host.Document.OperationsManager.Undo.CanExecute(null))
        {
            host.Undo();
        }

        Assert.That(host.GetXml(), Is.EqualTo(before));
        Assert.That(host.App.Messages, Is.Empty);
    }
}
