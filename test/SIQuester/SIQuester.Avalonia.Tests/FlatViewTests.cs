using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.VisualTree;
using NUnit.Framework;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views.Flat;
using SIQuester.Model;
using SIQuester.ViewModel;
using static SIQuester.Mac.Tests.FlatHost;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Selection with the mouse, following of package changes and settings.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class FlatViewTests
{
    [AvaloniaTest]
    public async Task Click_SelectsSingleNode()
    {
        using var host = await FlatHost.StartAsync();
        var (first, second) = (host.Question(0, 0, 3), host.Question(0, 1, 1));

        await host.ClickAsync(first);
        Assert.That(host.Document.ActiveNode, Is.EqualTo(first));
        Assert.That(first.IsSelected);
        Assert.That(host.AreTilesFocused);

        await host.ClickAsync(second);
        Assert.That(host.Document.ActiveNode, Is.EqualTo(second), "The first click in a collapsed theme must not be delayed");
        Assert.That(first.IsSelected, Is.False);

        var selected = host.View.GetVisualDescendants().OfType<FlatCellView>().Where(cell => cell.Classes.Contains("selected")).Select(cell => cell.Node);
        Assert.That(selected, Is.EqualTo(new[] { second }));

        await host.ClickAsync(host.Package.Rounds[1]);
        Assert.That(host.Document.ActiveNode, Is.EqualTo(host.Package.Rounds[1]));
        await host.ClickAsync(host.Package);
        Assert.That(host.Document.ActiveNode, Is.EqualTo(host.Package));
    }

    [AvaloniaTest]
    public async Task View_IsHidden_AndShownAgain()
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(1, 1, 3), edit: EditMode.FixedPanel);
        Assert.That(host.AreTilesFocused, "Arrows work at once after the package is opened");
        await host.ClickAsync(host.Question(0, 0, 0));

        AppSettings.Default.View = ViewMode.TreeFull;
        await host.LayoutAsync();
        Assert.That(TopLevel.GetTopLevel(host.View), Is.Null);

        // The tree view can change the package and the active node in the meantime
        host.Package.Rounds[0].Themes[0].Questions.RemoveAt(0);
        host.Document.Navigate.Execute(host.Question(0, 0, 1));
        AppSettings.Default.FlatScale = FlatScale.Question;
        await host.LayoutAsync();

        AppSettings.Default.View = ViewMode.Flat;
        await host.LayoutAsync();
        Assert.That(host.AreTilesFocused, "Arrows work at once after switching of the view");
        Assert.That(host.Cell(host.Question(0, 0, 1)).Classes, Does.Contain("selected"));
        Assert.That(host.View.GetVisualDescendants().OfType<QuestionCardView>().Count(), Is.EqualTo(2));
        Assert.That(host.View.FindDescendant<NodeEditPanel>()!.Node, Is.EqualTo(host.Question(0, 0, 1)));

        // Undo returns the question and the view follows it again
        host.Undo();
        await host.LayoutAsync();
        Assert.That(host.View.GetVisualDescendants().OfType<QuestionCardView>().Count(), Is.EqualTo(3));
    }

    [AvaloniaTest]
    public async Task Settings_AreAppliedAtOnce()
    {
        using var host = await FlatHost.StartAsync();
        var question = host.Question(0, 0, 0);
        Assert.That(host.Cell(question), Is.TypeOf<QuestionTileView>());
        Assert.That(host.View.GetVisualDescendants().OfType<AddCellView>(), Is.Empty, "There are no buttons in the reading mode");

        AppSettings.Default.FlatScale = FlatScale.Question;
        await host.LayoutAsync();
        Assert.That(host.Cell(question), Is.TypeOf<QuestionCardView>());

        AppSettings.Default.FlatScale = FlatScale.Round;
        AppSettings.Default.FlatLayoutMode = FlatLayoutMode.List;
        await host.LayoutAsync();
        Assert.That(host.View.FindCell(question), Is.Null);
        Assert.That(host.Cell(host.Package.Rounds[0].Themes[0]).Cell.Kind, Is.EqualTo(FlatCellKind.ThemeTile));

        AppSettings.Default.Edit = EditMode.FixedPanel;
        await host.LayoutAsync();
        Assert.That(host.View.GetVisualDescendants().OfType<AddCellView>().Count(), Is.EqualTo(3), "A package and two rounds");

        // The scale is reset without a notification
        AppSettings.Default.Reset();
        await host.LayoutAsync();
        Assert.That(host.Cell(question), Is.TypeOf<QuestionTileView>());
    }

    [AvaloniaTest]
    public async Task View_FollowsChangesAndUndo([Values(FlatScale.Theme, FlatScale.Question)] FlatScale scale, [Values] FlatLayoutMode mode)
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(2, 2, 3), scale, mode);
        var theme = host.Package.Rounds[0].Themes[0];

        theme.Questions[1].Model.Price = 250;
        theme.Model.Name = "Кино";
        await host.LayoutAsync();
        Assert.That(ShownPrices(host, theme), Is.EqualTo(new[] { "100", "250", "300" }));
        Assert.That(host.Cell(theme).FindDescendant<TextBlock>()!.Text, Is.EqualTo("Кино"));

        theme.AddQuestion.Execute(null);
        theme.Questions.RemoveAt(0);
        await host.LayoutAsync();
        Assert.That(ShownPrices(host, theme), Is.EqualTo(new[] { "250", "300", "450" }));

        host.Package.Rounds[0].Themes.Add(new ThemeViewModel(new SIPackages.Theme { Name = "Новая" }));
        host.Package.Rounds.RemoveAt(1);
        await host.LayoutAsync();
        Assert.That(host.View.FindCell(host.Package.Rounds[0].Themes[2]), Is.Not.Null);
        Assert.That(host.View.TilesLayout.Rows.Count(row => row.Kind == FlatRowKind.RoundTitle), Is.EqualTo(1));

        for (var i = 0; i < 6; i++)
        {
            host.Undo();
        }

        await host.LayoutAsync();
        Assert.That(ShownPrices(host, theme), Is.EqualTo(new[] { "100", "200", "300" }));
        Assert.That(host.View.TilesLayout.Rows.Count(row => row.Kind == FlatRowKind.RoundTitle), Is.EqualTo(2));
        Assert.That(host.View.FindCell(host.Question(1, 1, 2)), Is.Not.Null);
    }

    [AvaloniaTest]
    public async Task Cells_AreReused_WhenOtherCellsAreChanged()
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(1, 2, 3), FlatScale.Question);
        var cells = host.View.GetVisualDescendants().OfType<FlatCellView>().ToArray();

        host.Package.Rounds[0].Themes[0].AddQuestion.Execute(null);
        await host.LayoutAsync();

        Assert.That(host.View.GetVisualDescendants().OfType<FlatCellView>(), Is.SupersetOf(cells));
    }
}
