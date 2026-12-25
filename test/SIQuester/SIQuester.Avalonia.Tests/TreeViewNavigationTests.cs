using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using NUnit.Framework;
using SIQuester.Mac.Controls;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views;
using SIQuester.Mac.Views.Flat;
using SIQuester.Mac.Views.Sidebar;
using SIQuester.Mac.Views.Tree;
using SIQuester.Model;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Tests;

/// <summary>
/// The tree shows nodes selected in other parts of the page: search, side panel, breadcrumbs, tiles.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class TreeViewNavigationTests
{
    private static DocumentToolbar GetToolbar(TreeHost host) => host.App.Window.FindDescendant<DocumentToolbar>(bar => bar.IsEffectivelyVisible)!;

    private static async Task WaitForNodeAsync(TreeHost host, IItemViewModel node)
    {
        await host.App.WaitAsync(() => host.Document.ActiveNode == node);
        await host.LayoutAsync();
    }

    /// <summary>
    /// Checks that the whole row is visible and marked.
    /// </summary>
    private static void AssertShown(TreeHost host, IItemViewModel node)
    {
        var view = host.GetView(node);
        Assert.That(view.IsActive, Is.True);
        Assert.That(view.Bounds.Top, Is.GreaterThanOrEqualTo(0));
        Assert.That(view.Bounds.Bottom, Is.LessThanOrEqualTo(host.Panel.Bounds.Height));
    }

    /// <summary>
    /// The next questions must be visible too, otherwise the user has to scroll the tree after every transition.
    /// </summary>
    [AvaloniaTest]
    public async Task ShownNode_IsNotAtEdge_WhenTreeIsFocused()
    {
        using var host = await TreeHost.StartAsync(TestPackages.CreateSimple(rounds: 3, themes: 6, questions: 6), 1000, 560);
        await host.ClickAsync(host.GetView(host.Package.Rounds[0]));

        foreach (var node in new[] { host.Package.Rounds[2].Themes[1].Questions[2], host.Package.Rounds[0].Themes[4].Questions[3] })
        {
            host.Document.Navigate.Execute(node);
            await WaitForNodeAsync(host, node);
            AssertShown(host, node);

            var view = host.GetView(node);
            Assert.That(view.IsKeyboardFocusWithin, "Arrows must continue from this row");
            Assert.That(view.Bounds.Top, Is.GreaterThan(view.Bounds.Height), "Previous rows are visible");
            Assert.That(host.Panel.Bounds.Height - view.Bounds.Bottom, Is.GreaterThan(view.Bounds.Height), "Next rows are visible");
        }
    }

    [AvaloniaTest]
    public async Task Search_ShowsFoundNodes_AndKeepsFocus()
    {
        using var host = await TreeHost.StartAsync(TestPackages.CreateSimple(rounds: 3, themes: 6, questions: 6), 1000, 560);
        var box = GetToolbar(host).searchBox;
        var package = host.Package;

        await host.ClickAsync(box);
        host.Type("Вопрос 3-5-2");
        await host.PressAsync(Key.Enter);
        await WaitForNodeAsync(host, package.Rounds[2].Themes[4].Questions[1]);
        AssertShown(host, package.Rounds[2].Themes[4].Questions[1]);
        Assert.That(host.Focused, Is.EqualTo(box), "The user can continue typing");

        // The next results: down the package and back to its beginning
        box.SelectAll();
        host.Type("-5-3");
        await host.PressAsync(Key.Enter);

        foreach (var round in new[] { 0, 1, 2, 0 })
        {
            var question = package.Rounds[round].Themes[4].Questions[2];
            await WaitForNodeAsync(host, question);
            AssertShown(host, question);
            Assert.That(host.Focused, Is.EqualTo(box));
            await host.PressAsync(Key.Enter);
        }

        // After the search the keyboard works in the tree
        var found = package.Rounds[1].Themes[4].Questions[2];
        await WaitForNodeAsync(host, found);
        await host.PressAsync(Key.Escape);
        Assert.That(host.Document.ActiveNode, Is.EqualTo(found));
        Assert.That(host.Focused, Is.EqualTo(host.GetView(found)));
    }

    [AvaloniaTest]
    public async Task FoundQuestion_DoesNotMove_WhilePicturesAreLoaded()
    {
        using var host = await TreeHost.StartAsync(FramePackages.Create(themes: 6, questions: 3, frames: 6), 1000, 640);
        NodeCommands.SetExpanded(host.Package, true, true);
        await host.LayoutAsync();
        await host.ClickAsync(GetToolbar(host).searchBox);

        // From the end to the beginning: heights of the rows above are not known yet
        foreach (var (theme, question) in new[] { (5, 1), (3, 2), (1, 1), (4, 0) })
        {
            var node = host.Package.Rounds[0].Themes[theme].Questions[question];
            GetToolbar(host).searchBox.SelectAll();
            host.Type(node.Right[0]);
            await host.PressAsync(Key.Enter);
            await host.App.WaitAsync(() => host.TryGetView(node)?.IsActive == true && host.GetView(node).IsVisible);
            await host.LayoutAsync(1);

            var tops = new HashSet<double> { host.GetView(node).Bounds.Top };

            await host.App.WaitAsync(() =>
            {
                AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                tops.Add(host.GetView(node).Bounds.Top);
                return host.GetView(node).GetVisualDescendants().OfType<MediaImage>().Count(image => image.Source != null) == 6;
            });

            await host.LayoutAsync();
            tops.Add(host.GetView(node).Bounds.Top);
            Assert.That(tops, Has.Count.EqualTo(1), $"{node.Right[0]}: {string.Join(", ", tops)}");
        }
    }

    [AvaloniaTest]
    public async Task SidePanel_ShowsPlaceOfFile()
    {
        using var host = await TreeHost.StartAsync(FramePackages.Create(themes: 10, questions: 4, frames: 4), 1100, 640);
        await host.SelectAsync(host.Package.Rounds[0].Themes[0]);
        host.Document.SideIndex = 2;
        host.Document.IsSideOpened = true;
        await host.LayoutAsync();
        var list = host.App.Window.FindDescendant<MediaStorageView>()!.list;

        async Task clickUsageAsync(string name)
        {
            var item = list.Items.OfType<MediaFileItem>().First(file => file.Name == name);
            list.ScrollIntoView(item);
            await host.LayoutAsync();
            await host.ClickAsync(list.ContainerFromItem(item)!.FindDescendant<Button>(button => button.Classes.Contains("usage"))!);
        }

        foreach (var (theme, question, frame) in new[] { (8, 2, 3), (2, 0, 0) })
        {
            var node = host.Package.Rounds[0].Themes[theme].Questions[question];
            await clickUsageAsync($"{theme + 1}-{question + 1}_{frame + 1}.jpg");
            await WaitForNodeAsync(host, node);

            AssertShown(host, node);
            Assert.That(host.GetView(node).IsKeyboardFocusWithin, Is.False, "The user goes on working with files");

            // Commands of the toolbar act on this picture, so it must be visible which one it is
            var frames = host.GetView(node).GetVisualDescendants().OfType<SummaryFrame>().ToArray();
            Assert.That(frames.Select(picture => picture.Classes.Contains("current")), Is.EqualTo(Enumerable.Range(0, 4).Select(index => index == frame)));
        }

        await host.ScreenshotAsync("side-panel");
    }

    [AvaloniaTest]
    public async Task RepeatedNavigation_ReturnsToActiveNode()
    {
        using var host = await TreeHost.StartAsync(TestPackages.CreateSimple(rounds: 3, themes: 10, questions: 2), 1000, 560);
        var theme = host.Package.Rounds[0].Themes[1];
        await host.SelectAsync(theme);

        // The user has scrolled away and clicks the last title in the path
        host.Panel.Offset = new Vector(0, 600);
        await host.LayoutAsync();
        Assert.That(host.GetView(theme).Bounds.Bottom, Is.LessThan(0));

        var breadcrumbs = host.App.Window.FindDescendant<DocumentBreadcrumbs>(view => view.IsEffectivelyVisible)!;
        await host.ClickAsync(breadcrumbs.GetVisualDescendants().OfType<Button>().Last(button => button.IsEffectivelyVisible));
        AssertShown(host, theme);
    }

    [AvaloniaTest]
    public async Task NodeSelectedInTiles_IsShownInTree()
    {
        using var host = await TreeHost.StartAsync(TestPackages.CreateSimple(rounds: 3, themes: 6, questions: 6), 1000, 560);
        var question = host.Package.Rounds[2].Themes[4].Questions[1];
        AppSettings.Default.View = ViewMode.Flat;
        await host.LayoutAsync();
        Assert.That(host.App.Window.FindDescendant<FlatDocView>()?.IsEffectivelyVisible, Is.True);

        EditScope.SelectNode(host.Document, question);
        AppSettings.Default.View = ViewMode.TreeFull;
        await host.LayoutAsync();
        Assert.That(question.OwnerTheme!.IsExpanded, Is.True, "Commands of the toolbar must not act on an invisible question");
        AssertShown(host, question);
    }

    [AvaloniaTest]
    public async Task HiddenDocument_ShowsItsNode_WhenTabIsOpened()
    {
        using var host = await TreeHost.StartAsync(TestPackages.CreateSimple(rounds: 3, themes: 6, questions: 6), 1000, 560);
        host.App.Main.Open.Execute(TestPackages.CreateSimple());
        await host.App.WaitAsync(() => host.App.Main.DocList.Count == 2 && host.App.Main.ActiveDocument != host.Document);
        await host.LayoutAsync();

        // Tools can find something in a document whose tab is not active
        var question = host.Package.Rounds[2].Themes[4].Questions[1];
        host.Document.Navigate.Execute(question);
        await host.App.WaitAsync(() => host.Document.ActiveNode == question);
        host.App.Window.Activate(host.Document);
        await host.LayoutAsync();
        AssertShown(host, question);
    }
}
