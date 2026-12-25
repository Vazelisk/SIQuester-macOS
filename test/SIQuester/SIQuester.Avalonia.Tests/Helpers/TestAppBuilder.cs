using Avalonia;
using Avalonia.Headless;
using NUnit.Framework;
using SIQuester.Mac.Services.Spelling;
using SIQuester.Mac.Tests.Helpers;
using System.Net;
using Utils;

[assembly: AvaloniaTestApplication(typeof(TestAppBuilder))]
[assembly: NonParallelizable]

// NUnit sets the culture of the test process for every test. The application works in Russian by default
[assembly: SetUICulture("ru-RU")]

namespace SIQuester.Mac.Tests.Helpers;

/// <summary>
/// Runs the real application on the headless platform with real rendering, so screenshots can be taken without a display.
/// </summary>
public static class TestAppBuilder
{
    public static AppBuilder BuildAvaloniaApp()
    {
        Environment.SetEnvironmentVariable("SIQUESTER_DATA_DIR", TestEnvironment.DataFolder);
        Browser.Opener = uri => TestContext.Out.WriteLine($"Opened: {uri}");
        HttpClient.DefaultProxy = new WebProxy("http://127.0.0.1:9", true); // Nothing is requested from real servers, local ones are available
        SpellingService.EngineFactory = null; // Dictionaries of macOS work only in the main thread of a real application

        return AppBuilder
            .Configure<App>()
            .UseSkia()
            .WithInterFont()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
    }
}
