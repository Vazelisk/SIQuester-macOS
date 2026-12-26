using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.VisualTree;
using NUnit.Framework;
using SIPackages.Core;
using SIQuester.Mac.Controls;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views.Editors;
using SIQuester.Mac.Views.Sidebar;
using SIQuester.Mac.Views.Tree;
using SIQuester.Model;
using SIQuester.ViewModel;
using System.Reflection;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Input which is processed only on macOS.
/// </summary>
internal sealed class MacInputTests
{
    [AvaloniaTest]
    public async Task ControlClick_OpensContextMenus()
    {
        using var input = Register();
        using var host = await TreeHost.StartAsync(TestEnvironment.CopyPackage(TestEnvironment.DemoPackage));
        var question = host.Package.Rounds
            .SelectMany(round => round.Themes)
            .SelectMany(theme => theme.Questions)
            .First(item => NodeCommands.GetBody(item)?.Any(content => content.Model.Type == ContentTypes.Image) == true);

        question.IsExpanded = question.OwnerTheme!.IsExpanded = question.OwnerTheme.OwnerRound!.IsExpanded = true;
        host.Document.Navigate.Execute(question);
        await host.LayoutAsync(300);

        // Row of the tree
        await ControlClickAsync(host, host.GetEmptyPoint(question.OwnerTheme));
        Assert.That(host.App.Window.GetMenuItem("Удалить тему"), Is.Not.Null);
        Assert.That(host.Document.ActiveNode, Is.SameAs(question.OwnerTheme));
        await CloseMenuAsync(host);

        // Picture of a question
        var picture = host.GetView(question).GetVisualDescendants().OfType<ContentItemView>().First(view => view.Item.Model.Type == ContentTypes.Image);
        await ControlClickAsync(host, host.GetPoint(picture));
        Assert.That(host.App.Window.GetMenuItem("Посмотреть"), Is.Not.Null);
        Assert.That(picture.IsSelected, Is.True);
        await CloseMenuAsync(host);

        // File in the side panel: the file under the pointer is selected
        host.Document.SideIndex = 2;
        host.Document.IsSideOpened = true;
        await host.LayoutAsync(300);
        var files = host.App.Window.FindDescendant<MediaStorageView>()!;
        var row = files.list.ContainerFromIndex(3)!;
        await ControlClickAsync(host, host.GetPoint(row));
        Assert.That(files.list.SelectedIndex, Is.EqualTo(3));
        Assert.That(files.list.ContextFlyout!.IsOpen, Is.True);
        await CloseMenuAsync(host);

        // Tile
        AppSettings.Default.View = ViewMode.Flat;
        await host.LayoutAsync(300);
        var tiles = FlatHost.FindView(host.App, host.Document);
        await ControlClickAsync(host, host.GetPoint(tiles.FindCell(question)!));
        Assert.That(tiles.TileMenu!.IsOpen, Is.True);
        await CloseMenuAsync(host);
        AppSettings.Default.View = ViewMode.TreeFull;
        await host.LayoutAsync(300);

        // Usual clicks are not changed
        await host.SelectAsync(question);
        Assert.That(host.App.Window.GetMenuItem("Удалить вопрос"), Is.Null);
        Assert.That(host.Document.ActiveNode, Is.SameAs(question));
    }

    [AvaloniaTest]
    public async Task Emoji_IsInserted_AfterPanelHasTakenFocus()
    {
        using var input = Register();
        using var host = await TreeHost.StartAsync(TestEnvironment.CopyPackage(TestEnvironment.DemoPackage));
        var question = host.Package.Rounds[0].Themes[0].Questions[0];
        question.IsExpanded = question.OwnerTheme!.IsExpanded = question.OwnerTheme.OwnerRound!.IsExpanded = true;
        await host.LayoutAsync(300);

        var field = host.Find<TextListEditor>(question).FindDescendant<TextBox>()!;
        field.Text = "Ответ";
        await host.LayoutAsync();
        await host.ClickAsync(host.GetPoint(field));
        Assert.That(host.Focused, Is.SameAs(field));
        field.CaretIndex = 2;

        // The opened panel makes the window inactive, and the window loses the focus
        Deactivate(host.App.Window);
        Assert.That((host.App.Window.IsActive, host.Focused), Is.EqualTo((false, (IInputElement?)null)));
        host.App.Window.KeyTextInput("😀");
        Notify(host.App.Window, "Activated");

        Assert.That(field.Text, Is.EqualTo("От😀вет"));
        Assert.That(host.Focused, Is.SameAs(field));
    }

    [AvaloniaTest]
    public async Task CommandWithArrow_MovesCaret_ToEdgesOfText()
    {
        using var input = Register();
        using var host = await AppHost.StartAsync();
        var field = new TextBox { AcceptsReturn = true, Text = "Первая\nВторая\nТретья" };
        var window = new Window { Content = field, Width = 300, Height = 200 };
        window.Show();
        field.Focus();
        field.CaretIndex = 10;

        window.KeyPress(Key.Down, RawInputModifiers.Control, PhysicalKey.None, null);
        Assert.That(field.CaretIndex, Is.EqualTo(field.Text.Length));

        window.KeyPress(Key.Up, RawInputModifiers.Control, PhysicalKey.None, null);
        Assert.That(field.CaretIndex, Is.Zero);

        field.CaretIndex = 6;
        window.KeyPress(Key.Down, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.None, null);
        Assert.That(field.SelectedText, Is.EqualTo("\nВторая\nТретья"));
        window.Close();
    }

    /// <summary>
    /// Arrows move between answers. Together with Command, Option or Shift they act only inside the field.
    /// </summary>
    [AvaloniaTest]
    public async Task ArrowWithModifier_DoesNotLeaveAnswer()
    {
        using var host = await TreeHost.StartAsync(TestPackages.CreateSimple(1, 1, 1));
        var question = host.Package.Rounds[0].Themes[0].Questions[0];
        question.OwnerTheme!.OwnerRound!.IsExpanded = question.OwnerTheme.IsExpanded = question.IsExpanded = true;
        question.Right.Add("Второй ответ");
        await host.LayoutAsync(300);
        var fields = host.Find<TextListEditor>(question).GetVisualDescendants().OfType<TextBox>().ToArray();

        foreach (var modifiers in new[] { RawInputModifiers.Control, RawInputModifiers.Alt, RawInputModifiers.Shift, RawInputModifiers.None })
        {
            var isLeft = modifiers == RawInputModifiers.None;

            fields[1].Focus();
            await host.LayoutAsync();
            fields[1].CaretIndex = 0;
            await host.PressAsync(Key.Left, modifiers);
            Assert.That(host.Focused, Is.SameAs(fields[isLeft ? 0 : 1]), $"{modifiers} Left");

            fields[0].Focus();
            await host.LayoutAsync();
            fields[0].CaretIndex = fields[0].Text!.Length;
            await host.PressAsync(Key.Right, modifiers);
            Assert.That(host.Focused, Is.SameAs(fields[isLeft ? 1 : 0]), $"{modifiers} Right");
        }
    }

    /// <summary>
    /// Turns the input of macOS on until the end of the test.
    /// </summary>
    /// <summary>
    /// A web page with the focus (the game board, the player of media files) gets all keys first, so the system menu does not see its shortcuts.
    /// </summary>
    [AvaloniaTest]
    public async Task ShortcutsOfMenu_WorkInsideOfWebPage()
    {
        using var input = Register();
        using var host = await AppHost.StartAsync(TestPackages.CreateSimple());
        var page = new NativeWebView { Width = 10, Height = 10 };
        host.Window.FindDescendant<Panel>()!.Children.Add(page);
        await host.LayoutAsync();

        Assert.That(await PressAsync(Key.OemComma, PlatformKeys.CommandModifier), Is.True);
        Assert.That(host.Main.DocList.Last(), Is.InstanceOf<SettingsViewModel>(), "Menu with the application name");

        Assert.That(await PressAsync(Key.W, PlatformKeys.CommandModifier), Is.True);
        Assert.That(host.Main.DocList, Has.Count.EqualTo(1), "Menu of the main window");

        // Everything else belongs to the page
        Assert.That(await PressAsync(Key.W, KeyModifiers.None), Is.False);
        Assert.That(await PressAsync(Key.J, PlatformKeys.CommandModifier), Is.False);
        Assert.That(host.Main.DocList, Has.Count.EqualTo(1));

        async Task<bool> PressAsync(Key key, KeyModifiers modifiers)
        {
            var e = new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Source = page, Key = key, KeyModifiers = modifiers };
            page.RaiseEvent(e);
            await host.LayoutAsync(200);
            return e.Handled;
        }
    }

    internal static IDisposable Register() => MacInput.Register(Application.Current!.PlatformSettings!.HotkeyConfiguration);

    private static async Task ControlClickAsync(TreeHost host, Point point)
    {
        var window = host.App.Window;
        window.MouseMove(point, RawInputModifiers.Control);
        window.MouseDown(point, MouseButton.Left, RawInputModifiers.Control);
        window.MouseUp(point, MouseButton.Left, RawInputModifiers.Control);
        await host.LayoutAsync(200);
    }

    private static async Task CloseMenuAsync(TreeHost host)
    {
        await host.PressAsync(Key.Escape);
        await host.LayoutAsync(200);
    }

    /// <summary>
    /// Another application or a system panel gets the keyboard.
    /// </summary>
    private static void Deactivate(Window window)
    {
        Notify(window, "Deactivated");
        Notify(window, "LostFocus");
    }

    /// <summary>
    /// Reports a change to the window in the same way as the native part of Avalonia.
    /// </summary>
    private static void Notify(Window window, string eventName)
    {
        const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        var implementation = typeof(TopLevel).GetProperty("PlatformImpl", flags)!.GetValue(window)!;
        (implementation.GetType().GetProperty(eventName, flags)!.GetValue(implementation) as Action)?.Invoke();
    }
}
