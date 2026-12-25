using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views;
using SIQuester.Model;
using SIQuester.ViewModel;
using System.Text;
using System.Xml;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Page of an opened package. Provides actions of the user: clicks, keys, menus.
/// </summary>
internal sealed class DocumentTestPage : IDisposable
{
    public AppHost Host { get; }

    public MainWindow Window => Host.Window;

    public QDocument Document { get; }

    public DocumentView View { get; }

    private DocumentTestPage(AppHost host)
    {
        Host = host;
        Document = host.Document;
        View = host.Window.FindDescendant<DocumentView>() ?? throw new InvalidOperationException("The page is not shown");
    }

    /// <summary>
    /// Opens a package.
    /// </summary>
    public static async Task<DocumentTestPage> OpenAsync(string package, int width = 1280, int height = 820) =>
        new(await AppHost.StartAsync(package, width, height));

    /// <summary>
    /// Opens the demo package which contains questions of all types.
    /// </summary>
    public static Task<DocumentTestPage> OpenDemoAsync(int width = 1280, int height = 820) =>
        OpenAsync(TestEnvironment.CopyPackage(TestEnvironment.DemoPackage), width, height);

    /// <summary>
    /// Selects the node. Its owners are expanded, which takes some time.
    /// </summary>
    public async Task NavigateAsync(IItemViewModel node)
    {
        Document.Navigate.Execute(node);
        await Host.WaitAsync(() => Document.ActiveNode == node && node.IsSelected);
        await Host.LayoutAsync();
    }

    /// <summary>
    /// Shows the tree or the tiles.
    /// </summary>
    public async Task ShowViewAsync(ViewMode mode)
    {
        AppSettings.Default.View = mode;
        await Host.LayoutAsync();
    }

    /// <summary>
    /// Finds a control which represents the node: a row of the tree or a tile.
    /// </summary>
    public Control? FindNode(IItemViewModel node) => View.contentHost.Child switch
    {
        TreeDocView { Rows: { } rows } tree when rows.TryGetRow(node, out var row) => tree.RowsPanel.GetView(row),
        FlatDocView tiles => tiles.FindCell(node),
        _ => null
    };

    /// <summary>
    /// Is the node completely visible in the document.
    /// </summary>
    public bool IsShown(IItemViewModel node) =>
        FindNode(node) is { } control
        && IsReachable(control)
        && control.TranslatePoint(default, View.contentHost) is { } position
        && new Rect(View.contentHost.Bounds.Size).Contains(new Rect(position, control.Bounds.Size));

    /// <summary>
    /// Gets the content of the package as it is written to the file.
    /// </summary>
    public string GetXml()
    {
        var text = new StringBuilder();

        using (var writer = XmlWriter.Create(text))
        {
            Document.Document.Package.WriteXml(writer);
        }

        return text.ToString();
    }

    /// <summary>
    /// Reverts the last change in the same way as the user does it and processes its consequences.
    /// </summary>
    public void Undo()
    {
        Window.Undo();
        Dispatcher.UIThread.RunJobs();
    }

    public void Redo()
    {
        Window.Redo();
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>
    /// Is the control really visible to the user: inside the window and not covered.
    /// </summary>
    public bool IsReachable(Control control)
    {
        if (!control.IsEffectivelyVisible || control.Bounds is not { Width: > 0, Height: > 0 })
        {
            return false;
        }

        var center = GetCenter(control);

        return new Rect(Window.ClientSize).Contains(center)
            && (Window.InputHitTest(center, false) as Visual)?.GetSelfAndVisualAncestors().Contains(control) == true;
    }

    private Point GetCenter(Control control) =>
        control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), Window) ?? throw new InvalidOperationException("The control is not shown");

    /// <summary>
    /// Finds a button by the beginning of its tooltip.
    /// </summary>
    public static Button FindButton(Visual scope, string hint) =>
        scope.FindDescendant<Button>(button => button.IsEffectivelyVisible && ToolTip.GetTip(button) is string tip && tip.StartsWith(hint, StringComparison.Ordinal))
        ?? throw new InvalidOperationException($"There is no button \"{hint}\"");

    public void Click(Control control, MouseButton button = MouseButton.Left, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        if (!IsReachable(control))
        {
            throw new InvalidOperationException($"The control {control} cannot be clicked");
        }

        var center = GetCenter(control);
        Window.MouseMove(center, modifiers);
        Window.MouseDown(center, button, modifiers);
        Window.MouseUp(center, button, modifiers);
        Dispatcher.UIThread.RunJobs();
    }

    public void Press(Key key, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        Window.KeyPress(key, modifiers, PhysicalKey.None, null);
        Window.KeyRelease(key, modifiers, PhysicalKey.None, null);
        Dispatcher.UIThread.RunJobs();
    }

    public void Type(string text)
    {
        Window.KeyTextInput(text);
        Dispatcher.UIThread.RunJobs();
    }

    public IInputElement? Focused => Window.FocusManager?.GetFocusedElement();

    /// <summary>
    /// Opens a menu of the button and returns its items.
    /// </summary>
    public async Task<IReadOnlyList<MenuItem>> OpenMenuAsync(Button button)
    {
        Click(button);
        await Host.LayoutAsync();
        return ((MenuFlyout)button.Flyout!).Items.OfType<MenuItem>().ToArray();
    }

    /// <summary>
    /// Selects a menu item with the mouse.
    /// </summary>
    public async Task ChooseAsync(IEnumerable<MenuItem> items, string title)
    {
        var item = items.FirstOrDefault(item => GetTitle(item) == title)
            ?? throw new InvalidOperationException($"There is no item \"{title}\": {string.Join(", ", items.Select(GetTitle))}");

        Click(item);
        await Host.LayoutAsync();
    }

    public static string GetTitle(MenuItem item) => item.Header?.ToString()?.Replace("__", "_") ?? ""; // A single underscore marks an access key

    public static string[] GetTitles(IEnumerable<MenuItem> items) => [.. items.Select(GetTitle)];

    /// <summary>
    /// Shows an editor instead of the tree. Used to test the page independently of document views.
    /// </summary>
    public Task ShowEditorAsync(Control editor)
    {
        View.contentHost.Child = editor;
        return Host.LayoutAsync();
    }

    public void Dispose() => Host.Dispose();
}

internal static class DocumentTestExtensions
{
    /// <summary>
    /// Finds all inner controls of the type.
    /// </summary>
    public static IEnumerable<T> FindAll<T>(this Visual visual) => visual.GetVisualDescendants().OfType<T>();
}
