using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using NUnit.Framework;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views.Editors;
using SIQuester.ViewModel;
using System.Diagnostics;

namespace SIQuester.Mac.Tests;

/// <summary>
/// The document view creates editors for many questions at once, so they must be light.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class EditorPerformanceTests
{
    private const int WarmUpCount = 120;
    private const int MeasuredCount = 40;

    /// <summary>
    /// The goal is 15 ms for the release build on a modern computer. Tests run without optimizations and possibly on a slow machine.
    /// </summary>
    private const double LimitMilliseconds = 120;

    private static StackPanel CreateEditors(QuestionViewModel question) => new()
    {
        Children =
        {
            new QuestionParametersView { DataContext = question },
            new AnswersView { DataContext = question },
            new InfoView { DataContext = question }
        }
    };

    [AvaloniaTest]
    public async Task Question_WithSixImages_IsCreatedQuickly()
    {
        using var host = await EditorHost.StartAsync(EditorHost.CreateFrames(20));
        var questions = host.Document.Package.Rounds[0].Themes[0].Questions;
        var place = await host.ShowAsync(new Border(), host.Question);
        var times = new List<double>();
        var visualCount = 0;

        for (var i = 0; i < WarmUpCount + MeasuredCount; i++)
        {
            var watch = Stopwatch.StartNew();
            var editors = CreateEditors(questions[i % questions.Count]);
            place.Child = editors;
            place.UpdateLayout();
            watch.Stop();

            if (i >= WarmUpCount)
            {
                times.Add(watch.Elapsed.TotalMilliseconds);
            }

            visualCount = editors.GetVisualDescendants().Count();
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }

        times.Sort();
        TestContext.Out.WriteLine($"PERF median {times[times.Count / 2]:F1} ms, min {times[0]:F1}, max {times[^1]:F1}, visuals {visualCount}");
        Assert.That(times[times.Count / 2], Is.LessThan(LimitMilliseconds * TestEnvironment.TimeFactor));
    }
}
