using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Tools.Frames;
using SIQuester.Mac.Tools.Frames.Sources;
using SIQuester.Mac.Tools.Frames.Views;
using SIQuester.ViewModel;
using SkiaSharp;
using System.Collections.Concurrent;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Opens films which exist only by name: every frame is drawn and depends on the film and on time.
/// </summary>
internal sealed class FakeFilmEngine : IFrameEngine
{
    public static TimeSpan Duration { get; } = TimeSpan.FromMinutes(100);

    public const double FrameRate = 25;

    /// <summary>
    /// Length of a scene. All frames of a scene are similar.
    /// </summary>
    private const double SceneLength = 40;

    /// <summary>
    /// Can MKV files be opened.
    /// </summary>
    public bool KnowsMkv { get; set; } = true;

    /// <summary>
    /// Moments at which the file is damaged.
    /// </summary>
    public Func<TimeSpan, bool> IsDamaged { get; set; } = _ => false;

    /// <summary>
    /// Unexpected problem which happens when a frame is taken.
    /// </summary>
    public Func<string, Exception?> GetFailure { get; set; } = _ => null;

    /// <summary>
    /// Part of every scene without a picture.
    /// </summary>
    public Func<TimeSpan, bool> IsBlack { get; set; } = _ => false;

    /// <summary>
    /// Time of taking a frame.
    /// </summary>
    public TimeSpan Delay { get; set; }

    /// <summary>
    /// Films do not answer until the task is finished.
    /// </summary>
    public Task Gate { get; set; } = Task.CompletedTask;

    /// <summary>
    /// Names of opened files in the order of opening.
    /// </summary>
    public ConcurrentQueue<string> Opened { get; } = [];

    /// <summary>
    /// Names of files which are opened at the moment.
    /// </summary>
    public ConcurrentDictionary<string, int> Current { get; } = [];

    /// <summary>
    /// Moments of all taken frames.
    /// </summary>
    public ConcurrentQueue<(string Film, TimeSpan Time, int Size)> Captured { get; } = [];

    public async Task<IFrameSource> OpenAsync(string path, CancellationToken cancellationToken)
    {
        var name = Path.GetFileNameWithoutExtension(path);
        await Gate.WaitAsync(cancellationToken);

        if (name.StartsWith("broken", StringComparison.Ordinal))
        {
            throw new FrameSourceException(FrameSourceProblem.Broken, "Invalid data");
        }

        if (!KnowsMkv && Path.GetExtension(path) == ".mkv")
        {
            throw new FrameSourceException(FrameSourceProblem.UnknownFormat, "Unknown format");
        }

        Opened.Enqueue(name);
        Current.AddOrUpdate(name, 1, (_, count) => count + 1);
        return new Source(this, name);
    }

    private sealed class Source(FakeFilmEngine engine, string name) : IFrameSource
    {
        public VideoInfo Info { get; } = new(Duration, 1920, 800, FrameRate);

        public int Parallelism => 2;

        public async Task<FramePicture> CaptureAsync(TimeSpan position, int maxSize, CancellationToken cancellationToken)
        {
            await engine.Gate.WaitAsync(cancellationToken);
            await Task.Delay(engine.Delay, cancellationToken);

            var time = TimeSpan.FromSeconds(Math.Floor(position.TotalSeconds * FrameRate + 0.001) / FrameRate);
            if (engine.GetFailure(name) is { } failure)
            {
                throw failure;
            }

            if (engine.IsDamaged(time))
            {
                throw new FrameSourceException(FrameSourceProblem.Broken, "Invalid data");
            }

            engine.Captured.Enqueue((name, time, maxSize));
            var data = await Task.Run(() => Draw(name, time, Math.Min(maxSize, 960), engine.IsBlack(time)), cancellationToken);
            return new FramePicture(time, data);
        }

        public void Dispose() => engine.Current.AddOrUpdate(name, 0, (_, count) => count - 1);
    }

    /// <summary>
    /// Draws a landscape with a few figures.
    /// </summary>
    private static byte[] Draw(string film, TimeSpan time, int width, bool isBlack)
    {
        var height = width * 800 / 1920;
        using var bitmap = new SKBitmap(width, height);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Black);

        if (!isBlack)
        {
            // String.GetHashCode is different in every process
            var random = new Random(film.Sum(c => c * 31) + (int)(time.TotalSeconds / SceneLength) * 97);
            var hue = random.Next(360);

            using var paint = new SKPaint { IsAntialias = true };
            using var sky = SKShader.CreateLinearGradient(new SKPoint(0, 0), new SKPoint(0, height * 0.6f), [SKColor.FromHsv(hue, 55, 45), SKColor.FromHsv((hue + 40) % 360, 35, 90)], SKShaderTileMode.Clamp);
            paint.Shader = sky;
            canvas.DrawRect(0, 0, width, height, paint);
            paint.Shader = null;

            paint.Color = SKColor.FromHsv((hue + 200) % 360, 40, 25 + random.Next(20));
            var horizon = height * (0.55f + random.NextSingle() * 0.2f);
            canvas.DrawRect(0, horizon, width, height, paint);

            var shift = (float)(time.TotalSeconds % SceneLength / SceneLength) * width * 0.05f;

            for (var i = random.Next(1, 5); i > 0; i--)
            {
                var (x, size) = (random.NextSingle() * width * 0.9f + shift, height * (0.2f + random.NextSingle() * 0.35f));
                paint.Color = SKColor.FromHsv(random.Next(360), 60, 35 + random.Next(50));
                canvas.DrawRoundRect(x, horizon - size * 0.2f, size * 0.45f, size, size * 0.1f, size * 0.1f, paint);
                paint.Color = SKColor.FromHsv(28, 35, 60 + random.Next(35));
                canvas.DrawCircle(x + size * 0.22f, horizon - size * 0.35f, size * 0.18f, paint);
            }
        }

        canvas.Flush();
        return bitmap.Encode(SKEncodedImageFormat.Jpeg, 92).ToArray();
    }
}

/// <summary>
/// Opens the tool in the application and imitates work of the user.
/// </summary>
internal sealed class FrameGrabberHost : IDisposable
{
    public required AppHost App { get; init; }

    public required FakeFilmEngine Engine { get; init; }

    public FrameGrabberWindow Window { get; private set; } = null!;

    public FrameGrabberViewModel ViewModel => (FrameGrabberViewModel)Window.DataContext!;

    public QDocument Document => App.Document;

    public FilmViewModel Film => ViewModel.CurrentFilm!;

    public static async Task<FrameGrabberHost> StartAsync(string? package = null, int width = 1180, int height = 780, Func<QDocument, IItemViewModel?>? getNode = null)
    {
        // Settings must not leak from one test to another
        Directory.CreateDirectory(TestEnvironment.DataFolder);
        File.Delete(Path.Combine(TestEnvironment.DataFolder, "frames.json"));

        var engine = new FakeFilmEngine();
        FrameGrabberWindow.EngineFactory = _ => engine;
        var result = new FrameGrabberHost { App = await AppHost.StartAsync(package ?? TestPackages.CreateSimple(2, 2, 3)), Engine = engine };
        await result.OpenAsync(getNode?.Invoke(result.Document), width, height);
        return result;
    }

    /// <summary>
    /// Opens the window.
    /// </summary>
    public async Task OpenAsync(IItemViewModel? node = null, int width = 1180, int height = 780)
    {
        if (node == null)
        {
            FrameGrabber.Open(Document); // From the main menu
        }
        else
        {
            FrameGrabber.Open(Document, node); // From a context menu
        }

        Window = App.Window.OwnedWindows.OfType<FrameGrabberWindow>().Single();
        (Window.Width, Window.Height) = (width, height);
        await App.LayoutAsync();
    }

    /// <summary>
    /// Creates empty files: their content is drawn by the engine.
    /// </summary>
    public static string[] CreateFilms(params string[] names)
    {
        var folder = TestEnvironment.CreateFolder();

        return Array.ConvertAll(names, name =>
        {
            var path = Path.Combine(folder, name);
            File.WriteAllBytes(path, new byte[2_100_000]);
            return path;
        });
    }

    /// <summary>
    /// Drops files on the window as Finder does.
    /// </summary>
    public async Task DropAsync(params string[] paths) => await DropAsync(new Point(Window.Width / 2, Window.Height / 2), paths);

    public async Task DropAsync(Point point, params string[] paths)
    {
        var data = new DataTransfer();

        foreach (var path in paths)
        {
            data.Add(DataTransferItem.CreateFile(await GetItemAsync(path)));
        }

        Window.DragDrop(point, RawDragEventType.DragEnter, data, DragDropEffects.Copy);
        Window.DragDrop(point, RawDragEventType.DragOver, data, DragDropEffects.Copy);
        Window.DragDrop(point, RawDragEventType.Drop, data, DragDropEffects.Copy);
        await App.LayoutAsync();
    }

    private async Task<IStorageItem> GetItemAsync(string path) => Directory.Exists(path)
        ? (await Window.StorageProvider.TryGetFolderFromPathAsync(path))!
        : (await Window.StorageProvider.TryGetFileFromPathAsync(path))!;

    /// <summary>
    /// Waits until all frames are taken.
    /// </summary>
    public async Task WaitAsync()
    {
        try
        {
            await App.WaitAsync(IsIdle, 25000);
        }
        catch (TimeoutException)
        {
            await ScreenshotAsync("timeout");
            throw new TimeoutException(string.Join('\n', ViewModel.Films.Select(film => $"{film.FileName}: {film.State}, {film.Frames.Count(frame => frame.IsWaiting)}, {film.Storyboard.IsLoading}")
                .Append($"{ViewModel.Queue.IsWorking}, {ViewModel.Preview.IsLoading}, {ViewModel.IsAdding}, {ViewModel.Message}")));
        }

        await App.LayoutAsync();
    }

    private bool IsIdle() =>
        ViewModel is { HasFilms: true, Queue.IsWorking: false, IsAdding: false, Preview.IsLoading: false }
        && !ViewModel.Films.Any(film => film.State is FilmState.Waiting or FilmState.Working || film.Storyboard.IsLoading || film.Frames.Any(frame => frame.IsWaiting));

    public Task WaitAsync(Func<bool> condition) => App.WaitAsync(condition, 20000);

    public void Press(Key key, KeyModifiers modifiers = KeyModifiers.None)
    {
        var raw = (modifiers.HasFlag(KeyModifiers.Shift) ? RawInputModifiers.Shift : 0)
            | (modifiers.HasFlag(KeyModifiers.Alt) ? RawInputModifiers.Alt : 0)
            | (modifiers.HasFlag(KeyModifiers.Control) ? RawInputModifiers.Control : 0)
            | (modifiers.HasFlag(KeyModifiers.Meta) ? RawInputModifiers.Meta : 0);

        Window.KeyPress(key, raw, PhysicalKey.None, null);

        // The key could close the window
        if (Window.IsVisible)
        {
            Window.KeyRelease(key, raw, PhysicalKey.None, null);
        }

        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>
    /// Presses a shortcut with Cmd.
    /// </summary>
    public void PressCommand(Key key) => Press(key, PlatformKeys.CommandModifier);

    public void Type(string text)
    {
        Window.KeyTextInput(text);
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>
    /// Finds a visible control.
    /// </summary>
    public T Find<T>(Func<T, bool>? predicate = null) where T : Control =>
        Window.FindDescendant<T>(control => control.IsEffectivelyVisible && predicate?.Invoke(control) != false) ?? throw new InvalidOperationException($"{typeof(T).Name} is not found");

    public Button FindButton(string name) => Find<Button>(button => button.Name == name);

    public FrameTile FindTile(FrameViewModel frame) => Find<FrameTile>(tile => tile.DataContext == frame);

    private Point GetCenter(Control control) => control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), Window)!.Value;

    /// <summary>
    /// Clicks the centre of the control.
    /// </summary>
    public void Click(Control control, int count = 1) => Click(GetCenter(control), count);

    public void Click(Point point, int count = 1)
    {
        Window.MouseMove(point);

        for (var i = 0; i < count; i++)
        {
            Window.MouseDown(point, MouseButton.Left);
            Window.MouseUp(point, MouseButton.Left);
        }

        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>
    /// Drags one control over another one.
    /// </summary>
    /// <param name="source">Dragged control.</param>
    /// <param name="target">Control under the pointer at the end.</param>
    /// <param name="shift">Horizontal shift from the centre of the target.</param>
    public async Task DragAsync(Control source, Control target, double shift = 0)
    {
        var (from, to) = (GetCenter(source) + new Point(0, 12), GetCenter(target) + new Point(shift, 12));
        Window.MouseMove(from);
        Window.MouseDown(from, MouseButton.Left);
        Window.MouseMove(from + new Point(12, 0));
        Window.MouseMove(to);
        Window.MouseUp(to, MouseButton.Left);
        await App.LayoutAsync();
    }

    public Task ScreenshotAsync(string name) => App.ScreenshotAsync(name, Window);

    public void Dispose()
    {
        FrameGrabberWindow.EngineFactory = engines => engines;
        Window.Close();
        App.Dispose();
    }
}
