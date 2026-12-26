using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Views;
using SIQuester.Mac.Views.Tree;
using SIQuester.Model;
using SIQuester.ViewModel;
using System.Text;

namespace SIQuester.Mac.Tests.Helpers;

/// <summary>
/// Hosts the tree view of a package in the main window.
/// </summary>
internal sealed class TreeHost : IDisposable
{
    private int _dragCount;

    public AppHost App { get; }

    public TreeDocView View { get; }

    public QDocument Document { get; }

    public PackageViewModel Package => Document.Package;

    public TreeRowList Rows => View.Rows ?? throw new InvalidOperationException("The tree has no document");

    public TreeRowsPanel Panel => View.RowsPanel;

    private TreeHost(AppHost app, TreeDocView view, QDocument document)
    {
        App = app;
        View = view;
        Document = document;
    }

    /// <summary>
    /// Opens the package and shows its tree.
    /// </summary>
    public static async Task<TreeHost> StartAsync(string package, int width = 1400, int height = 860)
    {
        var app = await AppHost.StartAsync(package, width, height);
        AppSettings.Default.View = ViewMode.TreeFull;
        await app.LayoutAsync();
        return await AttachAsync(app);
    }

    /// <summary>
    /// Finds the tree of the active document.
    /// </summary>
    public static async Task<TreeHost> AttachAsync(AppHost app)
    {
        var documentView = app.Window.FindDescendant<DocumentView>(view => view.IsEffectivelyVisible && view.DataContext == app.Document)
            ?? throw new InvalidOperationException("The document is not shown");

        var view = documentView.FindDescendant<TreeDocView>() ?? throw new InvalidOperationException("The tree is not shown");
        await app.LayoutAsync();
        return new TreeHost(app, view, app.Document);
    }

    /// <summary>
    /// Text representation of visible rows: one line per row, nested nodes are indented.
    /// </summary>
    public string[] Lines => [.. Rows.Items.Select(row => new string(' ', row.Level) + row.Node switch
    {
        PackageViewModel => "P",
        RoundViewModel round => round.Model.Name,
        ThemeViewModel theme => theme.Model.Name,
        QuestionViewModel question => $"{question.Model.Price} {question.Right.FirstOrDefault()}",
        _ => "?"
    })];

    /// <summary>
    /// Gets the row control of the node.
    /// </summary>
    public TreeRowView GetView(IItemViewModel node) =>
        TryGetView(node) ?? throw new InvalidOperationException($"There is no row for {NodeCommands.GetTitle(node)}");

    public TreeRowView? TryGetView(IItemViewModel node) => Rows.TryGetRow(node, out var row) ? Panel.GetView(row) : null;

    /// <summary>
    /// Finds a control inside the row.
    /// </summary>
    public T Find<T>(IItemViewModel node, string? name = null) where T : Control =>
        GetView(node).FindDescendant<T>(control => (name == null || control.Name == name) && control.IsEffectivelyVisible)
            ?? throw new InvalidOperationException($"There is no {typeof(T).Name} {name} in the row");

    public Task LayoutAsync(int milliseconds = 50) => App.LayoutAsync(milliseconds);

    public Task ScreenshotAsync(string name) => App.ScreenshotAsync("tree-" + name);

    /// <summary>
    /// Gets a point of the control in window coordinates.
    /// </summary>
    public Point GetPoint(Visual control, double x = 0.5, double y = 0.5) =>
        control.TranslatePoint(new Point(control.Bounds.Width * x, control.Bounds.Height * y), App.Window)
            ?? throw new InvalidOperationException("The control is not in the window");

    /// <summary>
    /// Gets an empty point of the row: near its right edge, but not under the scroll bar. The package has fields there, so a point under its expander is used.
    /// </summary>
    public Point GetEmptyPoint(IItemViewModel node, double y = 0.5)
    {
        var view = GetView(node);
        var point = node is PackageViewModel ? new Point(TreeRowView.GetIndent(0) + 10, view.Bounds.Height - 5) : new Point(view.Bounds.Width - 40, view.Bounds.Height * y);
        return view.TranslatePoint(point, App.Window)!.Value;
    }

    public async Task ClickAsync(Point point, MouseButton button = MouseButton.Left, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        App.Window.MouseMove(point, modifiers);
        App.Window.MouseDown(point, button, modifiers);
        App.Window.MouseUp(point, button, modifiers);
        await LayoutAsync();
    }

    public Task ClickAsync(Visual control) => ClickAsync(GetPoint(control));

    /// <summary>
    /// Clicks twice without a pause: on a slow computer two separate clicks would not become a double click.
    /// </summary>
    public async Task DoubleClickAsync(Point point)
    {
        App.Window.MouseMove(point);

        for (var i = 0; i < 2; i++)
        {
            App.Window.MouseDown(point, MouseButton.Left);
            App.Window.MouseUp(point, MouseButton.Left);
        }

        await LayoutAsync();
    }

    public async Task PressAsync(Key key, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        App.Window.KeyPress(key, modifiers, PhysicalKey.None, null);
        App.Window.KeyRelease(key, modifiers, PhysicalKey.None, null);
        await LayoutAsync();
    }

    public void Type(string text) => App.Window.KeyTextInput(text);

    /// <summary>
    /// Drags from one point to another and releases the button.
    /// </summary>
    public async Task DragAsync(Point from, Point to, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        // Two quick presses at the same place are a double click: it would open the question and move the rows under the pointer
        from += new Point(0, _dragCount++ % 2 * 3);
        App.Window.MouseMove(from);
        App.Window.MouseDown(from, MouseButton.Left);
        App.Window.MouseMove(from + new Point(0, 6), modifiers | RawInputModifiers.LeftMouseButton);
        App.Window.MouseMove(to, modifiers | RawInputModifiers.LeftMouseButton);
        await LayoutAsync();
        App.Window.MouseUp(to, MouseButton.Left, modifiers);
        await LayoutAsync();

        if (ItemDrag.IsActive)
        {
            throw new InvalidOperationException("Dragging has not been finished");
        }
    }

    /// <summary>
    /// Creates files dragged from Finder.
    /// </summary>
    public async Task<DataTransfer> CreateFilesAsync(params string[] files)
    {
        var data = new DataTransfer();

        foreach (var file in files)
        {
            var item = new DataTransferItem();
            item.SetFile((await App.Window.StorageProvider.TryGetFileFromPathAsync(file))!);
            data.Add(item);
        }

        return data;
    }

    /// <summary>
    /// Drops files from Finder.
    /// </summary>
    public async Task DropFilesAsync(Point point, params string[] files)
    {
        var data = await CreateFilesAsync(files);
        App.Window.DragDrop(point, RawDragEventType.DragEnter, data, DragDropEffects.Copy);
        App.Window.DragDrop(point, RawDragEventType.DragOver, data, DragDropEffects.Copy);
        App.Window.DragDrop(point, RawDragEventType.Drop, data, DragDropEffects.Copy);
        await LayoutAsync();
    }

    public IInputElement? Focused => App.Window.FocusManager?.GetFocusedElement();

    /// <summary>
    /// Selects the row like the user does it: with the mouse.
    /// </summary>
    public Task SelectAsync(IItemViewModel node) => ClickAsync(GetEmptyPoint(node));

    /// <summary>
    /// Package content as XML.
    /// </summary>
    public string GetXml()
    {
        using var stream = new MemoryStream();
        Document.Document.SaveXml(stream);
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    public void Undo() => App.Window.Undo();

    public void Dispose() => App.Dispose();
}

internal static class TreeHostExtensions
{
    /// <summary>
    /// Finds an item of the opened menu by its caption.
    /// </summary>
    public static MenuItem? GetMenuItem(this Visual window, string header) =>
        window.GetVisualDescendants().OfType<MenuItem>().FirstOrDefault(item => item.IsEffectivelyVisible && ((item.Header as TextBlock)?.Text ?? item.Header as string) == header);
}
