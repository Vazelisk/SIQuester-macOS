using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using NUnit.Framework;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views.Flat;
using SIQuester.Model;
using SIQuester.ViewModel;
using static SIQuester.Mac.Tests.FlatHost;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Dragging of questions, themes and rounds in the tiles view.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class FlatViewDragTests
{
    private static int[] Prices(ThemeViewModel theme) => [.. theme.Questions.Select(question => question.Model.Price)];

    private static string Structure(FlatHost host) =>
        string.Join(" ", host.Package.Model.Rounds.Select(round => $"{round.Name}:{string.Join(",", round.Themes.Select(theme => theme.Name))}"));

    [AvaloniaTest]
    public async Task Question_IsMovedInsideTheme([Values(FlatScale.Theme, FlatScale.Question)] FlatScale scale, [Values] FlatLayoutMode mode)
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(1, 2, 4), scale, mode, EditMode.FixedPanel, width: 1700);
        var theme = host.Package.Rounds[0].Themes[0];
        var before = host.GetXml();

        // To the left half of the fourth tile
        await host.DragAsync(host.PointOf(host.Cell(theme.Questions[0])), host.PointOf(host.Cell(theme.Questions[3]), 0.2));
        Assert.That(Answers(theme), Is.EqualTo(new[] { "R1T1Q2", "R1T1Q3", "R1T1Q1", "R1T1Q4" }));
        Assert.That(Prices(theme), Is.EqualTo(new[] { 100, 200, 300, 400 }), "Prices belong to positions");
        Assert.That(host.Document.ActiveNode, Is.EqualTo(theme.Questions[2]), "The moved question is selected");
        Assert.That(host.Cell(theme.Questions[2]).Classes, Does.Contain("selected").And.Not.Contain("dragged"));

        // To the right half of the last tile
        await host.DragAsync(host.PointOf(host.Cell(theme.Questions[0])), host.PointOf(host.Cell(theme.Questions[3]), 0.8));
        Assert.That(Answers(theme), Is.EqualTo(new[] { "R1T1Q3", "R1T1Q1", "R1T1Q4", "R1T1Q2" }));

        host.Undo();
        host.Undo();
        Assert.That(host.GetXml(), Is.EqualTo(before));
        Assert.That(host.Document.OperationsManager.Undo.CanBeExecuted, Is.False, "One movement is one undo step");
    }

    [AvaloniaTest]
    public async Task Question_IsMovedToOtherTheme_AndUndone()
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(2, 2, 3));
        var before = host.GetXml();
        var target = host.Package.Rounds[1].Themes[1];

        await host.DragAsync(host.PointOf(host.Cell(host.Question(0, 0, 1))), host.PointOf(host.Cell(target.Questions[0]), 0.1), drop: false);
        await host.App.ScreenshotAsync("flat-drag-question");
        host.Window.MouseUp(host.PointOf(host.Cell(target.Questions[0]), 0.1), MouseButton.Left);
        await host.LayoutAsync();

        Assert.That(Answers(host.Package.Rounds[0].Themes[0]), Is.EqualTo(new[] { "R1T1Q1", "R1T1Q3" }));
        Assert.That(Answers(target), Is.EqualTo(new[] { "R1T1Q2", "R2T2Q1", "R2T2Q2", "R2T2Q3" }));
        Assert.That(Prices(target), Is.EqualTo(new[] { 200, 400, 600, 800 }));
        var moved = host.Document.ActiveNode;

        host.Undo();
        await host.LayoutAsync();
        Assert.That(host.GetXml(), Is.EqualTo(before));
        Assert.That(host.Document.ActiveNode, Is.EqualTo(host.Question(0, 0, 1)), "The selection returns together with the question");

        host.Redo();
        await host.LayoutAsync();
        Assert.That(host.Document.ActiveNode, Is.EqualTo(moved));
        Assert.That(Answers(target)[0], Is.EqualTo("R1T1Q2"));
    }

    [AvaloniaTest]
    public async Task Question_IsCopied_WithOption()
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(1, 2, 3));
        var (first, second) = (host.Package.Rounds[0].Themes[0], host.Package.Rounds[0].Themes[1]);

        // A drop on the theme name adds the question to the end
        await host.DragAsync(host.PointOf(host.Cell(first.Questions[0])), host.PointOf(host.Cell(second)), RawInputModifiers.Alt);
        Assert.That(Answers(first), Is.EqualTo(new[] { "R1T1Q1", "R1T1Q2", "R1T1Q3" }));
        Assert.That(Answers(second), Is.EqualTo(new[] { "R1T2Q1", "R1T2Q2", "R1T2Q3", "R1T1Q1" }));
        Assert.That(Prices(second), Is.EqualTo(new[] { 100, 200, 300, 400 }));
    }

    [AvaloniaTest]
    public async Task Question_IsMovedToEmptyTheme_AndToRowEnd([Values] FlatLayoutMode mode)
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(1, 3, 2), mode: mode);
        var themes = host.Package.Rounds[0].Themes;
        themes[1].Questions.RemoveAt(1);
        themes[1].Questions.RemoveAt(0);
        await host.LayoutAsync();

        await host.DragAsync(host.PointOf(host.Cell(themes[0].Questions[1])), host.PointOf(host.Cell(themes[1])));
        Assert.That(Answers(themes[1]), Is.EqualTo(new[] { "R1T1Q2" }));

        // Empty space to the right of the last tile
        var last = host.Cell(themes[2].Questions[1]);
        await host.DragAsync(host.PointOf(host.Cell(themes[0].Questions[0])), host.PointOf(last, 2.2));
        Assert.That(Answers(themes[2]), Is.EqualTo(new[] { "R1T3Q1", "R1T3Q2", "R1T1Q1" }));
        Assert.That(themes[0].Questions, Is.Empty);
    }

    [AvaloniaTest]
    public async Task DragOverItself_ChangesNothing_AndEscape_Cancels()
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(1, 2, 3));
        var theme = host.Package.Rounds[0].Themes[0];

        await host.DragAsync(host.PointOf(host.Cell(theme.Questions[1])), host.PointOf(host.Cell(theme.Questions[1]), 0.9));
        await host.DragAsync(host.PointOf(host.Cell(theme)), host.PointOf(host.Cell(theme), 0.8));
        await host.DragAsync(host.PointOf(host.Cell(theme.Questions[1])), host.PointOf(host.Cell(host.Package)));
        Assert.That(host.Document.Changed, Is.False);

        await host.DragAsync(host.PointOf(host.Cell(theme.Questions[0])), host.PointOf(host.Cell(theme.Questions[2]), 0.9), drop: false);
        Assert.That(theme.Questions[0].IsDragged);
        Assert.That(host.Cell(theme.Questions[0]).Classes, Does.Contain("dragged"));
        await host.PressAsync(Key.Escape);
        host.Window.MouseUp(host.PointOf(host.Cell(theme.Questions[2])), MouseButton.Left);
        await host.LayoutAsync();
        Assert.That(theme.Questions[0].IsDragged, Is.False);
        Assert.That(host.Document.Changed, Is.False);
    }

    [AvaloniaTest]
    public async Task Theme_IsMoved_InTable()
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(2, 3, 2));
        var before = host.GetXml();
        var (first, second) = (host.Package.Rounds[0], host.Package.Rounds[1]);

        // To the lower half of the last theme
        await host.DragAsync(host.PointOf(host.Cell(first.Themes[0])), host.PointOf(host.Cell(first.Themes[2]), 0.5, 0.8));
        Assert.That(Structure(host), Is.EqualTo("R1:R1T2,R1T3,R1T1 R2:R2T1,R2T2,R2T3"));

        // Over tiles of another round
        await host.DragAsync(host.PointOf(host.Cell(first.Themes[0])), host.PointOf(host.Cell(second.Themes[1].Questions[1]), 0.5, 0.2), drop: false);
        await host.App.ScreenshotAsync("flat-drag-theme");
        host.Window.MouseUp(host.PointOf(host.Cell(second.Themes[1].Questions[1]), 0.5, 0.2), MouseButton.Left);
        await host.LayoutAsync();
        Assert.That(Structure(host), Is.EqualTo("R1:R1T3,R1T1 R2:R2T1,R1T2,R2T2,R2T3"));
        Assert.That(Prices(second.Themes[1]), Is.EqualTo(new[] { 200, 400 }), "Prices follow the round");

        // To the round name
        await host.DragAsync(host.PointOf(host.Cell(second.Themes[3])), host.PointOf(host.Cell(first)));
        Assert.That(Structure(host), Is.EqualTo("R1:R2T3,R1T3,R1T1 R2:R2T1,R1T2,R2T2"));

        host.Undo();
        host.Undo();
        host.Undo();
        Assert.That(host.GetXml(), Is.EqualTo(before));
    }

    [AvaloniaTest]
    public async Task Theme_IsMoved_InList([Values(FlatScale.Theme, FlatScale.Question)] FlatScale scale)
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(1, 3, 1), scale, FlatLayoutMode.List);
        var round = host.Package.Rounds[0];

        await host.DragAsync(host.PointOf(host.Cell(round.Themes[2])), host.PointOf(host.Cell(round.Themes[0].Questions[0]), 0.1), drop: false);
        await host.App.ScreenshotAsync($"flat-drag-theme-list-{scale}".ToLowerInvariant());
        host.Window.MouseUp(host.PointOf(host.Cell(round.Themes[0].Questions[0]), 0.1), MouseButton.Left);
        await host.LayoutAsync();
        Assert.That(Structure(host), Is.EqualTo("R1:R1T3,R1T1,R1T2"));
    }

    [AvaloniaTest]
    public async Task ThemesAndRounds_AreMoved_AtTheSmallestScale([Values] FlatLayoutMode mode)
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(3, 2, 1), FlatScale.Round, mode);
        var rounds = host.Package.Rounds;

        await host.DragAsync(host.PointOf(host.Cell(rounds[0].Themes[0])), host.PointOf(host.Cell(rounds[1].Themes[1]), 0.9, 0.9));
        Assert.That(Structure(host), Is.EqualTo("R1:R1T2 R2:R2T1,R2T2,R1T1 R3:R3T1,R3T2"));

        await host.DragAsync(host.PointOf(host.Cell(rounds[2]), 0.3), host.PointOf(host.Cell(rounds[0]), 0.1, 0.2));
        Assert.That(Structure(host), Is.EqualTo("R3:R3T1,R3T2 R1:R1T2 R2:R2T1,R2T2,R1T1"));

        host.Undo();
        host.Undo();
        Assert.That(Structure(host), Is.EqualTo("R1:R1T1,R1T2 R2:R2T1,R2T2 R3:R3T1,R3T2"));
    }

    [AvaloniaTest]
    public async Task Round_IsMoved()
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(3, 2, 2));
        var rounds = host.Package.Rounds;

        await host.DragAsync(host.PointOf(host.Cell(rounds[0])), host.PointOf(host.Cell(rounds[1].Themes[0])), drop: false);
        await host.App.ScreenshotAsync("flat-drag-round");
        host.Window.MouseUp(host.PointOf(host.Cell(rounds[1].Themes[0])), MouseButton.Left);
        await host.LayoutAsync();
        Assert.That(Structure(host), Is.EqualTo("R2:R2T1,R2T2 R1:R1T1,R1T2 R3:R3T1,R3T2"));

        await host.DragAsync(host.PointOf(host.Cell(rounds[2])), host.PointOf(host.Cell(rounds[0])));
        Assert.That(Structure(host), Is.EqualTo("R3:R3T1,R3T2 R2:R2T1,R2T2 R1:R1T1,R1T2"));

        // Below all tiles
        await host.DragAsync(host.PointOf(host.Cell(rounds[0])), new Point(500, 800));
        Assert.That(Structure(host), Is.EqualTo("R2:R2T1,R2T2 R1:R1T1,R1T2 R3:R3T1,R3T2"));
    }

    [AvaloniaTest]
    public async Task RoundName_ShowsRound_DuringDragging()
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(4, 8, 5), FlatScale.Question);
        var strip = host.View.FindDescendant<RoundStrip>()!;
        Assert.That(strip.IsVisible);
        var question = host.Question(0, 0, 0);

        await host.DragAsync(host.PointOf(host.Cell(question)), host.PointOf(strip.Tabs.ElementAt(2)), drop: false);
        var target = host.Package.Rounds[2].Themes[0];
        Assert.That(host.View.FindCell(target), Is.Not.Null, "The round is shown while the question is over its name");
        await host.App.ScreenshotAsync("flat-drag-strip");

        var point = host.PointOf(host.Cell(target.Questions[1]), 0.9);
        host.Window.MouseMove(point, RawInputModifiers.LeftMouseButton);
        host.Window.MouseUp(point, MouseButton.Left);
        await host.LayoutAsync();
        Assert.That(Answers(target), Is.EqualTo(new[] { "R3T1Q1", "R3T1Q2", "R1T1Q1", "R3T1Q3", "R3T1Q4", "R3T1Q5" }));

        // A theme can be dropped on the name
        await host.DragAsync(host.PointOf(host.Cell(target)), host.PointOf(strip.Tabs.ElementAt(0)));
        Assert.That(host.Package.Rounds[0].Themes[^1].Model.Name, Is.EqualTo("R3T1"));

        await host.ClickAsync(strip.Tabs.ElementAt(3));
        Assert.That(host.Document.ActiveNode, Is.EqualTo(host.Package.Rounds[3]));
        Assert.That(strip.Tabs.Single(tab => tab.Classes.Contains("current")).Tag, Is.EqualTo(host.Package.Rounds[3]));
    }

    [AvaloniaTest]
    public async Task Tiles_AreDragged_WithFloatingPanel()
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(1, 2, 3), edit: EditMode.FloatPanel);
        var theme = host.Package.Rounds[0].Themes[1];

        await host.DragAsync(host.PointOf(host.Cell(theme.Questions[2])), host.PointOf(host.Cell(theme.Questions[0]), 0.1));
        Assert.That(Answers(theme), Is.EqualTo(new[] { "R1T2Q3", "R1T2Q1", "R1T2Q2" }));
        Assert.That(host.View.FindDescendant<TextBox>(box => box.Classes.Contains("tileEditor")), Is.Null, "The field is opened only by a click");
        Assert.That(host.View.FindDescendant<FloatingPanel>()!.IsVisible, "The panel appears again after dragging");

        await host.DragAsync(host.PointOf(host.Cell(theme.Questions[2])), host.PointOf(host.Cell(theme.Questions[0]), 0.1), drop: false);
        Assert.That(host.View.FindDescendant<FloatingPanel>()!.IsVisible, Is.False, "The panel must not cover places for the question");
        await host.PressAsync(Key.Escape);
        host.Window.MouseUp(host.PointOf(host.Cell(theme.Questions[0]), 0.1), MouseButton.Left);
        await host.LayoutAsync();
        Assert.That(Answers(theme), Is.EqualTo(new[] { "R1T2Q3", "R1T2Q1", "R1T2Q2" }));
        Assert.That(host.View.FindDescendant<FloatingPanel>()!.IsVisible, "Cancelled dragging returns the panel too");
    }
}
