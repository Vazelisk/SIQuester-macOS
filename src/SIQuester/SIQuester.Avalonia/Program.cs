using Avalonia;
using SIQuester.Mac.Services;

namespace SIQuester.Mac;

internal static class Program
{
    /// <summary>
    /// Application entry point. Avalonia types must not be touched before <see cref="BuildAvaloniaApp" />.
    /// </summary>
    [STAThread]
    public static int Main(string[] args)
    {
        AppEnvironment.Initialize();

        try
        {
            return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }
        catch (Exception exc)
        {
            FileLog.Write("Fatal", nameof(Program), exc.ToString());
            throw;
        }
    }

    public static AppBuilder BuildAvaloniaApp() => AppBuilder
        .Configure<App>()
        .UsePlatformDetect()
        .With(new MacOSPlatformOptions { DisableDefaultApplicationMenuItems = true, ShowInDock = true })
        .With(new AvaloniaNativePlatformOptions { AppSandboxEnabled = false }) // Files are opened by their paths
        .WithInterFont()
        .LogToTrace();
}
