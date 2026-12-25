using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using NUnit.Framework;
using SIQuester.Model;

namespace SIQuester.Mac.Tests.Helpers;

/// <summary>
/// Simulates user actions in windows of package tools.
/// </summary>
internal static class ToolInput
{
    /// <summary>
    /// Copies a real package. Skips the test if there is no such package.
    /// </summary>
    public static string GetSample(string name)
    {
        var path = Path.Combine(TestEnvironment.SampleFolder, name);

        if (!File.Exists(path))
        {
            Assert.Ignore("The sample package is not available");
        }

        return TestEnvironment.CopyPackage(path);
    }

    public static void Press(TopLevel window, Key key, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        window.KeyPress(key, modifiers, PhysicalKey.None, null);

        if (window.IsVisible) // The key could close the window
        {
            window.KeyRelease(key, modifiers, PhysicalKey.None, null);
        }

        Dispatcher.UIThread.RunJobs();
    }

    public static void Click(TopLevel window, Visual target, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        var point = target.TranslatePoint(new Point(target.Bounds.Width / 2, target.Bounds.Height / 2), window)
            ?? throw new InvalidOperationException("The element is not visible");

        window.MouseMove(point, modifiers);
        window.MouseDown(point, MouseButton.Left, modifiers);
        window.MouseUp(point, MouseButton.Left, modifiers);
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>
    /// Checks that visible controls are inside the window and are not cut.
    /// </summary>
    public static void AssertVisible(TopLevel window, params ReadOnlySpan<Control> controls)
    {
        foreach (var control in controls)
        {
            var origin = control.TranslatePoint(default, window) ?? throw new InvalidOperationException($"{control.Name} is not in the window");
            var bounds = new Rect(origin, control.Bounds.Size);

            Assert.That(control.IsEffectivelyVisible, Is.True, control.Name);
            Assert.That(new Rect(window.ClientSize).Contains(bounds), Is.True, $"{control.Name} is outside of the window: {bounds}");
            Assert.That(bounds.Width, Is.GreaterThanOrEqualTo(control.DesiredSize.Width - control.Margin.Left - control.Margin.Right - 0.5), $"{control.Name} is cut");
        }
    }

    /// <summary>
    /// Takes a screenshot in the dark theme.
    /// </summary>
    public static async Task DarkScreenshotAsync(AppHost host, string name, TopLevel window)
    {
        AppSettings.Default.Theme = ThemeOption.Dark;
        await host.ScreenshotAsync(name, window);
        AppSettings.Default.Theme = ThemeOption.Light;
        await host.LayoutAsync();
    }
}
