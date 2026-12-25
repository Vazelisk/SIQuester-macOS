using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.Input.Platform;
using NUnit.Framework;
using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Controls;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views.Tree;
using SIQuester.Model;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Tests;

/// <summary>
/// List of visible rows and navigation in the tree.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class TreeViewTests
{
    private static Task<TreeHost> StartAsync() => TreeHost.StartAsync(TestPackages.CreateSimple(rounds: 2, themes: 2, questions: 2));

    [AvaloniaTest]
    public async Task Rows_FollowExpansion()
    {
        using var host = await StartAsync();

        // As in the original: rounds are expanded, themes are not
        Assert.That(host.Lines, Is.EqualTo(new[] { "P", " R1", "  R1T1", "  R1T2", " R2", "  R2T1", "  R2T2" }));

        host.Package.Rounds[0].Themes[1].IsExpanded = true;
        host.Package.Rounds[1].IsExpanded = false;
        Assert.That(host.Lines, Is.EqualTo(new[] { "P", " R1", "  R1T1", "  R1T2", "   100 R1T2Q1", "   200 R1T2Q2", " R2" }));

        // Nested nodes keep their state while the owner is collapsed
        host.Package.Rounds[0].IsExpanded = false;
        host.Package.Rounds[0].IsExpanded = true;
        Assert.That(host.Lines, Has.Length.EqualTo(7));

        host.Document.ExpandAll.Execute(false);
        Assert.That(host.Lines, Is.EqualTo(new[] { "P" }));
        Assert.That(host.Rows.Items.Select(row => row.Index), Is.EqualTo(new[] { 0 }));
    }

    [AvaloniaTest]
    public async Task Rows_FollowChanges_AndUndo()
    {
        using var host = await StartAsync();
        var round = host.Package.Rounds[0];
        var theme = round.Themes[0];
        theme.IsExpanded = true;
        var before = host.Lines;

        theme.Questions[0].Remove!.Execute(null);
        Assert.That(host.Lines, Is.EqualTo(new[] { "P", " R1", "  R1T1", "   200 R1T1Q2", "  R1T2", " R2", "  R2T1", "  R2T2" }));
        host.Undo();
        Assert.That(host.Lines, Is.EqualTo(before));

        theme.AddEmptyQuestion.Execute(null);
        Assert.That(host.Lines[5], Is.EqualTo("   -1 "));
        host.Undo();

        round.Remove!.Execute(null);
        Assert.That(host.Lines, Is.EqualTo(new[] { "P", " R2", "  R2T1", "  R2T2" }));
        host.Undo();
        Assert.That(host.Lines, Is.EqualTo(before), "A restored round keeps its expanded nodes");

        host.Package.AddRound.Execute(null);
        Assert.That(host.Lines[^1], Is.EqualTo(" 3"));
        Assert.That(host.Rows.Items.Select(row => row.Index), Is.EqualTo(Enumerable.Range(0, host.Rows.Count)));
    }

    [AvaloniaTest]
    public async Task Rows_FollowSortingAndShuffling()
    {
        using var host = await TreeHost.StartAsync(TestPackages.CreateSimple(1, 1, 8));
        var theme = host.Package.Rounds[0].Themes[0];
        theme.IsExpanded = true;

        void check() => Assert.That(host.Rows.Items.Skip(3).Select(row => row.Node), Is.EqualTo(theme.Questions));

        for (var i = 0; i < 5; i++)
        {
            theme.ShuffleQuestions.Execute(null);
            check();
        }

        for (var i = 0; i < theme.Questions.Count; i++)
        {
            theme.Questions[i].Model.Price = 1000 - i * 100;
        }

        theme.SortQuestions.Execute(null);
        check();
        Assert.That(theme.Questions[0].Model.Price, Is.EqualTo(300));

        host.Undo();
        check();
        await host.LayoutAsync();
        Assert.That(host.Panel.RealizedViews.Count(view => view.IsVisible), Is.EqualTo(host.Rows.Count));
    }

    [AvaloniaTest]
    public async Task Click_SelectsNode()
    {
        using var host = await StartAsync();
        var theme = host.Package.Rounds[1].Themes[0];
        Assert.That(host.GetView(host.Package).IsActive, Is.True);

        await host.SelectAsync(theme);
        Assert.That(host.Document.ActiveNode, Is.EqualTo(theme));
        Assert.That(theme.IsSelected, Is.True);
        Assert.That(host.Package.IsSelected, Is.False);
        Assert.That(host.GetView(theme).IsActive, Is.True);
        Assert.That(host.GetView(host.Package).IsActive, Is.False);
        Assert.That(host.Focused, Is.EqualTo(host.GetView(theme)), "Keyboard commands must act on the clicked row");

        // An editor gets the focus and activates its node
        var box = host.Find<TextBox>(host.Package.Rounds[0]);
        await host.ClickAsync(box);
        Assert.That(host.Focused, Is.EqualTo(box));
        Assert.That(host.Document.ActiveNode, Is.EqualTo(host.Package.Rounds[0]));
    }

    [AvaloniaTest]
    public async Task Expander_TogglesNode_AndOptionIncludesNestedNodes()
    {
        using var host = await StartAsync();
        var round = host.Package.Rounds[0];
        var expander = host.Find<TreeExpander>(round.Themes[0]);

        await host.ClickAsync(expander);
        Assert.That(round.Themes[0].IsExpanded, Is.True);
        await host.ClickAsync(expander);
        Assert.That(round.Themes[0].IsExpanded, Is.False, "The second click in a row must not be taken for a double click");

        expander = host.Find<TreeExpander>(round);
        await host.ClickAsync(host.GetPoint(expander), modifiers: RawInputModifiers.Alt);
        Assert.That(round.IsExpanded, Is.False);
        await host.ClickAsync(host.GetPoint(expander), modifiers: RawInputModifiers.Alt);
        Assert.That(round.Themes.All(theme => theme.IsExpanded && theme.Questions.All(question => question.IsExpanded)), Is.True);
    }

    [AvaloniaTest]
    public async Task Collapsing_MovesSelectionToTheOwner()
    {
        using var host = await StartAsync();
        var theme = host.Package.Rounds[0].Themes[0];
        theme.IsExpanded = true;
        await host.LayoutAsync();
        await host.SelectAsync(theme.Questions[1]);

        host.Package.Rounds[0].IsExpanded = false;
        await host.LayoutAsync();

        Assert.That(host.Document.ActiveNode, Is.EqualTo(host.Package.Rounds[0]), "An invisible node must not be changed by commands");
        Assert.That(host.Focused, Is.EqualTo(host.GetView(host.Package.Rounds[0])), "The keyboard continues to work in the tree");
    }

    [AvaloniaTest]
    public async Task DoubleClick_ExpandsNode()
    {
        using var host = await StartAsync();
        var theme = host.Package.Rounds[0].Themes[0];

        await host.DoubleClickAsync(host.GetEmptyPoint(theme));
        Assert.That(theme.IsExpanded, Is.True);
        await host.DoubleClickAsync(host.GetEmptyPoint(theme.Questions[0]));
        Assert.That(theme.Questions[0].IsExpanded, Is.True);
        Assert.That(host.GetView(theme.Questions[0]).IsKeyboardFocusWithin, Is.True);

        // A double click in a field selects a word
        await host.DoubleClickAsync(host.GetPoint(host.Find<TextBox>(theme, "nameBox"), 0.2));
        Assert.That(theme.IsExpanded, Is.True);
        Assert.That(host.Find<TextBox>(theme, "nameBox").SelectedText, Is.EqualTo("R1T1"));
    }

    [AvaloniaTest]
    public async Task Rows_AreDescribedForScreenReaders()
    {
        using var host = await StartAsync();
        var theme = host.Package.Rounds[0].Themes[0];
        theme.IsExpanded = true;
        await host.LayoutAsync();

        (bool, AutomationControlType, string) describe(IItemViewModel node)
        {
            var peer = ControlAutomationPeer.CreatePeerForElement(host.GetView(node));
            return (peer.IsControlElement(), peer.GetAutomationControlType(), peer.GetName());
        }

        Assert.That(describe(theme), Is.EqualTo((true, AutomationControlType.TreeItem, "Тема R1T1")));
        Assert.That(describe(theme.Questions[0]), Is.EqualTo((true, AutomationControlType.TreeItem, "Вопрос 100 — R1T1Q1")));
        theme.Questions[0].Right[0] = "другой ответ";
        await host.LayoutAsync();
        Assert.That(describe(theme.Questions[0]).Item3, Is.EqualTo("Вопрос 100 — другой ответ"));
    }

    [AvaloniaTest]
    public async Task ScrollBar_FollowsNavigation()
    {
        using var host = await TreeHost.StartAsync(TestPackages.CreateSimple(rounds: 3, themes: 6, questions: 6), 1000, 500);
        var scroll = host.View.FindDescendant<ScrollViewer>()!;
        host.Document.Navigate.Execute(host.Package.Rounds[2].Themes[5]);
        await host.App.WaitAsync(() => host.Document.ActiveNode == host.Package.Rounds[2].Themes[5]);
        await host.LayoutAsync();

        Assert.That(scroll.Offset.Y, Is.EqualTo(host.Panel.Offset.Y).Within(0.5));
        Assert.That(scroll.Offset.Y, Is.GreaterThan(100));

        // Mouse wheel
        var offset = scroll.Offset.Y;
        host.App.Window.MouseWheel(host.GetPoint(host.View), new Vector(0, 2));
        await host.LayoutAsync();
        Assert.That(host.Panel.Offset.Y, Is.EqualTo(offset - 100).Within(1));
    }

    [AvaloniaTest]
    public async Task ExpandingAbove_DoesNotMoveVisibleRows()
    {
        using var host = await TreeHost.StartAsync(TestPackages.CreateSimple(rounds: 4, themes: 8, questions: 6), 1000, 500);
        await host.SelectAsync(host.Package);
        var theme = host.Package.Rounds[2].Themes[3];
        host.Rows.TryGetRow(theme, out var row);
        host.Panel.ScrollIntoView(row!, RowPlacement.WithContext);
        await host.LayoutAsync();
        var top = host.GetView(theme).Bounds.Top;

        host.Package.Rounds[0].Themes[0].IsExpanded = true;
        await host.LayoutAsync();
        Assert.That(host.GetView(theme).Bounds.Top, Is.EqualTo(top).Within(0.5));

        host.Package.Rounds[1].Remove!.Execute(null);
        await host.LayoutAsync();
        Assert.That(host.GetView(theme).Bounds.Top, Is.EqualTo(top).Within(0.5));
    }

    [AvaloniaTest]
    public async Task ClickedAndRemovedRows_DoNotScrollTree()
    {
        using var host = await TreeHost.StartAsync(TestPackages.CreateSimple(rounds: 4, themes: 8, questions: 6), 1000, 500);
        var round = host.Package.Rounds[1];
        host.Rows.TryGetRow(round, out var row);
        host.Panel.ScrollIntoView(row!, RowPlacement.WithContext);
        await host.LayoutAsync();
        await host.SelectAsync(round.Themes[6]);

        double getTop(IItemViewModel node) => host.GetView(node).Bounds.Top;

        // The expanded row stays under the pointer although the focused row was below it
        var top = getTop(round.Themes[2]);
        await host.ClickAsync(host.Find<TreeExpander>(round.Themes[2]));
        Assert.That(round.Themes[2].IsExpanded, Is.True);
        Assert.That(getTop(round.Themes[2]), Is.EqualTo(top).Within(0.5));

        // Rows above the removed one keep their places
        await host.SelectAsync(round.Themes[2].Questions[1]);
        await host.PressAsync(Key.Back);
        Assert.That(round.Themes[2].Questions, Has.Count.EqualTo(5));
        Assert.That(getTop(round.Themes[2]), Is.EqualTo(top).Within(0.5));

        // Collapsing hides the focused row
        round.Themes[2].IsExpanded = false;
        await host.LayoutAsync();
        Assert.That(getTop(round.Themes[2]), Is.EqualTo(top).Within(0.5));
    }

    [AvaloniaTest]
    public async Task RightButton_MovesFocus_AndDoesNotScroll()
    {
        using var host = await TreeHost.StartAsync(TestPackages.CreateSimple(rounds: 4, themes: 8, questions: 6), 1000, 500);
        await host.SelectAsync(host.Package);

        // Only a part of the last row is visible
        var row = host.Panel.RealizedViews.Where(view => view.Bounds.Top < host.Panel.Bounds.Height).OrderBy(view => view.Bounds.Top).Last();
        host.Panel.Offset += new Vector(0, row.Bounds.Top - host.Panel.Bounds.Height + 12);
        await host.LayoutAsync();
        var (node, offset) = (row.Row!.Node, host.Panel.Offset.Y);

        await host.ClickAsync(host.GetPoint(row, 0.6, 0.2), MouseButton.Right);
        Assert.That(host.Document.ActiveNode, Is.EqualTo(node));
        Assert.That(host.Panel.Offset.Y, Is.EqualTo(offset), "The menu would be opened for another row");
        await host.PressAsync(Key.Escape);

        // The text pasted from the menu of a field is not lost
        var round = host.Package.Rounds[0];
        var box = host.Find<TextBox>(round, "nameBox");
        round.Model.Name = "";
        await host.App.Window.Clipboard!.SetTextAsync("Вставлено");
        await host.SelectAsync(host.Package);
        await host.ClickAsync(host.GetPoint(box), MouseButton.Right);
        await host.ClickAsync(host.App.Window.GetMenuItem("Вставить")!);
        await host.App.WaitAsync(() => box.Text == "Вставлено");
        await host.SelectAsync(host.Package);
        Assert.That(round.Model.Name, Is.EqualTo("Вставлено"));
    }

    [AvaloniaTest]
    public async Task ReusedRows_ShowTheirNodes()
    {
        using var host = await TreeHost.StartAsync(TestPackages.CreateSimple(rounds: 1, themes: 1, questions: 60), 1000, 500);
        var theme = host.Package.Rounds[0].Themes[0];
        theme.IsExpanded = true;
        theme.Questions[3].IsExpanded = true;
        await host.LayoutAsync();
        var rowCount = 0;

        foreach (var offset in new[] { 700d, 0, 1500, 300, 0, 5000, 0 })
        {
            host.Panel.Offset = new Vector(0, offset);
            await host.LayoutAsync(10);
            rowCount = Math.Max(rowCount, host.Panel.RealizedViews.Count());

            foreach (var view in host.Panel.RealizedViews.Where(view => view.Row!.Node is QuestionViewModel { IsExpanded: false }))
            {
                var question = (QuestionViewModel)view.Row!.Node;
                Assert.That(view.FindDescendant<TextBlock>(block => block.Text == question.Right[0]), Is.Not.Null, $"{question.Right[0]} at {offset}");
                Assert.That(view.FindDescendant<NumberBox>()!.Value, Is.EqualTo(question.Model.Price));
            }
        }

        Assert.That(host.GetView(theme.Questions[3]).FindDescendant<Views.Editors.QuestionParametersView>(), Is.Not.Null);
        Assert.That(host.Panel.Children.Count, Is.LessThan(rowCount + 10), "Controls must be reused");
    }

    [AvaloniaTest]
    public async Task ScrollPosition_IsCorrected_WhenContentBecomesShorter()
    {
        using var host = await TreeHost.StartAsync(TestPackages.CreateSimple(rounds: 3, themes: 6, questions: 6), 1000, 500);
        NodeCommands.SetExpanded(host.Package, true, true);
        await host.LayoutAsync();
        host.Panel.Offset = new Vector(0, double.MaxValue);
        await host.LayoutAsync();
        Assert.That(host.TryGetView(host.Package.Rounds[2].Themes[5].Questions[5]), Is.Not.Null);

        host.Document.ExpandAll.Execute(false);
        await host.LayoutAsync();
        Assert.That(host.Panel.Offset.Y, Is.Zero);
        Assert.That(host.GetView(host.Package).Bounds.Top, Is.Zero);
    }
}
