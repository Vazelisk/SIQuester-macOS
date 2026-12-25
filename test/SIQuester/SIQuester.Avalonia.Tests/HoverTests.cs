using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;
using NUnit.Framework;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Model;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Nothing covers the controls under the pointer, hints can be read.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class HoverTests
{
    [AvaloniaTest]
    public async Task Tabs_AreSelectedByMouse_WhenTheyDoNotFit()
    {
        using var host = await AppHost.StartAsync(TestPackages.CreateSimple(), 760, 600);

        for (var i = 1; i < 8; i++)
        {
            host.Main.Open.Execute(TestEnvironment.CopyPackage(TestPackages.CreateSimple(), $"Пакет {i}.siq"));
            await host.WaitAsync(() => host.Main.DocList.OfType<QDocument>().Count() == i + 1);
        }

        await host.LayoutAsync(300);
        var user = new TestUser(host);
        var tabs = host.Window.FindDescendant<ListBox>(list => list.Name == "tabs")!;
        var visible = tabs.GetVisualDescendants().OfType<ListBoxItem>().Where(item => user.GetPoint(item, 0).X > 20 && user.GetPoint(item, 1).X < 740).ToArray();
        Assert.That(visible, Has.Length.GreaterThan(3));
        await host.ScreenshotAsync("tabs-many");

        foreach (var tab in visible)
        {
            // People look at the name before they click it
            host.Window.MouseMove(user.GetPoint(tab));
            await host.LayoutAsync(700);
            await host.ScreenshotAsync("tabs-many-hover");
            await user.ClickAsync(user.GetPoint(tab));
            Assert.That(host.Main.ActiveDocument, Is.EqualTo(tab.DataContext));
            await host.LayoutAsync(600);
        }

        // The first tabs are reached by the wheel
        var scroller = tabs.FindAncestorOfType<ScrollViewer>()!;
        Assert.That(scroller.Offset.X, Is.GreaterThan(0));
        host.Window.MouseWheel(user.GetPoint(visible[1]), new Vector(0, 20));
        await host.LayoutAsync(300);
        Assert.That(scroller.Offset.X, Is.Zero);
    }

    [AvaloniaTest]
    public async Task HeaderMenus_AreUnderTheirButtons([Values("importButton", "wizardButton")] string name)
    {
        using var host = await AppHost.StartAsync();
        var user = new TestUser(host);
        var button = host.Window.FindDescendant<Button>(item => item.Name == name)!;
        await user.ClickAsync(button);
        await host.LayoutAsync(400);
        await host.ScreenshotAsync($"header-{name}");

        var menu = host.Window.GetVisualDescendants().OfType<MenuFlyoutPresenter>().Single(item => item.IsEffectivelyVisible);
        Assert.That(user.GetPoint(menu, 0).X, Is.EqualTo(user.GetPoint(button, 0).X).Within(6));
    }

    [AvaloniaTest]
    public async Task ToolTips_AreNotShown_DuringDragging()
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(2, 2, 3));
        await host.DragAsync(host.PointOf(host.Cell(host.Question(0, 0, 1))), host.PointOf(host.Cell(host.Question(1, 1, 0))), drop: false);
        await host.LayoutAsync(1200);
        await host.App.ScreenshotAsync("drag-without-tips");
        Assert.That(host.Window.GetVisualDescendants().OfType<ToolTip>().Where(tip => tip.IsEffectivelyVisible), Is.Empty);

        await host.PressAsync(Key.Escape);
        host.Window.MouseMove(host.PointOf(host.Cell(host.Question(0, 1, 1))));
        await host.LayoutAsync(1200);
        Assert.That(host.Window.GetVisualDescendants().OfType<ToolTip>().Where(tip => tip.IsEffectivelyVisible), Is.Not.Empty, "Hints work again");
    }

    /// <summary>
    /// The framework does not open tooltips in modal windows on macOS. The huge delay imitates it.
    /// </summary>
    [AvaloniaTest]
    public async Task ToolTips_AreShown_InModalWindows([Values] bool isFrameworkBroken)
    {
        using var host = await AppHost.StartAsync();
        var buttons = Enumerable.Range(1, 2).Select(number => new Button { Content = $"Кнопка {number}", Width = 200, Height = 60, [ToolTip.TipProperty] = $"Подсказка {number}" }).ToArray();
        var panel = new StackPanel { Spacing = 20 };
        panel.Children.AddRange(buttons);
        var window = new Window { Content = panel, Width = 300, Height = 300 };
        var openings = 0;

        foreach (var button in buttons)
        {
            ToolTip.AddToolTipOpeningHandler(button, (_, _) => openings++);

            if (isFrameworkBroken)
            {
                ToolTip.SetShowDelay(button, 100_000);
                ToolTip.SetBetweenShowDelay(button, -1);
            }
        }

        var closing = window.ShowModalAsync(host.Window);
        await host.LayoutAsync();

        async Task<(bool, bool)> MoveAsync(Visual? target)
        {
            window.MouseMove(target?.TranslatePoint(new Point(100, 30), window) ?? new Point(150, 290));
            await host.LayoutAsync(900);
            return (ToolTip.GetIsOpen(buttons[0]), ToolTip.GetIsOpen(buttons[1]));
        }

        Assert.That(await MoveAsync(buttons[0]), Is.EqualTo((true, false)));
        await host.ScreenshotAsync($"modal-tip-{isFrameworkBroken}", window);
        Assert.That(await MoveAsync(buttons[1]), Is.EqualTo((false, true)));
        Assert.That(await MoveAsync(null), Is.EqualTo((false, false)));
        Assert.That(openings, Is.EqualTo(2));

        // A pressed button does not show its hint until the pointer returns
        Assert.That(await MoveAsync(buttons[0]), Is.EqualTo((true, false)));
        var point = buttons[0].TranslatePoint(new Point(100, 30), window)!.Value;
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
        window.MouseMove(point + new Point(1, 1));
        await host.LayoutAsync(900);
        Assert.That(ToolTip.GetIsOpen(buttons[0]), Is.False);
        Assert.That(openings, Is.EqualTo(3));

        // The window is closed while the hint is visible
        Assert.That(await MoveAsync(buttons[1]), Is.EqualTo((false, true)));
        window.Close();
        await closing;
        await host.LayoutAsync(900);
        Assert.That(ToolTip.GetIsOpen(buttons[1]), Is.False);
        Assert.That(openings, Is.EqualTo(4));
    }

    [AvaloniaTest]
    public async Task ToolTipOfSelectedTile_IsReadable([Values] ThemeOption theme)
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(), theme: theme);
        var cell = host.Cell(host.Question(0, 0, 1));
        await host.ClickAsync(cell);
        ToolTip.SetIsOpen(cell, true);
        await host.LayoutAsync(300);
        await host.App.ScreenshotAsync($"tile-tip-{theme}");

        var price = ((Control)ToolTip.GetTip(cell)!).GetSelfAndVisualDescendants().OfType<TextBlock>().Single(text => text.Classes.Contains("price"));
        Assert.That(Contrast.Get(price.Foreground, price.FindAncestorOfType<ToolTip>()!.Background), Is.GreaterThanOrEqualTo(Contrast.Text));

        var shownPrice = cell.GetVisualDescendants().OfType<TextBlock>().First(text => text.Classes.Contains("price"));
        Assert.That(Contrast.Get(shownPrice.Foreground, cell.Background), Is.GreaterThanOrEqualTo(Contrast.Text));
    }

    [AvaloniaTest]
    public async Task PriceEditedInTile_IsReadable([Values] ThemeOption theme)
    {
        // The question with a stake has a coloured price. The whole price is selected when editing starts
        using var host = await FlatHost.StartAsync(edit: EditMode.FloatPanel, theme: theme);
        await host.ClickAsync(host.Question(0, 0, 1));
        await host.LayoutAsync(300);
        await host.App.ScreenshotAsync($"tile-editor-{theme}");

        var editor = host.View.FindDescendant<TextBox>(box => box.Classes.Contains("tileEditor"))!;
        Assert.That(editor.SelectedText, Is.EqualTo("200"));
        Assert.That(Contrast.Get(editor.SelectionForegroundBrush ?? editor.Foreground, editor.SelectionBrush), Is.GreaterThanOrEqualTo(Contrast.Text));
    }
}
