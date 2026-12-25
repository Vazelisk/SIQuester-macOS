using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using NUnit.Framework;
using SIPackages.Core;
using SIQuester.Mac.Controls;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views.Flat;
using SIQuester.Model;
using static SIQuester.Mac.Tests.FlatHost;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Editing right near the tiles: the floating panel and the field over a tile.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class FlatFloatingPanelTests
{
    private static TextBox? InlineField(FlatHost host) => host.View.FindDescendant<TextBox>(box => box.Classes.Contains("tileEditor"));

    [AvaloniaTest]
    public async Task FloatingPanel_ShowsAllFields_WhenFieldIsAdded()
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(1, 1, 1), edit: EditMode.FloatPanel);
        await host.ClickAsync(host.Question(0, 0, 0));
        await host.PressAsync(Key.Escape);
        var floating = Find<FloatingPanel>(host.View);

        try
        {
            // Cmd+Enter adds one more text to the question
            await host.PressAsync(Key.Enter, RawInputModifiers.Control);
            await host.LayoutAsync();
            Assert.That(floating.IsExpanded);
            Assert.That(floating.Editors.IsKeyboardFocusWithin);
            await host.TypeAsync("Ещё текст");
            await host.PressAsync(Key.Escape);
            Assert.That(host.Question(0, 0, 0).Model.GetContent().Select(item => item.Value), Is.EqualTo(new[] { "Вопрос 1-1-1", "Ещё текст" }));
            Assert.That(host.AreTilesFocused);
        }
        finally
        {
            floating.SetExpanded(false);
        }
    }

    /// <summary>
    /// Every package has its own panel. After one of them had been collapsed, another one showed an empty frame, and its arrow did nothing.
    /// </summary>
    [AvaloniaTest]
    public async Task PanelsOfTwoPackages_DoNotAffectEachOther()
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(1, 2, 3), edit: EditMode.FloatPanel, width: 1000, height: 700);
        await host.ClickAsync(host.Question(0, 0, 0));
        await host.PressAsync(Key.Escape); // The price is not edited
        await host.ClickAsync(FindButton(host.View, "Показать все поля"));
        var first = Find<FloatingPanel>(host.View);

        host.App.Main.Open.Execute(TestPackages.CreateSimple(1, 2, 3));
        await host.App.WaitAsync(() => host.App.Main.ActiveDocument is { } opened && opened != host.Document);
        await host.LayoutAsync(200);
        var other = FindView(host.App, host.App.Document);
        await host.ClickAsync(other.FindCell(host.App.Document.Package.Rounds[0].Themes[0].Questions[0])!);
        await host.ClickAsync(FindButton(other, "Скрыть остальные поля")); // The last choice is used for a new package

        host.Window.Activate(host.Document);
        await host.LayoutAsync(200);
        await host.ClickAsync(host.Question(0, 0, 1));
        await host.App.ScreenshotAsync("flat-floating-two-packages");
        Assert.That((first.IsExpanded, first.Editors.IsEffectivelyVisible, first.Editors.Node), Is.EqualTo((true, true, host.Question(0, 0, 1))));

        await host.ClickAsync(FindButton(host.View, "Скрыть остальные поля"));
        Assert.That((first.IsExpanded, first.Editors.IsEffectivelyVisible), Is.EqualTo((false, false)));
    }

    [AvaloniaTest]
    public async Task FloatingPanel_ChangesType_AndField_ChangesPrice()
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(2, 2, 3), edit: EditMode.FloatPanel);
        var question = host.Question(0, 1, 1);

        await host.ClickAsync(question);
        Assert.That(InlineField(host)?.Text, Is.EqualTo("200"));
        Assert.That(host.FocusedElement, Is.EqualTo(InlineField(host)));

        Assert.That(InlineField(host)!.FontSize, Is.EqualTo(13), "The field looks like the tile");

        await host.TypeAsync("250");
        Assert.That(question.Model.Price, Is.EqualTo(200), "Typing must not create undo steps");
        await host.PressAsync(Key.Enter);
        Assert.That(question.Model.Price, Is.EqualTo(250));
        Assert.That(InlineField(host), Is.Null);
        Assert.That(host.AreTilesFocused);

        var floating = Find<FloatingPanel>(host.View);
        Find<OptionPicker>(floating).SelectedIndex = 2;
        await host.LayoutAsync();
        Assert.That(question.TypeName, Is.EqualTo(QuestionTypes.Stake));
        await host.App.ScreenshotAsync("flat-floating");

        await host.PressAsync(Key.F2);
        await host.TypeAsync("999");
        await host.PressAsync(Key.Escape);
        Assert.That(question.Model.Price, Is.EqualTo(250), "Escape cancels typing");

        host.Undo();
        host.Undo();
        Assert.That((question.Model.Price, question.TypeName), Is.EqualTo((200, "")));
        Assert.That(host.Document.OperationsManager.Undo.CanBeExecuted, Is.False);
    }

    [AvaloniaTest]
    public async Task InlineField_IsUsedForNames_AndTab_GoesToNextTile()
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(1, 2, 2), edit: EditMode.FloatPanel);
        var themes = host.Package.Rounds[0].Themes;

        await host.ClickAsync(themes[0]);
        await host.TypeAsync("Кино");
        await host.PressAsync(Key.Tab);
        Assert.That(themes[0].Model.Name, Is.EqualTo("Кино"));
        Assert.That(host.Document.ActiveNode, Is.EqualTo(themes[0].Questions[0]));

        await host.TypeAsync("10");
        await host.PressAsync(Key.Tab);
        await host.TypeAsync("20");
        await host.PressAsync(Key.Tab);
        Assert.That(themes[0].Questions.Select(question => question.Model.Price), Is.EqualTo(new[] { 10, 20 }));
        Assert.That(InlineField(host)?.Text, Is.EqualTo("R1T2"));

        await host.PressAsync(Key.Tab, RawInputModifiers.Shift);
        Assert.That(InlineField(host)?.Text, Is.EqualTo("20"));

        // Arrows finish editing and select the next tile
        await host.TypeAsync("30");
        await host.PressAsync(Key.Down);
        Assert.That(themes[0].Questions[1].Model.Price, Is.EqualTo(30));
        Assert.That(host.Document.ActiveNode, Is.EqualTo(themes[1].Questions[1]));
        Assert.That(InlineField(host), Is.Null);

        // Names of rounds and the package are edited on request
        await host.ClickAsync(host.Package.Rounds[0]);
        Assert.That(InlineField(host), Is.Null);
        await host.ClickAsync(host.Cell(host.Package.Rounds[0]), count: 2);
        Assert.That(InlineField(host)?.Text, Is.EqualTo("R1"));
        await host.TypeAsync("Первый");
        await host.ClickAsync(themes[1]);
        Assert.That(host.Package.Rounds[0].Model.Name, Is.EqualTo("Первый"), "The text is written when another tile is clicked");
        Assert.That(themes[1].Model.Name, Is.EqualTo("R1T2"));
    }

    [AvaloniaTest]
    public async Task Undo_WorksInsideField()
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(1, 1, 3), edit: EditMode.FloatPanel);
        await host.ClickAsync(host.Question(0, 0, 0));
        await host.TypeAsync("150");

        // A click opens the field of another question at once, but the last change of the package must be undone
        await host.ClickAsync(host.Question(0, 0, 1));
        Assert.That(InlineField(host)?.Text, Is.EqualTo("200"));
        await host.PressAsync(Key.Z, RawInputModifiers.Control);
        Assert.That(host.Question(0, 0, 0).Model.Price, Is.EqualTo(100));

        // The typed text is a change too
        await host.TypeAsync("250");
        await host.PressAsync(Key.Z, RawInputModifiers.Control);
        Assert.That(host.Question(0, 0, 1).Model.Price, Is.EqualTo(200));
        Assert.That(InlineField(host)?.Text, Is.EqualTo("200"));
        await host.PressAsync(Key.Z, RawInputModifiers.Control | RawInputModifiers.Shift);
        Assert.That(host.Question(0, 0, 1).Model.Price, Is.EqualTo(250));
    }

    [AvaloniaTest]
    public async Task Field_FollowsSelection_ChangedByCommands()
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(1, 1, 3), edit: EditMode.FloatPanel);
        await host.ClickAsync(host.Question(0, 0, 0));
        await host.TypeAsync("150");
        await host.PressAsync(Key.Right, RawInputModifiers.Control | RawInputModifiers.Alt);
        Assert.That(host.Question(0, 0, 0).Model.Price, Is.EqualTo(150));
        Assert.That(InlineField(host)?.Text, Is.EqualTo("200"), "Prices can be typed one after another");
        Assert.That(host.FocusedElement, Is.EqualTo(InlineField(host)));

        // Search and links of other panels select a tile while the field is opened
        host.Document.Navigate.Execute(host.Question(0, 0, 2));
        await host.LayoutAsync();
        Assert.That(InlineField(host), Is.Null);
        Assert.That(host.AreTilesFocused, "The keyboard must work further");
    }

    [AvaloniaTest]
    public async Task FloatingPanel_ShowsAllFields_OnDemand()
    {
        using var host = await FlatHost.StartAsync(edit: EditMode.FloatPanel);
        await host.ClickAsync(host.Question(0, 1, 2));
        await host.PressAsync(Key.Escape);
        var floating = Find<FloatingPanel>(host.View);

        try
        {
            await host.ClickAsync(FindButton(floating, "Показать все поля"));
            Assert.That(floating.Editors.Node, Is.EqualTo(host.Question(0, 1, 2)));
            Assert.That(new Rect(host.View.Bounds.Size).Contains(new Rect(floating.TranslatePoint(default, host.View)!.Value, floating.Bounds.Size)), "The panel must be visible completely");
            await host.App.ScreenshotAsync("flat-floating-all");

            host.View.FocusTiles();
            await host.PressAsync(Key.Up);
            Assert.That(floating.Editors.Node, Is.EqualTo(host.Question(0, 0, 2)));

            await host.ClickAsync(host.Package.Rounds[1].Themes[2]);
            await host.PressAsync(Key.Escape);
            await host.App.ScreenshotAsync("flat-floating-theme");
            Assert.That(MainField(floating).Text, Is.EqualTo("Тема 3"));

            await host.ClickAsync(FindButton(floating, "Скрыть остальные поля"));
            Assert.That(floating.Editors.Node, Is.Null);
        }
        finally
        {
            floating.SetExpanded(false);
        }
    }

    /// <summary>
    /// The package is selected when it is opened, but its panel must not prevent adding a theme to the first round.
    /// </summary>
    [AvaloniaTest]
    public async Task PanelOfTitle_DoesNotCoverButtons([Values(FlatScale.Theme, FlatScale.Question)] FlatScale scale, [Values] FlatLayoutMode mode)
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(2, 1, 2), scale, mode, EditMode.FloatPanel);
        var user = new TestUser(host.App);
        var round = host.Package.Rounds[0];
        Assert.That(Find<FloatingPanel>(host.View).IsEffectivelyVisible);

        await user.ClickAsync(host.View.FindDescendant<AddCellView>(cell => cell.Node == round)!);
        Assert.That(round.Themes, Has.Count.EqualTo(2));

        await user.PressAsync(Key.Escape);
        await user.ClickAsync(host.Cell(round));
        await user.ClickAsync(host.View.FindDescendant<AddCellView>(cell => cell.Node == host.Package)!);
        Assert.That(host.Package.Rounds, Has.Count.EqualTo(3));
    }

    [AvaloniaTest]
    public async Task EmptyQuestion_HasNoPriceField()
    {
        using var host = await FlatHost.StartAsync(edit: EditMode.FloatPanel);
        var question = host.Question(0, 0, 8);
        await host.ClickAsync(question);
        Assert.That(InlineField(host), Is.Null);
        Assert.That(host.AreTilesFocused);

        await host.ClickAsync(FindButton(Find<FloatingPanel>(host.View), "Сделать непустым"));
        Assert.That(question.Model.Price, Is.EqualTo(900));
        Assert.That(host.App.Messages, Is.Empty);
    }

    [AvaloniaTest]
    public async Task FloatingPanel_FollowsScrolling()
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(6, 12, 5), edit: EditMode.FloatPanel);
        await host.ClickAsync(host.Question(0, 5, 1));
        var floating = Find<FloatingPanel>(host.View);
        var top = Canvas.GetTop(floating);

        var scroller = host.View.FindDescendant<ScrollViewer>(viewer => viewer.Name == "scroller")!;
        scroller.Offset = new Vector(0, 60);
        await host.LayoutAsync();
        Assert.That(Canvas.GetTop(floating), Is.EqualTo(top - 60).Within(1));
        Assert.That(InlineField(host), Is.Not.Null);

        scroller.Offset = new Vector(0, 900);
        await host.LayoutAsync();
        Assert.That(floating.IsVisible, Is.False);
        Assert.That(InlineField(host), Is.Null, "The field must not stay over other tiles");
    }
}
