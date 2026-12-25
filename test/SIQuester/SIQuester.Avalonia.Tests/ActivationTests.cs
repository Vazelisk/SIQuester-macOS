using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using NUnit.Framework;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views.Editors;
using SIQuester.Model;
using System.Reflection;

namespace SIQuester.Mac.Tests;

/// <summary>
/// The user switches to another application and returns: the author of a package copies texts from a browser all the time.
/// </summary>
internal sealed class ActivationTests
{
    /// <summary>
    /// Backspace must delete a letter and not the theme.
    /// </summary>
    [AvaloniaTest]
    public async Task FieldOverTile_IsKept_WhenAnotherApplicationIsOpened()
    {
        using var host = await FlatHost.StartAsync(edit: EditMode.FloatPanel);
        var theme = host.Package.Rounds[0].Themes[0];
        await host.ClickAsync(host.Cell(theme), count: 2);
        var field = host.Window.FocusManager!.GetFocusedElement() as TextBox;
        Assert.That(field?.Text, Is.EqualTo("Вопросы разных типов"));

        field!.SelectAll();
        await host.TypeAsync("Фильмыы");
        Deactivate(host.Window);
        await host.LayoutAsync(200);
        Assert.That(theme.Model.Name, Is.EqualTo("Фильмыы"), "The typed text is already written");

        Notify(host.Window, "Activated");
        await host.LayoutAsync(200);
        Assert.That(host.Window.FocusManager.GetFocusedElement(), Is.SameAs(field));

        await host.PressAsync(Key.Back);
        await host.PressAsync(Key.Enter);
        Assert.That(host.Package.Rounds[0].Themes[0], Is.SameAs(theme), "The theme has not been deleted");
        Assert.That(theme.Model.Name, Is.EqualTo("Фильмы"));
    }

    /// <summary>
    /// An empty comment is not kept in the package, so its field disappears after editing. It must wait for the copied text.
    /// </summary>
    [AvaloniaTest]
    public async Task FieldOfNewComment_IsKept_WhenAnotherApplicationIsOpened()
    {
        using var host = await TreeHost.StartAsync(TestPackages.CreateSimple(1, 1, 3));
        var question = host.Package.Rounds[0].Themes[0].Questions[1];
        question.OwnerTheme!.OwnerRound!.IsExpanded = question.OwnerTheme.IsExpanded = question.IsExpanded = true;
        await host.LayoutAsync(300);

        question.AddComments.Execute(null);
        await host.LayoutAsync(300);
        var field = host.Focused as CommitTextBox;
        Assert.That(field?.Text, Is.Empty);

        Deactivate(host.App.Window);
        await host.LayoutAsync(200);
        Notify(host.App.Window, "Activated");
        await host.LayoutAsync(200);
        Assert.That(host.Focused, Is.SameAs(field));

        host.Type("Режиссёр снялся в эпизоде");
        await host.PressAsync(Key.Escape);
        Assert.That(question.Info.Comments.Text, Is.EqualTo("Режиссёр снялся в эпизоде"));

        // A field which has been left empty still disappears
        question.OwnerTheme.AddComments.Execute(null);
        await host.LayoutAsync(300);
        field = host.Focused as CommitTextBox;
        Assert.That(field?.Text, Is.Empty);
        await host.PressAsync(Key.Escape);
        await host.LayoutAsync(200);
        Assert.That(field!.IsAttachedToVisualTree(), Is.False);
    }

    /// <summary>
    /// The author selects a text, copies another one in a browser and pastes it. The old text must be replaced.
    /// </summary>
    [AvaloniaTest]
    public async Task SelectedText_IsReplaced_ByTextFromAnotherApplication()
    {
        using var host = await TreeHost.StartAsync(TestPackages.CreateSimple(1, 1, 3));
        var theme = host.Package.Rounds[0].Themes[0];
        theme.OwnerRound!.IsExpanded = true;
        await host.LayoutAsync(300);
        var window = host.App.Window;
        var field = window.GetVisualDescendants().OfType<TextBox>().First(box => box.IsEffectivelyVisible && box.Text == theme.Model.Name);
        theme.Model.Name = "Фильмы 2010 года";
        await new TestUser(host.App).ClickAsync(field);
        (field.SelectionStart, field.SelectionEnd) = (7, 11);

        Deactivate(window);
        await host.LayoutAsync(200);
        Services.MacClipboardService.SetText("1994");
        Notify(window, "Activated");
        await host.LayoutAsync(200);
        Assert.That((host.Focused, field.SelectedText), Is.EqualTo(((object)field, "2010")));

        await new TestUser(host.App).PressAsync(Key.V, command: true);
        await host.App.WaitAsync(() => field.Text != "Фильмы 2010 года");
        Assert.That(field.Text, Is.EqualTo("Фильмы 1994 года"));

        // In an active window the selection disappears together with the focus, as before
        field.SelectAll();
        window.GetVisualDescendants().OfType<TextBox>().First(box => box.IsEffectivelyVisible && box != field).Focus();
        await host.LayoutAsync();
        Assert.That(field.SelectedText, Is.Empty);
    }

    /// <summary>
    /// The first source is started, and its link is copied in a browser.
    /// </summary>
    [AvaloniaTest]
    public async Task FirstSource_IsContinued_AfterReturnFromAnotherApplication()
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(), edit: EditMode.FixedPanel);
        var question = host.Package.Rounds[0].Themes[0].Questions[0];
        await host.ClickAsync(question);
        var row = host.Panel.FindDescendant<InfoView>(view => view.IsEffectivelyVisible)!.Rows.OfType<LinksRow>().Last();
        await host.ClickAsync(row.EmptyBox!);
        await host.TypeAsync("Википедия: ");
        Deactivate(host.Window);
        await host.LayoutAsync(200);
        Assert.That(question.Info.Sources, Is.EqualTo(new[] { "Википедия: " }), "The typed text is already written");

        Notify(host.Window, "Activated");
        await host.LayoutAsync(200);
        await host.TypeAsync("Рио");
        await host.PressAsync(Key.Escape);
        Assert.That(question.Info.Sources, Is.EqualTo(new[] { "Википедия: Рио" }));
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
