using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using SIPackages;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services;
using SIQuester.Mac.Views.Workspaces;
using SIQuester.Mac.Views.Workspaces.TextImport;
using SIQuester.Model;

namespace SIQuester.Mac.Tests.Helpers;

/// <summary>
/// Page of the text import. The user acts on it with the mouse and the keyboard.
/// </summary>
internal sealed class ImportTextPage : IDisposable
{
    /// <summary>
    /// Text with two questions without answers: the last one is followed by the next theme.
    /// </summary>
    public const string TextWithProblems = """
        Кубок города. Собрано из писем участников.

        Раунд 1

        Кино
        100. Кто снял «Титаник»?
        Ответ: Джеймс Кэмерон
        200. Назовите фильм о восстании рабов, получивший пять «Оскаров» в 2001 году, и его режиссёра.
        Ответ: Гладиатор
        Комментарий: Ридли Скотт
        300. Вопрос без ответа
        400. Ещё один вопрос без ответа

        Музыка
        100. У этого инструмента обычно шесть струн.
        Ответ: гитара
        Источник: книга
        200. У рояля их 88.
        Ответ: клавиши
        """;

    public AppHost Host { get; }

    public ImportTextView View { get; }

    public TextImportModel Model { get; }

    public ReadingModel Reading => Model.Reading;

    private ImportTextPage(AppHost host, ImportTextView view)
    {
        Host = host;
        View = view;
        Model = (TextImportModel)view.Get<Panel>("root").DataContext!;
    }

    /// <summary>
    /// Opens the page with the menu command.
    /// </summary>
    /// <param name="file">Path to a text file.</param>
    /// <param name="width">Window width.</param>
    /// <param name="height">Window height.</param>
    public static async Task<ImportTextPage> OpenAsync(string? file = null, int width = 1400, int height = 860)
    {
        var host = await AppHost.StartAsync(width: width, height: height);
        AppSettings.Default.AutomaticTextImport = false;
        host.Main.ImportTxt.Execute(file);
        return new ImportTextPage(host, await host.WaitForPageAsync<ImportTextView>());
    }

    public TextBox TextBox => View.Get<TextBox>("textBox");

    public TextBox FragmentBox => View.Get<TextBox>("fragmentBox");

    public TextBox TemplateBox(TemplateKind kind) =>
        View.FindDescendant<TextBox>(box => box.Name == "editor" && box.DataContext is TemplateItem item && item.Kind == kind)
        ?? throw new InvalidOperationException($"Template {kind} is not shown");

    private Point GetCenter(Control control) =>
        control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), Host.Window) ?? new Point(-1, -1);

    /// <summary>
    /// Is the control really available for the mouse: enabled, visible and not covered.
    /// </summary>
    public bool IsReachable(Control control) =>
        control.IsEffectivelyEnabled && (Host.Window.InputHitTest(GetCenter(control)) as Visual).FindAncestor<Control>(ancestor => ancestor == control) != null;

    /// <summary>
    /// Clicks the control. It must be available for the mouse.
    /// </summary>
    public async Task ClickAsync(Control control)
    {
        await UpdateAsync();

        if (!IsReachable(control))
        {
            throw new InvalidOperationException($"{control.Name} cannot be clicked");
        }

        var point = GetCenter(control);
        Host.Window.MouseMove(point);
        Host.Window.MouseDown(point, MouseButton.Left);
        Host.Window.MouseUp(point, MouseButton.Left);
        await UpdateAsync();
    }

    /// <summary>
    /// Waits until the page is ready after an action.
    /// </summary>
    private async Task UpdateAsync()
    {
        await Host.LayoutAsync(1);
        await Reading.Checking;
        await Host.LayoutAsync(1);
    }

    public Task ClickAsync(string button) => ClickAsync(View.Get<Button>(button));

    /// <summary>
    /// Clicks an item of the opened menu.
    /// </summary>
    public Task ClickMenuItemAsync(Button button, string caption) =>
        ClickAsync(((MenuFlyout)button.Flyout!).Items.OfType<MenuItem>().First(item => (item.Header as TextBlock)?.Text == caption));

    /// <summary>
    /// Pastes the text from the clipboard instead of the current one.
    /// </summary>
    public async Task PasteAsync(TextBox box, string text)
    {
        MacClipboardService.SetText(text);
        box.Focus();
        box.SelectAll();
        Host.Press(Key.V, RawInputModifiers.Control);
        await Host.WaitAsync(() => box.Text?.ReplaceLineEndings("\n") == text.ReplaceLineEndings("\n"));
        await Reading.Checking;
    }

    /// <summary>
    /// Types the text at the caret position.
    /// </summary>
    public async Task TypeAsync(string text)
    {
        foreach (var line in text.Split('\n').Index())
        {
            if (line.Index > 0)
            {
                Host.Press(Key.Enter);
            }

            if (line.Item.Length > 0)
            {
                Host.Window.KeyTextInput(line.Item);
            }
        }

        await UpdateAsync();
    }

    /// <summary>
    /// Goes from the text to templates.
    /// </summary>
    public async Task StartAsync(string text)
    {
        await PasteAsync(TextBox, text);
        await ClickAsync("startButton");
    }

    /// <summary>
    /// Drops a file from Finder.
    /// </summary>
    public async Task DropAsync(string path)
    {
        var data = new DataTransfer();
        data.Add(DataTransferItem.CreateFile((await Host.Window.StorageProvider.TryGetFileFromPathAsync(path))!));
        var point = new Point(Host.Window.Width / 2, Host.Window.Height / 2);

        foreach (var type in new[] { RawDragEventType.DragEnter, RawDragEventType.DragOver, RawDragEventType.Drop })
        {
            Host.Window.DragDrop(point, type, data, DragDropEffects.Copy);
        }

        await Host.LayoutAsync();
    }

    /// <summary>
    /// Waits for the created package.
    /// </summary>
    public async Task<Package> GetPackageAsync()
    {
        await Host.WaitAsync(() => Host.Main.ActiveDocument != null);
        return Host.Document.Document.Package;
    }

    /// <summary>
    /// Describes a package: one line for a theme and one line for a question.
    /// </summary>
    public static string[] Describe(Package package) =>
    [
        .. package.Rounds.SelectMany(round => round.Themes.SelectMany(theme => theme.Questions
            .Select(question => $"{question.Price}: {question.GetText()} = {string.Join(" / ", question.Right)}{Describe(question)}")
            .Prepend($"[{round.Name}] {theme.Name}{Describe(theme)}")))
    ];

    private static string Describe(InfoOwner owner) => string.Concat(
        owner.Info.Authors.Select(author => $" @{author}")
            .Concat(owner.Info.Sources.Select(source => $" ^{source}"))
            .Append(owner.Info.Comments.Text.Length > 0 ? $" #{owner.Info.Comments.Text.Replace("\n", "⏎")}" : ""));

    public void Dispose() => Host.Dispose();
}
