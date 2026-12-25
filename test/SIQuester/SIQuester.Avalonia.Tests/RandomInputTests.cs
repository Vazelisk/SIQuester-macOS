using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Platform;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using NUnit.Framework;
using SIPackages;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views;
using SIQuester.Mac.Views.Flat;
using SIQuester.Model;
using SIQuester.ViewModel;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Imitates a very impatient user: random clicks, keys, texts and drags in the whole application.
/// Errors must not appear, the package must be saved without losses, and undo must return it to the initial state.
/// </summary>
internal sealed class RandomInputTests
{
    private const int StepCount = 120;

    private static readonly Key[] Keys =
    [
        Key.Up, Key.Down, Key.Left, Key.Right, Key.Enter, Key.Escape, Key.Tab, Key.Delete, Key.Back, Key.Space, Key.Home, Key.End, Key.F2, Key.PageDown
    ];

    private static readonly Key[] CommandKeys = [Key.Z, Key.Z, Key.C, Key.V, Key.X, Key.D, Key.A, Key.B, Key.D1, Key.D2, Key.F, Key.G, Key.Up, Key.Down, Key.Enter, Key.S, Key.L];

    private static readonly string[] Texts = ["а", "Текст", "100", "-5", "0,5", "<b>&\"'", "длинный текст из нескольких слов", "%41.png", " ", "@"];

    /// <summary>
    /// Other sequences can be checked by setting the first seed and the number of seeds, e.g. "100 20".
    /// </summary>
    private static IEnumerable<int> Seeds
    {
        get
        {
            var range = (Environment.GetEnvironmentVariable("SIQ_RANDOM_SEEDS") ?? "1 2").Split(' ');
            return Enumerable.Range(int.Parse(range[0]), int.Parse(range[1]));
        }
    }

    private readonly List<string> _log = [];
    private Random _random = null!;
    private AppHost _host = null!;
    private TestUser _user = null!;

    [AvaloniaTest]
    public async Task Package_SurvivesRandomInput([ValueSource(nameof(Seeds))] int seed)
    {
        HttpClient.DefaultProxy = new WebProxy("http://127.0.0.1:9"); // Online functions must not use the real network

        _random = new Random(seed);
        _log.Clear();
        Log($"seed {seed}");

        var path = TestEnvironment.CopyPackage(TestEnvironment.DemoPackage);
        _host = await AppHost.StartAsync(path, 1200, 800);
        using var host = _host;
        using var dialogs = new TestDialogs(App.Current!.PlatformManager);
        _user = new TestUser(host);
        host.Window.FindDescendant<NativeMenuBar>()!.IsVisible = false; // On a Mac the menu is not in the window. Its commands are chosen without it

        // Any button can be pressed, but the document must stay opened
        host.Answer = (_, buttons) => (buttons.FirstOrDefault(button => button.IsCancel) ?? buttons[_random.Next(buttons.Count)]).Result;
        AppSettings.Default.View = seed % 2 == 0 ? ViewMode.Flat : ViewMode.TreeFull;
        await host.LayoutAsync();

        // An action does not return until its modal dialog is closed
        var modalTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(200), DispatcherPriority.Normal, (_, _) =>
        {
            if (SyncRunner.IsRunning && _user.Window is { } window && window != host.Window)
            {
                Log($"close modal {window.Title}");
                window.Close();
            }
        });

        modalTimer.Start();
        using var stopTimer = new Finally(modalTimer.Stop);

        var document = host.Document;
        var initial = GetXml(document);
        document.Package.Info.Comments.Text = "The document with changes is not closed without a question";
        var logPosition = GetLog().Length;

        try
        {
            for (var i = 0; i < StepCount && host.Main.DocList.Contains(document); i++)
            {
                if (i % 15 == 0)
                {
                    await ReturnToDocumentAsync(document);
                }

                await PerformAsync();
                Assert.That(GetErrors(logPosition), Is.Empty);
            }

            if (!host.Main.DocList.Contains(document))
            {
                return; // The document has been saved and closed
            }

            await FinishAsync(document);
            Assert.That(GetErrors(logPosition), Is.Empty);

            // Nothing is lost in the file
            var expected = GetXml(document);
            var savedPath = Path.Combine(TestEnvironment.CreateFolder(), "saved.siq");
            await document.SaveAsInternalAsync(savedPath);

            using (var saved = SIDocument.Load(new FileStream(savedPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)))
            {
                Assert.That(GetXml(saved), Is.EqualTo(expected), "Saved package");
            }

            // Every change can be undone
            var changeCount = 0;

            while (document.OperationsManager.Undo.CanBeExecuted)
            {
                document.OperationsManager.Undo.Execute(null);
                changeCount++;
            }

            await host.LayoutAsync();
            TestContext.Out.WriteLine($"{_log.Count} actions, {changeCount} changes");
            Assert.That(GetErrors(logPosition), Is.Empty);
            Assert.That(GetXml(document), Is.EqualTo(initial), "Undo of everything");
        }
        catch (Exception exc)
        {
            throw new Exception($"Seed {seed}:\n{string.Join('\n', _log)}\n{GetErrors(logPosition)}", exc);
        }
    }

    private sealed class Finally(Action action) : IDisposable
    {
        public void Dispose() => action();
    }

    #region Actions

    /// <summary>
    /// Records an action. The file allows to find the action which has not returned.
    /// </summary>
    private void Log(string action)
    {
        _log.Add(action);

        if (Environment.GetEnvironmentVariable("SIQ_RANDOM_LOG") is { Length: > 0 } file)
        {
            File.AppendAllText(file, $"{DateTime.Now:HH:mm:ss.fff} {action}\n");
        }
    }

    private Task PerformAsync() => _random.Next(13) switch
    {
        < 4 => ClickAsync(MouseButton.Left),
        4 => ClickAsync(MouseButton.Right),
        5 or 6 => PressAsync(Keys[_random.Next(Keys.Length)], _random.Next(4) == 0),
        7 or 8 => PressCommandAsync(CommandKeys[_random.Next(CommandKeys.Length)], _random.Next(4) == 0),
        9 or 10 => TypeAsync(Texts[_random.Next(Texts.Length)]),
        11 => ChooseCommandAsync(),
        _ => DragAsync()
    };

    /// <summary>
    /// Selects a random command of the system menu. The menu is available only for the main window, as on a Mac.
    /// </summary>
    private async Task ChooseCommandAsync()
    {
        if (_user.Window != _host.Window || SyncRunner.IsRunning)
        {
            return;
        }

        var items = GetItems(NativeMenu.GetMenu(_host.Window)!).Where(item => item.IsEnabled && item.Header != "Закрыть вкладку").ToArray();
        var command = items[_random.Next(items.Length)];
        Log($"menu {command.Header}");
        ((INativeMenuItemExporterEventsImplBridge)command).RaiseClicked();
        await _host.LayoutAsync();

        static IEnumerable<NativeMenuItem> GetItems(NativeMenu menu) => menu.Items
            .OfType<NativeMenuItem>()
            .Where(item => item is not NativeMenuItemSeparator)
            .SelectMany(item => item.Menu == null ? [item] : GetItems(item.Menu));
    }

    private async Task ClickAsync(MouseButton button)
    {
        var control = GetControl();

        if (control == null)
        {
            return;
        }

        // Sometimes the pointer rests over the control, and a hint appears under it
        if (_random.Next(6) == 0)
        {
            Log($"hover {Describe(control)}");
            _user.Window.MouseMove(_user.GetPoint(control));
            await _host.LayoutAsync(500);

            if (!control.IsAttachedToVisualTree())
            {
                return;
            }
        }

        Log($"{button} click: {Describe(control)}");
        await _user.ClickAsync(control, button);
    }

    private Task PressAsync(Key key, bool shift)
    {
        Log($"key {(shift ? "Shift+" : "")}{key}");
        return _user.PressAsync(key, shift: shift);
    }

    private Task PressCommandAsync(Key key, bool shift)
    {
        Log($"key Cmd+{(shift ? "Shift+" : "")}{key}");
        return _user.PressAsync(key, command: true, shift: shift);
    }

    private Task TypeAsync(string text)
    {
        Log($"type \"{text}\"");
        return _user.TypeAsync(text);
    }

    private async Task DragAsync()
    {
        if (GetControl() is not { } source || GetControl() is not { } target)
        {
            return;
        }

        Log($"drag {Describe(source)} to {Describe(target)}");

        var window = _user.Window;
        var (start, end) = (_user.GetPoint(source), _user.GetPoint(target));
        window.MouseDown(start, MouseButton.Left);
        window.MouseMove(start + new Point(6, 6), RawInputModifiers.LeftMouseButton);
        window.MouseMove(end, RawInputModifiers.LeftMouseButton);
        await _host.LayoutAsync(20);
        window.MouseUp(end, MouseButton.Left);
        await _host.LayoutAsync();
    }

    /// <summary>
    /// Finds a random control which reacts to the mouse.
    /// </summary>
    private Control? GetControl()
    {
        var window = _user.Window;
        var area = new Rect(window.ClientSize);

        var controls = window.GetVisualDescendants()
            .OfType<Control>()
            .Where(control => control.FindAncestorOfType<NativeMenuBar>() == null) // On a Mac there is only the system menu
            .Where(control => control is Button or TextBox or SelectingItemsControl or CheckBox or RadioButton or ListBoxItem or TabItem or MenuItem or Image or Thumb or ScrollViewer or Expander or FlatCellView)
            .Where(control => control.IsEffectivelyVisible && control.IsEffectivelyEnabled && control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window) is { } point && area.Contains(point))
            .ToArray();

        // Most of the time the user works with the package
        if (window == _host.Window && _random.Next(4) > 0 && controls.Where(control => control.FindAncestorOfType<DocumentView>() != null).ToArray() is { Length: > 0 } editors)
        {
            controls = editors;
        }

        // Items of an opened menu are more interesting than everything under it
        if (controls.Where(control => control is MenuItem && control.FindAncestorOfType<PopupRoot>(true) != null || control is MenuItem && control.FindAncestorOfType<OverlayPopupHost>() != null).ToArray() is { Length: > 0 } items)
        {
            controls = items;
        }

        return controls.Length == 0 ? null : controls[_random.Next(controls.Length)];
    }

    private static string Describe(Control control)
    {
        var text = ToolTip.GetTip(control) as string
            ?? (control as ContentControl)?.Content as string
            ?? (control as MenuItem)?.Header as string
            ?? control.FindDescendant<TextBlock>()?.Text;

        return $"{control.GetType().Name} {control.Name} \"{text}\" in {control.FindAncestorOfType<UserControl>()?.GetType().Name ?? control.FindAncestorOfType<Window>()?.GetType().Name}".Replace('\n', ' ');
    }

    /// <summary>
    /// Closes tools and other tabs.
    /// </summary>
    private async Task ReturnToDocumentAsync(QDocument document)
    {
        while (_user.Window is { } window && window != _host.Window)
        {
            Log($"close {window.Title}");
            window.Close();
            await _host.LayoutAsync();
        }

        foreach (var workspace in _host.Main.DocList.Where(workspace => workspace != document).ToArray())
        {
            await workspace.Close.ExecuteAsync(null);
        }

        _host.Window.Activate(document); // Unfinished wizards ask before closing, and the user answers "Cancel"
        await _host.LayoutAsync();
    }

    /// <summary>
    /// Closes menus, dialogs and tools, finishes editing.
    /// </summary>
    private async Task FinishAsync(QDocument document)
    {
        await ReturnToDocumentAsync(document);

        for (var i = 0; i < 5; i++)
        {
            await _user.PressAsync(Key.Escape);
        }

        Assert.That(document.Dialog, Is.Null, () => $"Esc closes every dialog. Focus: {_host.Window.FocusManager?.GetFocusedElement()}, active tab: {_host.Window.ActiveWorkspace}, tabs: {_host.Main.DocList.Count}");
        _host.Window.FlushEditing();
        await _host.LayoutAsync(200);
        await document.WaitForSavingAsync();
    }

    #endregion

    private static string GetLog()
    {
        using var stream = new FileStream(FileLog.CurrentFile, FileMode.OpenOrCreate, FileAccess.Read, FileShare.ReadWrite);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    /// <summary>
    /// Gets unhandled exceptions from the log of the application.
    /// </summary>
    private static string GetErrors(int position)
    {
        var log = GetLog()[position..];
        return log.Contains("Unhandled", StringComparison.Ordinal) || Regex.IsMatch(log, @"\bError\b.*\bApp\b") ? log : "";
    }

    private static string GetXml(QDocument document) => GetXml(document.Document);

    private static string GetXml(SIDocument document)
    {
        using var stream = new MemoryStream();
        document.SaveXml(stream);

        // The list of files is updated when the package is saved. A question without answers gets an empty one when it is read
        return Regex.Replace(Encoding.UTF8.GetString(stream.ToArray()), "<files>.*?</files>|<answer />(?=</right>)", "", RegexOptions.Singleline)
            .Replace("<right></right>", "<right />", StringComparison.Ordinal);
    }
}
