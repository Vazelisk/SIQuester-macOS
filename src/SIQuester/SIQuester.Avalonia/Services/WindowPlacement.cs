using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using System.Text.Json;

namespace SIQuester.Mac.Services;

/// <summary>
/// Remembers size and position of the main window between launches.
/// </summary>
internal sealed class WindowPlacement
{
    /// <summary>
    /// Saved values. Size and position belong to the window in its normal state.
    /// </summary>
    private sealed record State(int X, int Y, double Width, double Height, bool IsMaximized);

    /// <summary>
    /// The window can be moved only by its title.
    /// </summary>
    private const int TitleHeight = 20;

    /// <summary>
    /// macOS animates zooming and switching to the full screen: the window gets all intermediate sizes first
    /// and learns about its new state only at the end. Such sizes must not replace the normal one.
    /// </summary>
    private static readonly TimeSpan AnimationTime = TimeSpan.FromSeconds(2);

    private readonly DispatcherTimer _timer = new() { Interval = AnimationTime };
    private readonly Window _window;
    private PixelPoint _position;
    private Size _size;

    private static string StateFile => Path.Combine(AppEnvironment.DataFolder, "window.json");

    /// <summary>
    /// State to which a minimized window must return.
    /// </summary>
    public WindowState VisibleState { get; private set; }

    private WindowPlacement(Window window)
    {
        _window = window;

        _timer.Tick += (_, _) =>
        {
            _timer.Stop();
            Remember();
        };
    }

    /// <summary>
    /// Restores the window which has not been shown yet and saves its placement when it is closed.
    /// </summary>
    public static WindowPlacement Attach(Window window)
    {
        var placement = new WindowPlacement(window);
        placement.Restore();

        window.Opened += (_, _) => placement.Remember();
        window.Resized += (_, _) => placement.RememberLater();
        window.PositionChanged += (_, _) => placement.RememberLater();
        window.Closing += (_, _) => placement.Remember();
        window.Closed += (_, _) => placement.Save();

        window.PropertyChanged += (_, e) =>
        {
            if (e.Property == Window.WindowStateProperty && window.WindowState is WindowState.Normal or WindowState.Maximized)
            {
                placement.VisibleState = window.WindowState;
            }
        };

        return placement;
    }

    private void RememberLater()
    {
        _timer.Stop();
        _timer.Start();
    }

    private void Remember()
    {
        if (_window is { IsVisible: true, WindowState: WindowState.Normal })
        {
            _position = _window.Position;
            _size = _window.ClientSize;
        }
    }

    private void Restore()
    {
        if (Load() is not { } state)
        {
            return;
        }

        _window.Width = Math.Max(state.Width, _window.MinWidth);
        _window.Height = Math.Max(state.Height, _window.MinHeight);

        // The display could be disconnected
        var title = new PixelPoint(state.X + (int)(state.Width / 2), state.Y + TitleHeight);

        if (_window.Screens.All.Any(screen => screen.WorkingArea.Contains(title)))
        {
            _window.WindowStartupLocation = WindowStartupLocation.Manual;
            _window.Position = new PixelPoint(state.X, state.Y);
        }

        if (state.IsMaximized)
        {
            _window.WindowState = VisibleState = WindowState.Maximized;
        }

        _position = new PixelPoint(state.X, state.Y);
        _size = new Size(state.Width, state.Height);
    }

    private static State? Load()
    {
        try
        {
            return File.Exists(StateFile) ? JsonSerializer.Deserialize<State>(File.ReadAllText(StateFile)) : null;
        }
        catch (Exception exc) when (exc is IOException or UnauthorizedAccessException or JsonException)
        {
            FileLog.Write("Warning", nameof(WindowPlacement), exc.Message);
            return null;
        }
    }

    private void Save()
    {
        _timer.Stop();

        if (_size.Width <= 0)
        {
            return;
        }

        try
        {
            var isMaximized = _window.WindowState == WindowState.FullScreen || VisibleState == WindowState.Maximized;
            var state = new State(_position.X, _position.Y, _size.Width, _size.Height, isMaximized);
            File.WriteAllText(StateFile, JsonSerializer.Serialize(state));
        }
        catch (Exception exc) when (exc is IOException or UnauthorizedAccessException)
        {
            FileLog.Write("Warning", nameof(WindowPlacement), exc.Message);
        }
    }
}
