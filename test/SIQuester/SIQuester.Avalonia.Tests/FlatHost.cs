using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views;
using SIQuester.Mac.Views.Flat;
using SIQuester.Model;
using SIQuester.ViewModel;
using System.Text;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Opens a package in the application and shows its tiles.
/// </summary>
internal sealed class FlatHost : IDisposable
{
    public AppHost App { get; }

    public FlatDocView View { get; }

    public MainWindow Window => App.Window;

    public QDocument Document { get; }

    public PackageViewModel Package => Document.Package;

    private FlatHost(AppHost app, FlatDocView view)
    {
        App = app;
        View = view;
        Document = app.Document;
    }

    /// <summary>
    /// Opens the package. The demo package is opened by default.
    /// </summary>
    public static async Task<FlatHost> StartAsync(
        string? package = null,
        FlatScale scale = FlatScale.Theme,
        FlatLayoutMode mode = FlatLayoutMode.Table,
        EditMode edit = EditMode.None,
        ThemeOption theme = ThemeOption.Light,
        int width = 1400,
        int height = 860)
    {
        var app = await AppHost.StartAsync(package ?? TestEnvironment.CopyPackage(TestEnvironment.DemoPackage), width, height);

        AppSettings.Default.FlatScale = scale;
        AppSettings.Default.FlatLayoutMode = mode;
        AppSettings.Default.Edit = edit;
        AppSettings.Default.Theme = theme;
        AppSettings.Default.View = ViewMode.Flat;
        FlatDocView.ResetPanels();
        await app.LayoutAsync();

        return new FlatHost(app, FindView(app, app.Document));
    }

    /// <summary>
    /// Shows the demo package with the narrow edit panel, or with all fields in the floating one. The window is not high, so editors have to be scrolled.
    /// </summary>
    public static async Task<FlatHost> StartWithPanelAsync(bool isFloating = false)
    {
        const int panelWidth = 300;
        var host = await StartAsync(edit: isFloating ? EditMode.FloatPanel : EditMode.FixedPanel, width: 1100, height: 700);

        if (isFloating)
        {
            await host.ClickAsync(host.Question(0, 0, 0));
            await host.PressAsync(Key.Escape);
            await host.ClickAsync(FindButton(host.View, "Показать все поля"));
        }
        else
        {
            var splitter = host.PointOf(Find<GridSplitter>(host.View, item => item.Name == "splitter"));
            await host.DragAsync(splitter, splitter.WithX(splitter.X + host.Panel.Bounds.Width - panelWidth));
        }

        return host;
    }

    /// <summary>
    /// Finds tiles of the document on its page.
    /// </summary>
    public static FlatDocView FindView(AppHost app, QDocument document) =>
        app.Window.FindDescendant<FlatDocView>(view => view.IsEffectivelyVisible && view.DataContext == document) ?? throw new InvalidOperationException("The tiles are not shown");

    public Task LayoutAsync(int milliseconds = 50) => App.LayoutAsync(milliseconds);

    /// <summary>
    /// Visible editors of the selected node.
    /// </summary>
    public NodeEditPanel Panel => Find<NodeEditPanel>(View);

    /// <summary>
    /// Selects the question and shows its editors. The focus is moved to tiles.
    /// </summary>
    public async Task SelectAsync(QuestionViewModel question)
    {
        View.FocusTiles();
        Document.Navigate.Execute(question);
        await App.WaitAsync(() => Document.ActiveNode == question && Panel.Node == question);
        await LayoutAsync();
        View.FocusTiles();
    }

    public QuestionViewModel Question(int round, int theme, int question) => Package.Rounds[round].Themes[theme].Questions[question];

    /// <summary>
    /// Gets the visible cell of the node.
    /// </summary>
    public FlatCellView Cell(IItemViewModel node) => View.FindCell(node) ?? throw new InvalidOperationException("The cell is not visible");

    /// <summary>
    /// Finds a visible control.
    /// </summary>
    public static T Find<T>(Control parent, Func<T, bool>? predicate = null) where T : Control =>
        parent.FindDescendant<T>(item => item.IsEffectivelyVisible && (predicate == null || predicate(item))) ?? throw new InvalidOperationException($"{typeof(T).Name} is not visible");

    /// <summary>
    /// Finds a field with the name of the node, or with the price of a question.
    /// </summary>
    public static TextBox MainField(Control parent) => Find<TextBox>(parent, box => box.Classes.Contains("main"));

    /// <summary>
    /// Finds a button by its caption or by its tooltip, which can contain a shortcut: "Удалить вопрос (⌘⌫)".
    /// </summary>
    public static Button FindButton(Control parent, string text) =>
        Find<Button>(parent, button => button.Content as string == text || (ToolTip.GetTip(button) is string tip && (tip == text || tip.StartsWith(text + " (", StringComparison.Ordinal))));

    /// <summary>
    /// Right answers of the theme: they are used as names of questions.
    /// </summary>
    public static string[] Answers(ThemeViewModel theme) => [.. theme.Questions.Select(GetAnswer)];

    private static string GetAnswer(QuestionViewModel question) => question.Right.FirstOrDefault() ?? "";

    /// <summary>
    /// Prices shown on tiles of the theme.
    /// </summary>
    public static string[] ShownPrices(FlatHost host, ThemeViewModel theme) =>
        [.. theme.Questions.Select(question => Find<TextBlock>(host.Cell(question), text => text.Classes.Contains("price")).Text ?? "")];

    /// <summary>
    /// Gets a point inside the control in window coordinates.
    /// </summary>
    public Point PointOf(Visual control, double x = 0.5, double y = 0.5) =>
        control.TranslatePoint(new Point(control.Bounds.Width * x, control.Bounds.Height * y), Window) ?? throw new InvalidOperationException("The control is not visible");

    public async Task ClickAsync(Visual control, MouseButton button = MouseButton.Left, int count = 1)
    {
        var point = PointOf(control);
        Window.MouseMove(point);

        for (var i = 0; i < count; i++)
        {
            Window.MouseDown(point, button);
            Window.MouseUp(point, button);
        }

        await LayoutAsync();
    }

    public Task ClickAsync(IItemViewModel node) => ClickAsync(Cell(node));

    /// <summary>
    /// Opens the context menu of the node and gets its commands.
    /// </summary>
    public async Task<IReadOnlyList<MenuItem>> OpenMenuAsync(IItemViewModel node)
    {
        await ClickAsync(Cell(node), MouseButton.Right);
        return [.. View.TileMenu!.Items.OfType<MenuItem>()];
    }

    /// <summary>
    /// Selects a command in the context menu of the node with the mouse.
    /// </summary>
    /// <param name="node">Node whose tile is visible.</param>
    /// <param name="path">Captions of a command and of its parents.</param>
    public async Task ChooseAsync(IItemViewModel node, params string[] path)
    {
        var items = await OpenMenuAsync(node);

        foreach (var title in path)
        {
            var item = items.SingleOrDefault(item => DocumentTestPage.GetTitle(item) == title)
                ?? throw new InvalidOperationException($"There is no command \"{title}\": {string.Join(", ", DocumentTestPage.GetTitles(items))}");

            await ClickAsync(item);
            items = [.. item.Items.OfType<MenuItem>()];
        }

        await LayoutAsync();
    }

    public async Task PressAsync(Key key, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        Window.KeyPress(key, modifiers, PhysicalKey.None, null);
        Window.KeyRelease(key, modifiers, PhysicalKey.None, null);
        await LayoutAsync();
    }

    /// <summary>
    /// Presses the key and gets the name of the node which has become active: an answer of a question, a name of another node.
    /// </summary>
    public async Task<string> SelectWithAsync(Key key, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        await PressAsync(key, modifiers);
        return Document.ActiveNode is QuestionViewModel question ? GetAnswer(question) : Document.ActiveNode?.GetModel().Name ?? "";
    }

    public async Task TypeAsync(string text)
    {
        Window.KeyTextInput(text);
        await LayoutAsync();
    }

    /// <summary>
    /// Drags from one point to another.
    /// </summary>
    public async Task DragAsync(Point from, Point to, RawInputModifiers modifiers = RawInputModifiers.None, bool drop = true)
    {
        Window.MouseDown(from, MouseButton.Left, modifiers);
        Window.MouseMove(new Point(from.X + 6, from.Y), modifiers | RawInputModifiers.LeftMouseButton);
        Window.MouseMove(to, modifiers | RawInputModifiers.LeftMouseButton);
        Dispatcher.UIThread.RunJobs();

        if (drop)
        {
            Window.MouseUp(to, MouseButton.Left, modifiers);
        }

        await LayoutAsync();
    }

    public void Undo() => Window.Undo();

    public void Redo() => Window.Redo();

    /// <summary>
    /// Package contents. Used to check that undo restores everything.
    /// </summary>
    public string GetXml()
    {
        using var stream = new MemoryStream();
        Document.Document.SaveXml(stream);
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    public IInputElement? FocusedElement => Window.FocusManager?.GetFocusedElement();

    /// <summary>
    /// Is the keyboard focus on tiles.
    /// </summary>
    public bool AreTilesFocused => FocusedElement is Border { Name: "tiles" };

    public void Dispose() => App.Dispose();
}
