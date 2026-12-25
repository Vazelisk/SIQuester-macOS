using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using NUnit.Framework;
using SIPackages.Core;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views.Editors;
using SIQuester.Model;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Places of content items in the tree and in the narrow panel of the tiles view.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class ContentLayoutTests
{
    /// <summary>
    /// Checks that frames have the same width, do not overlap and stay inside the view together with the button after them.
    /// </summary>
    /// <returns>Number of frames in every row.</returns>
    private static int[] CheckFrames(ContentItemsView view)
    {
        var bounds = view.ItemViews.Select(item => item.Bounds).ToArray();
        var rows = bounds.GroupBy(item => item.Top).Select(row => row.ToArray()).ToArray();
        var addButton = view.ItemsPanel.Footer!.Bounds;

        Assert.That(bounds.Select(item => item.Width).Distinct().Count(), Is.EqualTo(1), "Frames have the same width");
        Assert.That(bounds.Max(item => item.Right), Is.LessThanOrEqualTo(view.Bounds.Width));
        Assert.That(addButton.Right, Is.LessThanOrEqualTo(view.Bounds.Width));
        Assert.That(addButton.Center.Y, Is.InRange(rows[^1][0].Top, rows[^1][0].Bottom), "The button must not take a separate row");
        Assert.That(addButton.Left, Is.GreaterThanOrEqualTo(rows[^1][^1].Right));

        foreach (var row in rows)
        {
            Assert.That(row.Zip(row.Skip(1)).All(pair => pair.First.Right < pair.Second.Left), Is.True, "Frames do not overlap");
        }

        return [.. rows.Select(row => row.Length)];
    }

    [AvaloniaTest]
    public async Task Timeline_FillsRowsEvenly_InTree()
    {
        using var host = await TreeHost.StartAsync(EditorHost.CreateFrames(1), 1600, 760);
        var question = host.Package.Rounds[0].Themes[0].Questions[0];
        question.IsExpanded = true;
        host.Document.Navigate.Execute(question);
        await host.App.WaitAsync(() => host.TryGetView(question)?.FindDescendant<ContentItemsView>() != null);
        var view = host.Find<ContentItemsView>(question);
        await host.App.WaitAsync(() => view.ItemViews.All(item => item.Image?.Source != null));

        foreach (var (width, rows) in new[] { (1600, new[] { 6 }), (1400, [6]), (1280, [6]), (1100, [3, 3]), (900, [3, 3]), (760, [3, 3]) })
        {
            host.App.Window.Width = width;
            await host.LayoutAsync(100);
            await host.ScreenshotAsync($"timeline-{width}");

            Assert.That(CheckFrames(view), Is.EqualTo(rows), $"Window width: {width}");
            Assert.That(view.ItemViews[0].Bounds.Width, Is.InRange(110, 200), $"Window width: {width}");
            PageLayout.AssertNothingIsCut(view);
        }
    }

    [AvaloniaTest]
    public async Task Timeline_IsNotCut_InNarrowPanel()
    {
        using var host = await FlatHost.StartAsync(EditorHost.CreateFrames(1), edit: EditMode.FixedPanel, width: 1000, height: 800);
        await host.ClickAsync(host.Question(0, 0, 0));
        var view = host.View.FindDescendant<ContentItemsView>()!;
        await host.App.WaitAsync(() => view.ItemViews.All(item => item.Image?.Source != null));
        Assert.That(CheckFrames(view), Is.EqualTo(new[] { 3, 3 }));

        // The user makes the panel narrower
        var splitter = host.View.FindDescendant<GridSplitter>()!;
        var point = host.PointOf(splitter);
        host.Window.MouseDown(point, MouseButton.Left);
        host.Window.MouseMove(point + new Vector(100, 0), RawInputModifiers.LeftMouseButton);
        host.Window.MouseUp(point + new Vector(100, 0), MouseButton.Left);
        await host.LayoutAsync(100);

        var panel = host.View.FindDescendant<Views.Flat.NodeEditPanel>()!;
        Assert.That(panel.Bounds.Width, Is.EqualTo(300).Within(3));
        Assert.That(CheckFrames(view), Is.EqualTo(new[] { 3, 3 }));
        PageLayout.AssertNothingIsCut(view);
        await host.App.ScreenshotAsync("editors-narrow-panel");
    }

    /// <summary>
    /// The explanation of the type and the fields of the price take several lines, but captions stay near the first one.
    /// </summary>
    [AvaloniaTest]
    public async Task Captions_StayNearFirstLine()
    {
        using var host = await EditorHost.StartAsync(TestPackages.CreateSimple());
        host.Question.TypeName = QuestionTypes.Secret;
        var view = await host.ShowAsync(new QuestionParametersView { Width = 500, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left }, host.Question);
        await host.SelectAsync(((NumberSetEditor)view.Rows.Single(row => row.Key == QuestionParameterNames.Price).Editor).Mode, "Выбор с шагом");
        await host.ScreenshotAsync("editors-first-line");

        var price = view.Rows.Single(row => row.Key == QuestionParameterNames.Price);
        Assert.That(price.Editor.Bounds.Height, Is.GreaterThan(45), "The fields must be wrapped in this test");
        Assert.That(EditorHost.GetCenter(price.FindDescendant<TextBlock>()!).Y, Is.EqualTo(EditorHost.GetCenter(((NumberSetEditor)price.Editor).Mode).Y).Within(2));

        var type = view.TypeEditor!;
        Assert.That(type.Bounds.Height, Is.GreaterThan(45), "The explanation must be under the list in this test");
        Assert.That(EditorHost.GetCenter(view.AddButton!).Y, Is.EqualTo(EditorHost.GetCenter(type.Picker).Y).Within(2));
        Assert.That(EditorHost.GetCenter(type.GetVisualParent()!.FindDescendant<TextBlock>()!).Y, Is.EqualTo(EditorHost.GetCenter(type.Picker).Y).Within(2));
    }

    [AvaloniaTest]
    public async Task MissingFile_AndLinks_AreExplained_InSmallTiles()
    {
        using var host = await EditorHost.StartAsync(EditorHost.CreateFrames());
        host.Body[1].Model.Value = "потерянный кадр с длинным именем.jpg";
        host.Body[2].Model.IsRef = false;
        host.Body[2].Model.Value = "http://127.0.0.1:9/кадр.jpg";

        foreach (var (width, size) in new[] { (256, 120), (376, 120), (1000, 200) })
        {
            host.Clear();
            var view = await host.ShowAsync(new ContentItemsView { Width = width, ImageSize = size, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left }, host.Body);
            CheckFrames(view);
            PageLayout.AssertNothingIsCut(view);

            // There is no place for the button in the smallest tiles, a double click does the same
            var missing = view.ItemViews[1];
            var button = missing.FindDescendant<Button>(item => item.FindDescendant<TextBlock>()?.Text == "Заменить…")!;
            Assert.That(missing.Tile!.Message, Is.EqualTo("Файл не найден"));
            Assert.That(button.Bounds.Height, width > 300 ? Is.GreaterThan(0) : Is.Zero);

            // The missing file is described once: by the tile itself
            Assert.That(missing.GetVisualDescendants().OfType<Controls.Icon>().Count(icon => icon.Data == EditorUi.GetGeometry("app_warning")), Is.LessThanOrEqualTo(1));

            Assert.That(view.ItemViews[2].Tile!.Message, Is.EqualTo("Загрузка…").Or.EqualTo("Не удалось загрузить"));
            Assert.That(view.ItemViews[2].FindDescendant<TextBlock>(text => text.Text == "http://127.0.0.1:9/кадр.jpg")!.Bounds.Height, Is.GreaterThan(0));
            await host.WaitAsync(() => view.ItemViews[0].Image?.Source != null);
            await host.ScreenshotThemesAsync($"editors-problems-{width}");
        }
    }

    [AvaloniaTest]
    public async Task SinglePicture_KeepsItsPlace_WhenItIsShownAgain()
    {
        using var host = await EditorHost.StartAsync(EditorHost.CreateFrames(1, 1));
        var view = await host.ShowAsync(new ContentItemsView(), host.Body);
        await host.WaitAsync(() => view.ItemViews[0].Image?.Source != null);
        await host.LayoutAsync();
        var size = view.ItemViews[0].Tile!.Bounds.Size;
        Assert.That(size, Is.EqualTo(new Size(356, 200)), "A single picture is bigger than a frame");

        // The document must not jump when it is scrolled back
        host.Remove(view);
        view = await host.ShowAsync(new ContentItemsView(), host.Body, host.Question);
        Dispatcher.UIThread.RunJobs();
        Assert.That(view.ItemViews[0].Tile!.Bounds.Size, Is.EqualTo(size));

        // Small and vertical pictures are not stretched
        ContentOperations.AddFiles(host.Body, 1, [TestPictures.Create(Path.Combine(TestEnvironment.CreateFolder(), "small.png"), 40, 60)]);
        ContentOperations.Remove(host.Body, [host.Body[0]]);
        await host.WaitAsync(() => view.ItemViews is [{ Image.Source: not null } item] && item.Item == host.Body[0]);
        await host.LayoutAsync();
        Assert.That(view.ItemViews[0].Tile!.Bounds.Size, Is.EqualTo(new Size(40, 60)));
    }

    [AvaloniaTest]
    public async Task LongTexts_AreWrapped_AndLeavePlaceForButton()
    {
        using var host = await EditorHost.StartAsync(TestPackages.CreateSimple());
        host.Body[0].Model.Value = string.Join(' ', Enumerable.Repeat("Длинный текст вопроса", 30));
        var view = await host.ShowAsync(new ContentItemsView(), host.Body);

        var (text, button) = (view.ItemViews[0].Bounds, view.ItemsPanel.Footer!.Bounds);
        Assert.That(text.Height, Is.GreaterThan(60));
        Assert.That(button.Left, Is.GreaterThan(text.Right));
        Assert.That(button.Right, Is.LessThanOrEqualTo(view.Bounds.Width));

        host.Body[0].Model.Value = "Да";
        await host.LayoutAsync();
        Assert.That(view.ItemViews[0].Bounds.Width, Is.EqualTo(280), "A short text is easy to notice and to click");
    }
}
