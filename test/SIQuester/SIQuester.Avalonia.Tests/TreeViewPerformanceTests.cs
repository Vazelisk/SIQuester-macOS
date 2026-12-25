using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.Threading;
using NUnit.Framework;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views;
using SIQuester.Mac.Views.Tree;
using SIQuester.ViewModel;
using System.Diagnostics;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Speed of the tree with large packages. Time limits have a large reserve: tests are also executed on slow computers and in parallel.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class TreeViewPerformanceTests
{
    /// <summary>
    /// Maximum time of opening and of expanding everything in milliseconds. The goal is 1500.
    /// </summary>
    private const int OpenLimit = 4500;

    /// <summary>
    /// Maximum median time of a scrolling step in milliseconds. The goal is 16.
    /// </summary>
    private const int ScrollLimit = 50;

    /// <summary>
    /// Maximum median time of a pressed key in milliseconds. It includes toolbars, breadcrumbs and drawing. The goal is 50.
    /// </summary>
    private const int KeyLimit = 200;

    private static void Log(string text)
    {
        TestContext.Out.WriteLine(text);

        if (TestEnvironment.ScreenshotFolder is { Length: > 0 } folder)
        {
            File.AppendAllLines(Path.Combine(folder, "performance.txt"), [text]);
        }
    }

    [AvaloniaTest]
    public async Task RealPackage_IsFast()
    {
        var sample = Path.Combine(TestEnvironment.SampleFolder, "full.siq");

        if (!File.Exists(sample))
        {
            Assert.Ignore("There is no large package: set the SIQ_SAMPLES variable");
        }

        await CheckAsync(TestEnvironment.CopyPackage(sample), "real");
    }

    [AvaloniaTest]
    public async Task GeneratedPackage_IsFast() => await CheckAsync(FramePackages.Create(themes: 20, questions: 5, frames: 6), "generated");

    private static async Task CheckAsync(string package, string name)
    {
        using var host = await TreeHost.StartAsync(package);
        CheckOpening(host, name);
        await host.ScreenshotAsync(name);

        // Questions in the short form
        foreach (var theme in host.Package.Rounds.SelectMany(round => round.Themes))
        {
            theme.IsExpanded = true;
        }

        await CheckScrollingAsync(host, $"{name}, short questions", 100, 40);
        await CheckKeyboardAsync(host, $"{name}, short questions");
        await host.ScreenshotAsync(name + "-questions");

        // All editors
        var watch = Stopwatch.StartNew();
        NodeCommands.SetExpanded(host.Package, true, true);
        host.App.Window.UpdateLayout();
        Log($"{name}: all questions are expanded in {watch.ElapsedMilliseconds} ms");
        Assert.That(watch.ElapsedMilliseconds, Is.LessThan(OpenLimit * TestEnvironment.TimeFactor));

        await CheckScrollingAsync(host, $"{name}, complete questions", 200, 40);
        await CheckKeyboardAsync(host, $"{name}, complete questions");
        await host.ScreenshotAsync(name + "-editors");
    }

    /// <summary>
    /// Creates one more view of the opened document: nothing else is measured this way.
    /// </summary>
    private static void CheckOpening(TreeHost host, string name)
    {
        var parent = host.App.Window.FindDescendant<Panel>(panel => panel.Name == "workspaces")!;
        var watch = Stopwatch.StartNew();
        var view = new TreeDocView { DataContext = host.Document };
        parent.Children.Add(view);
        host.App.Window.UpdateLayout();
        watch.Stop();
        parent.Children.Remove(view);

        Log($"{name}: opened in {watch.ElapsedMilliseconds} ms");
        Assert.That(watch.ElapsedMilliseconds, Is.LessThan(OpenLimit * TestEnvironment.TimeFactor));
        Assert.That(host.Panel.RealizedViews.Count(), Is.LessThan(45), "Only visible rows must be created");
    }

    /// <summary>
    /// Scrolls the whole tree and measures every step.
    /// </summary>
    private static async Task CheckScrollingAsync(TreeHost host, string name, double step, int maxRows)
    {
        var times = new List<double>();
        var rows = 0;

        host.Panel.Offset = default;
        host.App.Window.UpdateLayout();

        while (host.Panel.Offset.Y < host.Panel.Extent.Height - host.Panel.Viewport.Height - 1)
        {
            var watch = Stopwatch.StartNew();
            host.Panel.Offset += new Vector(0, step);
            host.App.Window.UpdateLayout();
            times.Add(watch.Elapsed.TotalMilliseconds);
            rows = Math.Max(rows, host.Panel.RealizedViews.Count());

            if (times.Count % 20 == 0)
            {
                await host.LayoutAsync(10); // Pictures are loaded meanwhile
            }
        }

        Report(name, "scrolling", times, ScrollLimit, $", rows {rows} of {host.Rows.Count}");
        Assert.That(host.TryGetView(host.Rows[^1].Node), Is.Not.Null, "The end has been reached");
        Assert.That(rows, Is.LessThan(maxRows));
        Assert.That(host.Panel.Children, Has.Count.LessThan(2 * maxRows), "Controls must be reused");
    }

    /// <summary>
    /// Goes through the tree with the keyboard: toolbars and other parts of the page follow the active node.
    /// </summary>
    private static async Task CheckKeyboardAsync(TreeHost host, string name)
    {
        host.Panel.Offset = default;
        await host.LayoutAsync();
        await host.SelectAsync(host.Package);
        var times = new List<double>();

        for (var i = 0; i < 60; i++)
        {
            var watch = Stopwatch.StartNew();
            host.App.Window.KeyPress(Key.Down, RawInputModifiers.None, PhysicalKey.None, null);
            Dispatcher.UIThread.RunJobs();
            host.App.Window.UpdateLayout();
            times.Add(watch.Elapsed.TotalMilliseconds);
        }

        Report(name, "keyboard", times, KeyLimit);
        Assert.That(host.Document.ActiveNode, Is.EqualTo(host.Rows[60].Node));
    }

    private static void Report(string name, string action, List<double> times, int limit, string details = "")
    {
        times.Sort();
        var median = times[times.Count / 2];
        Log($"{name}, {action}: {times.Count} steps, median {median:0.0} ms, 95% {times[times.Count * 95 / 100]:0.0} ms, maximum {times[^1]:0.0} ms{details}");
        Assert.That(median, Is.LessThan(limit * TestEnvironment.TimeFactor));
    }
}
