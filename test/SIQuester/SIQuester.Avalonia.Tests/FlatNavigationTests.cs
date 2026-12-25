using Avalonia.Headless.NUnit;
using Avalonia.Input;
using NUnit.Framework;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Model;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Keyboard and scrolling in the tiles view.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class FlatNavigationTests
{
    private const RawInputModifiers Command = RawInputModifiers.Control; // The headless platform uses the Windows configuration

    [AvaloniaTest]
    public async Task Arrows_MoveSelection_InTable()
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(2, 2, 3));
        host.Package.Rounds[0].Themes[1].Questions.RemoveAt(2);
        await host.ClickAsync(host.Question(0, 0, 2));

        Assert.That(await host.SelectWithAsync(Key.Down), Is.EqualTo("R1T2Q2"), "The nearest question of a short theme");
        Assert.That(await host.SelectWithAsync(Key.Down), Is.EqualTo("R2"));
        Assert.That(await host.SelectWithAsync(Key.Down), Is.EqualTo("R2T1Q3"), "The column must be kept");
        Assert.That(await host.SelectWithAsync(Key.Right), Is.EqualTo("R2T2"), "The next theme");
        Assert.That(await host.SelectWithAsync(Key.Right), Is.EqualTo("R2T2Q1"));
        Assert.That(await host.SelectWithAsync(Key.Left), Is.EqualTo("R2T2"));
        Assert.That(await host.SelectWithAsync(Key.Left), Is.EqualTo("R2T1Q3"));
        Assert.That(await host.SelectWithAsync(Key.Home), Is.EqualTo("R2T1"));
        Assert.That(await host.SelectWithAsync(Key.End), Is.EqualTo("R2T1Q3"));
        Assert.That(await host.SelectWithAsync(Key.Up, Command), Is.EqualTo("Тестовый пакет"));
        Assert.That(await host.SelectWithAsync(Key.Up), Is.EqualTo("Тестовый пакет"), "There is nothing above");
        Assert.That(await host.SelectWithAsync(Key.Down, Command), Is.EqualTo("R2T2Q3"));
        Assert.That(await host.SelectWithAsync(Key.Right), Is.EqualTo("R2T2Q3"));
        Assert.That(host.AreTilesFocused);
    }

    [AvaloniaTest]
    public async Task Arrows_MoveSelection_InList()
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(2, 2, 7), mode: FlatLayoutMode.List);
        host.Package.Rounds[0].Themes[0].Questions.RemoveAt(6);
        host.Package.Rounds[0].Themes[0].Questions.RemoveAt(5);
        await host.ClickAsync(host.Question(0, 0, 1));

        Assert.That(await host.SelectWithAsync(Key.Down), Is.EqualTo("R2"), "The neighbour theme is longer, but the selection must not jump to it");
        Assert.That(await host.SelectWithAsync(Key.Down), Is.EqualTo("R2T1"));
        Assert.That(await host.SelectWithAsync(Key.Down), Is.EqualTo("R2T1Q2"));
        Assert.That(await host.SelectWithAsync(Key.Down), Is.EqualTo("R2T1Q7"));
        Assert.That(await host.SelectWithAsync(Key.Right), Is.EqualTo("R2T2Q6"), "The next tile of the same line");
    }

    [AvaloniaTest]
    public async Task Arrows_MoveSelection_BetweenRoundCards()
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(2, 3, 1), FlatScale.Round);
        await host.ClickAsync(host.Package.Rounds[0].Themes[1]);

        Assert.That(await host.SelectWithAsync(Key.Right), Is.EqualTo("R2T2"));
        Assert.That(await host.SelectWithAsync(Key.Down), Is.EqualTo("R2T3"));
        Assert.That(await host.SelectWithAsync(Key.Up), Is.EqualTo("R2T2"));
        Assert.That(await host.SelectWithAsync(Key.Up), Is.EqualTo("R2T1"));
        Assert.That(await host.SelectWithAsync(Key.Up), Is.EqualTo("R2"));
        Assert.That(await host.SelectWithAsync(Key.Left), Is.EqualTo("R1"));
    }

    [AvaloniaTest]
    public async Task CommandPlusAndMinus_ChangeScale()
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(1, 2, 3), edit: EditMode.FixedPanel);
        await host.ClickAsync(host.Question(0, 0, 1));

        await host.PressAsync(Key.OemPlus, Command);
        Assert.That(AppSettings.Default.FlatScale, Is.EqualTo(FlatScale.Question));
        await host.PressAsync(Key.OemPlus, Command);
        Assert.That(AppSettings.Default.FlatScale, Is.EqualTo(FlatScale.Question), "It is the largest scale");
        await host.PressAsync(Key.OemMinus, Command);
        await host.PressAsync(Key.OemPlus, Command | RawInputModifiers.Shift);
        Assert.That(AppSettings.Default.FlatScale, Is.EqualTo(FlatScale.Question), "The plus sign is typed with Shift");
        Assert.That(host.AreTilesFocused);

        // The scale can be changed while a field is being edited
        await host.PressAsync(Key.Enter);
        await host.PressAsync(Key.OemMinus, Command);
        await host.PressAsync(Key.OemMinus, Command);
        await host.PressAsync(Key.OemMinus, Command);
        Assert.That(AppSettings.Default.FlatScale, Is.EqualTo(FlatScale.Round));
        Assert.That(host.AreTilesFocused, Is.False);
        Assert.That(host.Document.ActiveNode, Is.EqualTo(host.Question(0, 0, 1)));
    }

    [AvaloniaTest]
    public async Task Navigation_ScrollsToNode([Values(FlatScale.Theme, FlatScale.Question)] FlatScale scale, [Values] FlatLayoutMode mode)
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(6, 12, 9), scale, mode);

        foreach (var question in new[] { host.Question(5, 11, 8), host.Question(0, 0, 0), host.Question(2, 6, 7), host.Question(2, 6, 0) })
        {
            host.Document.Navigate.Execute(question);
            await host.App.WaitAsync(() => host.Document.ActiveNode == question);
            await host.LayoutAsync();

            var cell = host.View.FindCell(question);
            Assert.That(cell, Is.Not.Null, question.Right[0]);
            var hit = host.Window.InputHitTest(host.PointOf(cell!)) as Avalonia.Visual;
            Assert.That(Mac.Helpers.ControlExtensions.FindAncestor<Views.Flat.FlatCellView>(hit)?.Node, Is.EqualTo(question), $"{question.Right[0]} must be completely visible");
        }

        await host.App.ScreenshotAsync($"flat-scrolled-{scale}-{mode}".ToLowerInvariant());
    }
}
