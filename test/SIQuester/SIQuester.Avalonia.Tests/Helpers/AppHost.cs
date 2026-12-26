using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using NUnit.Framework;
using SIQuester.Mac.Services;
using SIQuester.Mac.Tools.Films;
using SIQuester.Mac.Views;
using SIQuester.Mac.Views.Dialogs;
using SIQuester.Model;
using SIQuester.ViewModel;
using System.Diagnostics;

namespace SIQuester.Mac.Tests.Helpers;

/// <summary>
/// Hosts the main window in tests.
/// </summary>
internal sealed class AppHost : IDisposable
{
    public MainWindow Window { get; }

    public MainViewModel Main => App.MainViewModel;

    public QDocument Document => Main.ActiveDocument ?? throw new InvalidOperationException("No active document");

    /// <summary>
    /// Messages shown to the user.
    /// </summary>
    public List<string> Messages { get; } = [];

    /// <summary>
    /// Selects an answer for questions. By default the accepting button is pressed.
    /// </summary>
    public Func<string, IReadOnlyList<DialogButton>, int>? Answer { get; set; }

    private static App App => App.Current ?? throw new InvalidOperationException("Application is not created");

    private AppHost(MainWindow window)
    {
        Window = window;

        MacPlatformManager.MessageHandler = (message, kind, buttons) =>
        {
            Messages.Add(message);
            TestContext.Out.WriteLine($"[{kind}] {message}");
            return Answer?.Invoke(message, buttons) ?? buttons.FirstOrDefault(button => button.IsDefault)?.Result ?? MessageDialog.NoResult;
        };
    }

    /// <summary>
    /// Creates and shows the main window. Opens the package if provided.
    /// </summary>
    /// <param name="language">Language selected in the settings. Null means the first start.</param>
    public static async Task<AppHost> StartAsync(string? package = null, int width = 1400, int height = 860, string? language = null)
    {
        // Settings must not leak from one test to another
        Directory.CreateDirectory(TestEnvironment.DataFolder);
        var settingsFile = Path.Combine(TestEnvironment.DataFolder, "usersettings.json");
        File.Delete(settingsFile);

        if (language != null)
        {
            File.WriteAllText(settingsFile, $$"""{ "Language": "{{language}}" }""");
        }

        FilmSearchWindow.Directory = new FakeFilmDirectory(); // Tests must not use the network
        var window = App.CreateMainWindow(package == null ? [] : [package]);
        window.Width = width;
        window.Height = height;

        AppSettings.Default.AskToSetTagsOnSave = false;
        window.Show();

        var host = new AppHost(window);

        if (package != null)
        {
            await host.WaitAsync(() => host.Main.ActiveDocument != null);
        }

        await host.LayoutAsync();
        return host;
    }

    /// <summary>
    /// Waits for a condition processing UI events.
    /// </summary>
    public async Task WaitAsync(Func<bool> condition, int timeoutMilliseconds = 15000)
    {
        var watch = Stopwatch.StartNew();

        while (!condition())
        {
            if (watch.ElapsedMilliseconds > timeoutMilliseconds)
            {
                throw new TimeoutException("Condition has not been met");
            }

            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10);
        }
    }

    /// <summary>
    /// Processes pending events and updates layout.
    /// </summary>
    public async Task LayoutAsync(int milliseconds = 50)
    {
        // On a slow computer the first pass can take all the time, but new controls appear only after several ones
        var minPassCount = Math.Min(5, 1 + milliseconds / 10);
        var watch = Stopwatch.StartNew();

        for (var pass = 0; pass < minPassCount || watch.ElapsedMilliseconds < milliseconds; pass++)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Thread.Sleep(TestEnvironment.SlowPause);
            await Task.Delay(10);
        }
    }

    /// <summary>
    /// Saves a screenshot when the screenshot folder is set.
    /// </summary>
    public async Task ScreenshotAsync(string name, TopLevel? target = null)
    {
        await LayoutAsync(250);

        if (TestEnvironment.ScreenshotFolder is not { Length: > 0 } folder)
        {
            return;
        }

        Directory.CreateDirectory(folder);
        using var frame = (target ?? Window).CaptureRenderedFrame();
        frame?.Save(Path.Combine(folder, name + ".png"), PngBitmapEncoderOptions.Default);
    }

    public void Dispose()
    {
        foreach (var document in Main.DocList.OfType<QDocument>().ToArray())
        {
            TestEnvironment.Export(document);
            document.Changed = false; // No questions about unsaved changes in tests
        }

        foreach (var workspace in Main.DocList.ToArray())
        {
            workspace.Dispose();
            Main.DocList.Remove(workspace);
        }

        Dispatcher.UIThread.RunJobs();
        Window.Close();
        App.Shutdown();
        Dispatcher.UIThread.RunJobs();
        MacPlatformManager.MessageHandler = null;
    }
}
