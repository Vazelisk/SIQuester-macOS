using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using SIQuester.Mac.Helpers;

namespace SIQuester.Mac.Tests.Helpers;

/// <summary>
/// Imitates work of the user with the pages opened in tabs.
/// </summary>
internal static class PageActions
{
    /// <summary>
    /// Finds a control by its name.
    /// </summary>
    public static T Get<T>(this Control view, string name) where T : Control =>
        view.FindDescendant<T>(control => control.Name == name) ?? throw new InvalidOperationException($"{typeof(T).Name} {name} is not found");

    public static void Press(this AppHost host, Key key, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        host.Window.KeyPress(key, modifiers, PhysicalKey.None, null);
        host.Window.KeyRelease(key, modifiers, PhysicalKey.None, null);
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>
    /// Replaces text of the field by typing.
    /// </summary>
    public static void Type(this AppHost host, TextBox field, string text)
    {
        field.Focus();
        field.SelectAll();
        host.Window.KeyTextInput(text);
        Dispatcher.UIThread.RunJobs();
    }

    public static void PerformClick(this Button button)
    {
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>
    /// Waits until the page is shown and ready for the keyboard.
    /// </summary>
    public static async Task<T> WaitForPageAsync<T>(this AppHost host) where T : Control
    {
        await host.WaitAsync(() => host.Window.FindDescendant<T>(view => view.IsEffectivelyVisible) is { IsKeyboardFocusWithin: true });
        return host.Window.FindDescendant<T>(view => view.IsEffectivelyVisible)!;
    }
}
