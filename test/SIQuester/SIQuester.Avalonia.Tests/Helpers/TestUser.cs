using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Platform;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using NUnit.Framework;
using SIQuester.Mac.Helpers;

namespace SIQuester.Mac.Tests.Helpers;

/// <summary>
/// Works with the application like a person: finds controls by their texts and hints and uses only the mouse, the keyboard and dropped files.
/// Invisible, covered and disabled controls cannot be used.
/// </summary>
internal sealed class TestUser(AppHost host)
{
    /// <summary>
    /// Window that gets the input: the last opened tool or dialog, otherwise the main window.
    /// </summary>
    public Window Window
    {
        get
        {
            Window window = host.Window;

            while (window.OwnedWindows.LastOrDefault(child => child.IsVisible) is { } child)
            {
                window = child;
            }

            return window;
        }
    }

    #region Search

    /// <summary>
    /// Finds a reachable control which has the text or the hint.
    /// </summary>
    public Control Find(string text) =>
        TryFind(text) ?? throw new AssertionException($"The user does not see \"{text}\" in the window \"{Window.Title}\"");

    public bool Sees(string text) => TryFind(text) != null;

    private Control? TryFind(string text)
    {
        // A button has priority over a label with the same text
        var controls = Window.GetVisualDescendants().OfType<Control>().Where(control => HasText(control, text) && IsReachable(control)).ToArray();
        return controls.FirstOrDefault(control => control is Button or MenuItem) ?? controls.FirstOrDefault();
    }

    private static bool HasText(Control control, string text) =>
        control is TextBlock block && IsMatch(block.Text ?? block.Inlines?.Text, text)
        || control is ContentControl { Content: string content } && IsMatch(content, text)
        || control is MenuItem { Header: string header } && IsMatch(header, text)
        || control is TextBox { Text: null or "" } field && IsMatch(field.PlaceholderText, text)
        || IsMatch(ToolTip.GetTip(control) as string, text);

    /// <summary>
    /// A shortcut can follow the text: "Сохранить (⌘S)".
    /// </summary>
    private static bool IsMatch(string? value, string text) =>
        value != null && (value == text || value.StartsWith(text + " (", StringComparison.Ordinal) || value.StartsWith(text + "\n", StringComparison.Ordinal));

    /// <summary>
    /// Can the control be clicked in its center.
    /// </summary>
    private bool IsReachable(Control control)
    {
        if (!control.IsEffectivelyVisible || !control.IsEffectivelyEnabled || control.Bounds is not { Width: > 0, Height: > 0 })
        {
            return false;
        }

        var point = GetPoint(control);

        // The point can belong to a container of the control: texts do not fill all their area
        return new Rect(Window.ClientSize).Contains(point)
            && Window.InputHitTest(point, false) is Visual visual
            && (visual == control || control.IsVisualAncestorOf(visual) || visual.IsVisualAncestorOf(control));
    }

    public Point GetPoint(Visual control, double x = 0.5, double y = 0.5) =>
        control.TranslatePoint(new Point(control.Bounds.Width * x, control.Bounds.Height * y), Window) ?? throw new InvalidOperationException("The control is in another window");

    #endregion

    #region Input

    public Task ClickAsync(string text) => ClickAsync(Find(text));

    public Task ClickAsync(Visual control, MouseButton button = MouseButton.Left, RawInputModifiers modifiers = RawInputModifiers.None) =>
        ClickAsync(GetPoint(control), button, modifiers);

    public async Task ClickAsync(Point point, MouseButton button = MouseButton.Left, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        var window = Window;
        window.MouseMove(point, modifiers);
        window.MouseDown(point, button, modifiers);

        if (window.IsVisible)
        {
            window.MouseUp(point, button, modifiers);
        }

        await host.LayoutAsync();
    }

    /// <summary>
    /// Clicks twice without a pause: on a slow computer two separate clicks would not become a double click.
    /// </summary>
    public async Task DoubleClickAsync(Point point)
    {
        var window = Window;
        window.MouseMove(point);

        for (var i = 0; i < 2; i++)
        {
            window.MouseDown(point, MouseButton.Left);

            if (window.IsVisible) // It can be closed by a double click
            {
                window.MouseUp(point, MouseButton.Left);
            }
        }

        await host.LayoutAsync();
    }

    /// <summary>
    /// Presses keys. Shortcuts use the platform command key.
    /// </summary>
    /// <remarks>
    /// As on macOS, the system menu gets a shortcut before the window. Tools and dialogs have only the application menu.
    /// </remarks>
    public async Task PressAsync(Key key, bool command = false, bool shift = false, bool alt = false)
    {
        if (command)
        {
            var gesture = new KeyGesture(key, PlatformKeys.CommandModifier | (shift ? KeyModifiers.Shift : 0) | (alt ? KeyModifiers.Alt : 0));
            var menus = new[] { NativeMenu.GetMenu(Application.Current!), Window == host.Window ? NativeMenu.GetMenu(host.Window) : null };

            if (menus.OfType<NativeMenu>().SelectMany(GetItems).FirstOrDefault(item => gesture.Equals(item.Gesture)) is { } item)
            {
                if (item.IsEnabled)
                {
                    ((INativeMenuItemExporterEventsImplBridge)item).RaiseClicked();
                    await host.LayoutAsync();
                }

                return;
            }
        }

        var modifiers = (command ? PlatformKeys.CommandModifier == KeyModifiers.Meta ? RawInputModifiers.Meta : RawInputModifiers.Control : RawInputModifiers.None)
            | (shift ? RawInputModifiers.Shift : RawInputModifiers.None)
            | (alt ? RawInputModifiers.Alt : RawInputModifiers.None);

        var window = Window;
        window.KeyPress(key, modifiers, PhysicalKey.None, null);

        if (window.IsVisible)
        {
            window.KeyRelease(key, modifiers, PhysicalKey.None, null);
        }

        await host.LayoutAsync();
    }

    private static IEnumerable<NativeMenuItem> GetItems(NativeMenu menu) =>
        menu.Items.OfType<NativeMenuItem>().SelectMany(item => item.Menu == null ? [item] : GetItems(item.Menu));

    public async Task TypeAsync(string text)
    {
        foreach (var line in text.Split('\n').Index())
        {
            if (line.Index > 0)
            {
                await PressAsync(Key.Enter);
            }

            Window.KeyTextInput(line.Item);
        }

        await host.LayoutAsync();
    }

    /// <summary>
    /// Drags files from Finder to the control.
    /// </summary>
    public async Task DropFilesAsync(Point point, params string[] files)
    {
        var data = new DataTransfer();

        foreach (var file in files)
        {
            data.Add(DataTransferItem.CreateFile((await Window.StorageProvider.TryGetFileFromPathAsync(file))!));
        }

        Window.DragDrop(point, RawDragEventType.DragEnter, data, DragDropEffects.Copy);
        Window.DragDrop(point, RawDragEventType.DragOver, data, DragDropEffects.Copy);
        Window.DragDrop(point, RawDragEventType.Drop, data, DragDropEffects.Copy);
        await host.LayoutAsync(200);
    }

    #endregion
}
