using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.NUnit;
using Avalonia.Media;
using Avalonia.VisualTree;
using NUnit.Framework;
using SIQuester.Mac.Controls;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Tools;
using SIQuester.Mac.Views.Editors;
using SIQuester.Model;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Small details which are seen in every package: commas, line breaks, alignment and hints.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class LayoutDetailsTests
{
    private static async Task<QuestionViewModel> ShowQuestionAsync(TreeHost tree, int theme, int question, bool isExpanded = true)
    {
        var result = tree.Package.Rounds[0].Themes[theme].Questions[question];
        result.OwnerTheme!.IsExpanded = true;
        result.IsExpanded = isExpanded;
        tree.Document.Navigate.Execute(result);
        await tree.LayoutAsync(500);
        return result;
    }

    [AvaloniaTest]
    public async Task Coordinates_AreWrittenInTheSameWayEverywhere()
    {
        using var tree = await TreeHost.StartAsync(TestEnvironment.CopyPackage(TestEnvironment.DemoPackage));
        var question = await ShowQuestionAsync(tree, 2, 2, false);
        var texts = tree.GetView(question).GetVisualDescendants().OfType<TextBlock>().Select(text => text.Text).ToArray();
        Assert.That(texts, Does.Contain("Точка (0,46; 0,7)"));
        Assert.That(Tools.Bulk.QuestionSummary.GetAnswer(question.Model), Is.EqualTo("(0,46; 0,7)"));
    }

    [AvaloniaTest]
    public async Task Comma_StandsRightAfterTheText()
    {
        using var tree = await TreeHost.StartAsync(TestEnvironment.CopyPackage(TestEnvironment.DemoPackage));
        var question = await ShowQuestionAsync(tree, 0, 1);
        await tree.ScreenshotAsync("comma");

        var comma = tree.GetView(question).GetVisualDescendants().OfType<TextBlock>().First(text => text is { Text: ",", IsVisible: true });
        var text = ((Visual)comma.Parent!).FindDescendantOfType<TextPresenter>()!;
        var end = text.TranslatePoint(new Point(text.TextLayout.WidthIncludingTrailingWhitespace, 0), tree.App.Window)!.Value.X;
        Assert.That(comma.TranslatePoint(default, tree.App.Window)!.Value.X - end, Is.InRange(-1, 1.5));
    }

    [AvaloniaTest]
    public async Task EditedText_HasOneFrame()
    {
        using var tree = await TreeHost.StartAsync(TestEnvironment.CopyPackage(TestEnvironment.DemoPackage));
        var question = await ShowQuestionAsync(tree, 0, 0);
        var item = tree.GetView(question).GetVisualDescendants().OfType<ContentItemView>().First();
        var box = item.FindDescendantOfType<TextBox>()!;
        await tree.ClickAsync(box);
        await tree.LayoutAsync(300);
        await tree.ScreenshotAsync("text-frame");
        Assert.That(box.IsFocused && item.IsSelected);
        Assert.That(item.BorderBrush, Is.Not.EqualTo(Brushes.Transparent));
        Assert.That(((ISolidColorBrush)box.GetVisualDescendants().OfType<Border>().First(border => border.Name == "PART_BorderElement").BorderBrush!).Color.A, Is.Zero);
    }

    [AvaloniaTest]
    public async Task LargeFont_DoesNotBreakShortValues([Values(1000, 1100, 1400, 1800)] int width)
    {
        AppSettings.Default.FontSize = 24;
        using var tree = await TreeHost.StartAsync(TestEnvironment.CopyPackage(TestEnvironment.DemoPackage), width);
        AppSettings.Default.FontSize = 24;
        await tree.LayoutAsync(300);
        await tree.ScreenshotAsync($"font-24-{width}");

        var date = tree.App.Window.FindDescendant<TextBox>(box => box.Name == "dateBox")!.FindDescendantOfType<TextPresenter>()!;
        Assert.That(date.TextLayout.TextLines, Has.Count.EqualTo(1));

        var question = await ShowQuestionAsync(tree, 2, 2);
        await tree.ScreenshotAsync($"font-24-point-{width}");

        foreach (var box in tree.GetView(question).GetVisualDescendants().OfType<DecimalBox>())
        {
            var scroller = box.FindDescendantOfType<ScrollViewer>()!;
            Assert.That(scroller.Extent.Width, Is.LessThanOrEqualTo(scroller.Viewport.Width + 0.5), box.Text);
        }
    }

    [AvaloniaTest]
    public async Task TitleOfDialog_StandsOverItsContent()
    {
        using var page = await DocumentTestPage.OpenDemoAsync();
        page.Click(page.View.toolbar.exportButton);
        await page.Host.LayoutAsync(300);
        await page.Host.ScreenshotAsync("dialog-title");

        var title = page.View.dialogTitle.TranslatePoint(default, page.Window)!.Value.X;
        var content = page.View.dialogContent.GetVisualDescendants().OfType<Control>().First(item => item.Margin.Left == 4);
        Assert.That(title, Is.EqualTo(content.TranslatePoint(default, page.Window)!.Value.X).Within(1));
    }

    [AvaloniaTest]
    public async Task TextsOfMenus_DoNotTouchTheEdge()
    {
        using var page = await DocumentTestPage.OpenDemoAsync();
        page.Click(page.View.toolbar.saveMenuButton);
        await page.Host.LayoutAsync(400);
        await page.Host.ScreenshotAsync("menu-without-icons");

        var menu = page.Window.GetVisualDescendants().OfType<MenuFlyoutPresenter>().Single(item => item.IsEffectivelyVisible);
        var texts = menu.GetVisualDescendants().OfType<MenuItem>().Select(item => item.FindDescendantOfType<AccessText>()!).ToArray();
        Assert.That(texts, Is.Not.Empty);
        Assert.That(texts.Select(text => text.TranslatePoint(default, menu)!.Value.X), Has.All.GreaterThanOrEqualTo(8));
    }

    [AvaloniaTest]
    public async Task PackageForm_ExplainsEmptyFields()
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(), edit: EditMode.FixedPanel);
        await host.ClickAsync(host.Package);
        await host.LayoutAsync(300);
        await host.App.ScreenshotAsync("package-form");

        var hints = host.Panel.GetVisualDescendants().OfType<TextBox>().Select(box => box.PlaceholderText).ToArray();
        Assert.That(hints, Does.Contain("не указан").And.Contain("например, 12+"));
    }

    [AvaloniaTest]
    public async Task CutTextsOfBulkTable_HaveHints()
    {
        using var host = await AppHost.StartAsync(await ToolWindows.CreateLongPackageAsync());
        var window = await ToolWindows.OpenAsync(host, ToolKind.BulkEdit);
        await host.LayoutAsync(300);

        var cut = window.FindDescendant<ListBox>(list => list.Name == "rows")!.GetVisualDescendants().OfType<TextBlock>()
            .Where(text => text.IsEffectivelyVisible && text.TextLayout.TextLines.Any(line => line.HasCollapsed)).ToArray();

        Assert.That(cut, Is.Not.Empty);
        Assert.That(cut.Where(text => ToolTip.GetTip(text) as string != text.Text).Select(text => text.Text), Is.Empty);
    }
}
