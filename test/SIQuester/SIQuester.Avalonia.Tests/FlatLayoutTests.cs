using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using NUnit.Framework;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views.Flat;
using SIQuester.Model;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Arrangement of tiles and scrolling of wide tables.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class FlatLayoutTests
{
    private static FlatCell[] Cells(FlatLayout layout, FlatCellKind kind) => [.. layout.Rows.SelectMany(row => row.Cells).Where(cell => cell.Kind == kind)];

    [AvaloniaTest]
    public async Task EveryNode_HasExactlyOneCell(
        [Values(FlatScale.Round, FlatScale.Theme, FlatScale.Question)] FlatScale scale,
        [Values] FlatLayoutMode mode)
    {
        using var host = await FlatHost.StartAsync();

        var themes = host.Package.Rounds.SelectMany(round => round.Themes).ToArray();
        var questions = scale == FlatScale.Round ? [] : themes.SelectMany(theme => theme.Questions);
        var expected = new IItemViewModel[] { host.Package }.Concat(host.Package.Rounds).Concat(themes).Concat(questions).ToArray();
        var owners = expected.Where(node => node is not QuestionViewModel && (scale != FlatScale.Round || node is not ThemeViewModel)).ToArray();
        var isWrapped = mode == FlatLayoutMode.List || scale == FlatScale.Round;

        // From a narrow place between two panels to a large display
        foreach (var width in new[] { 160, 300, 900, 2500 })
        {
            var layout = FlatLayoutBuilder.Build(host.Package, scale, mode, width, true);
            Assert.That(layout.Rows.SelectMany(row => row.Cells).Where(cell => cell.IsNode).Select(cell => cell.Node), Is.EquivalentTo(expected));
            Assert.That(Cells(layout, FlatCellKind.Add).Select(cell => cell.Node), Is.EquivalentTo(owners), "Every node which can have children has a button");

            foreach (var row in layout.Rows)
            {
                var cells = row.Cells.Where(cell => cell.Kind != FlatCellKind.RoundPanel && !double.IsNaN(cell.Left) && !double.IsNaN(cell.Width)).OrderBy(cell => cell.Left).ToArray();

                for (var i = 0; i < cells.Length; i++)
                {
                    Assert.That(cells[i].Left, Is.GreaterThanOrEqualTo(i == 0 ? 0 : cells[i - 1].Left + cells[i - 1].Width), $"{width}, {row.Kind}: cells must not overlap");

                    if (isWrapped)
                    {
                        Assert.That(cells[i].Left + cells[i].Width, Is.LessThanOrEqualTo(width), $"{width}, {row.Kind}: wrapped cells must fit");
                    }
                }
            }

            Assert.That(layout.Rows.Select(row => row.Key).Distinct().Count(), Is.EqualTo(layout.Rows.Count), "Rows are matched by keys after changes");
            Assert.That(FlatLayoutBuilder.Build(host.Package, scale, mode, width, true).Rows, Is.EqualTo(layout.Rows), "The same package gives equal rows");
        }
    }

    [AvaloniaTest]
    public async Task Sizes_AreTakenFromOriginal()
    {
        using var host = await FlatHost.StartAsync();

        var table = FlatLayoutBuilder.Build(host.Package, FlatScale.Theme, FlatLayoutMode.Table, 1200, false);
        Assert.That(Cells(table, FlatCellKind.ThemeTitle).Select(cell => cell.Width).Distinct(), Is.EqualTo(new[] { 272 }));
        Assert.That(Cells(table, FlatCellKind.QuestionTile).Take(3).Select(cell => (cell.Left, cell.Width)), Is.EqualTo(new[] { (285, 40), (328, 40), (371, 40) }));

        // The names cover tiles during scrolling, so they become shorter in a narrow window
        var narrow = FlatLayoutBuilder.Build(host.Package, FlatScale.Theme, FlatLayoutMode.Table, 300, false);
        Assert.That(narrow.FrozenWidth, Is.LessThan(150));

        // Five tiles in a row, a short theme is centered
        var list = FlatLayoutBuilder.Build(host.Package, FlatScale.Theme, FlatLayoutMode.List, 1200, false);
        var themes = host.Package.Rounds[0].Themes;
        Assert.That(list.Rows.Select(row => row.Cells.Count(cell => cell.Block.Owner == themes[0] && cell.Kind == FlatCellKind.QuestionTile)).Where(count => count > 0), Is.EqualTo(new[] { 5, 5, 2 }));
        var tiles = Cells(list, FlatCellKind.QuestionTile).Where(cell => cell.Block.Owner == themes[2]).ToArray();
        var title = Cells(list, FlatCellKind.ThemeTitle).Single(cell => cell.Node == themes[2]);
        Assert.That((tiles[0].Left + tiles[^1].Left + tiles[^1].Width) / 2, Is.EqualTo(title.Center));

        // An unknown scale value of old settings looks like the theme scale
        Assert.That(FlatLayoutBuilder.Build(host.Package, FlatScale.Package, FlatLayoutMode.Table, 1200, false).Rows, Is.EqualTo(table.Rows));
    }

    [AvaloniaTest]
    public async Task LongPrices_MakeTilesWider()
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(1, 1, 2));
        host.Question(0, 0, 1).Model.Price = 1_000_000;
        await host.LayoutAsync();

        var price = host.Cell(host.Question(0, 0, 1)).FindDescendant<TextBlock>()!;
        Assert.That(price.TextLayout.TextLines[0].HasCollapsed, Is.False, "The price must be visible completely");
    }

    [AvaloniaTest]
    public async Task LongNames_LeavePlaceForButtons()
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(1, 1, 2), edit: EditMode.FixedPanel, width: 760);
        host.Package.Model.Name = string.Join(' ', Enumerable.Repeat("Очень длинное название", 6));
        host.Package.Rounds[0].Model.Name = host.Package.Model.Name + "!";
        await host.LayoutAsync();
        var scroller = host.View.FindDescendant<ScrollViewer>(viewer => viewer.Name == "scroller")!;

        foreach (var node in new IItemViewModel[] { host.Package, host.Package.Rounds[0] })
        {
            var button = host.View.FindDescendant<AddCellView>(cell => cell.Node == node)!;
            Assert.That(button.TranslatePoint(new Point(button.Bounds.Width, 0), scroller)!.Value.X, Is.LessThanOrEqualTo(scroller.Viewport.Width));
            Assert.That(host.Cell(node).FindDescendant<TextBlock>()!.TextLayout.TextLines[0].HasCollapsed);
            Assert.That(ToolTip.GetTip(host.Cell(node)), Is.Not.Null, "The full name can be read");
        }
    }

    [AvaloniaTest]
    public async Task Titles_StayVisible_WhenTableIsScrolled([Values(FlatScale.Theme, FlatScale.Question)] FlatScale scale)
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(1, 2, 40), scale, width: 900);
        var theme = host.Package.Rounds[0].Themes[0];
        var left = host.PointOf(host.Cell(theme), 0).X;

        await host.ClickAsync(theme);
        await host.PressAsync(Key.End);
        Assert.That(host.Document.ActiveNode, Is.EqualTo(theme.Questions[^1]));

        Assert.That(host.PointOf(host.Cell(theme), 0).X, Is.EqualTo(left).Within(0.5));
        Assert.That(host.PointOf(host.Cell(host.Package), 0).X, Is.LessThan(20));
        await host.App.ScreenshotAsync($"flat-frozen-{scale}".ToLowerInvariant());

        // Moving back: the tile must not be covered by the title
        for (var i = 0; i < 25; i++)
        {
            await host.PressAsync(Key.Left);
        }

        var cell = host.Cell(host.Document.ActiveNode!);
        Assert.That(host.PointOf(cell, 0).X, Is.GreaterThanOrEqualTo(host.PointOf(host.Cell(theme), 1).X));

        // A click on the title area hits the title, not a tile under it
        await host.ClickAsync(theme);
        Assert.That(host.Document.ActiveNode, Is.EqualTo(theme));
    }

    [AvaloniaTest]
    public async Task Scale_IsChanged_AroundTheSamePlace()
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(6, 12, 5));
        await host.ClickAsync(host.Package.Rounds[0]);
        var scroller = host.View.FindDescendant<ScrollViewer>(viewer => viewer.Name == "scroller")!;

        host.View.ScrollToNode(host.Package.Rounds[3].Themes[5], true);
        await host.LayoutAsync();
        await host.ClickAsync(host.Question(3, 6, 2));

        foreach (var scale in new[] { FlatScale.Question, FlatScale.Round, FlatScale.Theme })
        {
            AppSettings.Default.FlatScale = scale;
            await host.LayoutAsync();
            var node = scale == FlatScale.Round ? (IItemViewModel)host.Package.Rounds[3].Themes[6] : host.Question(3, 6, 2);
            Assert.That(host.View.FindCell(node), Is.Not.Null, scale.ToString());
        }

        Assert.That(scroller.Offset.Y, Is.GreaterThan(500));

        // At the round scale the theme of the selected question is outlined
        AppSettings.Default.FlatScale = FlatScale.Round;
        await host.LayoutAsync();
        var theme = host.Cell(host.Package.Rounds[3].Themes[6]);
        Assert.That(theme.Classes, Does.Contain("inside").And.Not.Contain("selected"));
        await host.App.ScreenshotAsync("flat-inside");
    }

    [AvaloniaTest]
    public async Task DemoPackage_IsComplete()
    {
        using var host = await FlatHost.StartAsync();
        var files = new PackageFiles(host.Document);

        var issues = host.Package.Rounds.SelectMany(round => round.Themes).SelectMany(theme => theme.Questions).Select(question => QuestionIssueFinder.Find(question.Model, files));
        Assert.That(issues, Is.All.EqualTo(QuestionIssues.None));

        var question = host.Question(0, 1, 2);
        question.Parameters.First().Value.ContentValue![0].Model.Value = "нет.jpg";
        question.Right.Clear();
        Assert.That(QuestionIssueFinder.Find(question.Model, files), Is.EqualTo(QuestionIssues.NoAnswer | QuestionIssues.MissingFile));
        Assert.That(QuestionIssueFinder.Describe(question.Model, files), Is.EqualTo(new[] { "Нет правильного ответа", "Нет в пакете: нет.jpg" }));
    }
}
