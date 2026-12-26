using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using NUnit.Framework;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views.Editors;
using SIQuester.Mac.Views.Spelling;
using SIQuester.Mac.Views.Tree;
using SIQuester.Model;
using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Spell checking must be invisible while everything is correct: no pauses, no extra memory.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class SpellingPerformanceTests
{
    [TearDown]
    public void TearDown() => FakeSpellingEngine.Uninstall();

    /// <summary>
    /// Creates a text of different words: "бабабада бабабака...".
    /// </summary>
    private static string CreateText(int wordCount, int wordsInLine = 12)
    {
        const string consonants = "бвгдклмнпрст";
        var words = Enumerable.Range(0, wordCount).Select(i => string.Concat(Enumerable.Range(0, 4).Select(j => $"{consonants[i / (int)Math.Pow(12, j) % 12]}а")));
        return string.Join("\n", words.Chunk(wordsInLine).Select(line => string.Join(" ", line)));
    }

    /// <summary>
    /// Input and drawing are processed between portions of a long check. A slow dictionary is used, so every portion contains only several words.
    /// </summary>
    [AvaloniaTest]
    public async Task LongText_IsCheckedInPortions()
    {
        var engine = FakeSpellingEngine.Install();
        using var page = await ImportTextPage.OpenAsync();
        await page.Host.WaitForDictionariesAsync();
        page.TextBox.Text = CreateText(2000);
        page.Host.Window.UpdateLayout(); // Without waiting: on a slow computer the check would start before the dictionary becomes slow

        var requestCount = 0;
        var portions = new List<int>();

        engine.Requesting = _ =>
        {
            requestCount++;
            var start = Stopwatch.GetTimestamp();

            while (Stopwatch.GetElapsedTime(start).TotalMilliseconds < 0.5)
            {
                Thread.SpinWait(10);
            }
        };

        page.TextBox.Focus();
        OnBreak();
        await page.Host.WaitForSpellingAsync();
        Assert.That(portions.Sum(), Is.EqualTo(2000));
        Assert.That(portions.Max(), Is.LessThan(20), "A portion is longer than 10 ms");

        // Every portion waits for other jobs of the interface
        void OnBreak()
        {
            portions.Add(requestCount);
            requestCount = 0;

            if (SpellCheck.Current!.IsActive)
            {
                Dispatcher.UIThread.Post(OnBreak, DispatcherPriority.Background);
            }
        }
    }

    /// <summary>
    /// On macOS the keyboard and the mouse wait until the dispatcher has nothing to do, but not longer than 50 ms. So it must have nothing to do between portions.
    /// </summary>
    [AvaloniaTest]
    public async Task LongText_LetsSystemProcessEvents()
    {
        var engine = FakeSpellingEngine.Install();
        using var page = await ImportTextPage.OpenAsync();
        await page.Host.WaitForDictionariesAsync();
        page.TextBox.Text = CreateText(500);
        page.Host.Window.UpdateLayout();

        engine.Requesting = _ => Thread.Sleep(1);
        page.TextBox.Focus();
        var checkedCounts = new HashSet<int>();
        Dispatcher.UIThread.Post(OnIdle, DispatcherPriority.SystemIdle);
        await page.Host.WaitForSpellingAsync();
        Assert.That(checkedCounts, Has.Count.GreaterThan(20), "The dispatcher was busy during the whole check");

        void OnIdle()
        {
            if (SpellCheck.Current!.IsActive)
            {
                checkedCounts.Add(engine.Requests.Count);
                Dispatcher.UIThread.Post(OnIdle, DispatcherPriority.SystemIdle);
            }
        }
    }

    /// <summary>
    /// The user pastes a large text for import and goes on typing.
    /// </summary>
    [AvaloniaTest]
    public async Task HugeText_DoesNotStopInterface([Values(12, 20_000)] int wordsInLine)
    {
        WindowsSpellingEngine.Install();
        using var page = await ImportTextPage.OpenAsync();
        await page.Host.WaitForDictionariesAsync();
        var text = CreateText(20_000, wordsInLine);

        // The field itself needs time to show such a text, so only the check is measured
        var field = new TextBox { Text = "" };
        SpellCheck.SetKind(field, Services.Spelling.SpellingKind.Text);
        var window = new Window { Content = field, Width = 300, Height = 200 };
        window.Show();
        field.Focus();
        await page.Host.WaitForSpellingAsync();

        var (first, firstPause) = await MeasureAsync(() => field.Text = text);
        Assert.That(SpellCheck.Current!.Mistakes, Has.Count.GreaterThan(15_000));
        var (second, secondPause) = await MeasureAsync(() => field.Text = text[..^1]);
        window.Close();

        TestContext.Out.WriteLine($"{wordsInLine} words in a line: first check {first:0} ms, longest pause {firstPause:0.0} ms; after an edit {second:0} ms, longest pause {secondPause:0.0} ms");
        Assert.That(Math.Max(firstPause, secondPause), Is.LessThan(150), "The computer can be busy, usually it is less than 20 ms");

        async Task<(double Time, double Pause)> MeasureAsync(Action change)
        {
            AppSettings.Default.SpellChecking = false;
            change();
            await page.Host.LayoutAsync();

            // The check starts at once, without waiting for the end of typing
            var (start, last, longest) = (Stopwatch.GetTimestamp(), 0.0, 0.0);
            AppSettings.Default.SpellChecking = true;
            OnBreak();
            await page.Host.WaitForSpellingAsync();
            return (last, longest);

            void OnBreak()
            {
                var now = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                (last, longest) = (now, Math.Max(longest, now - last));

                if (SpellCheck.Current!.IsActive)
                {
                    Dispatcher.UIThread.Post(OnBreak, DispatcherPriority.Background);
                }
            }
        }
    }

    /// <summary>
    /// A page contains hundreds of fields. Only the focused one costs something.
    /// </summary>
    [AvaloniaTest]
    public async Task OtherFields_CostNothing()
    {
        FakeSpellingEngine.Install();
        using var host = await TreeHost.StartAsync(TestPackages.CreateSimple(rounds: 2, themes: 3, questions: 10));
        await host.App.WaitForDictionariesAsync();
        NodeCommands.SetExpanded(host.Package, true, true);
        await host.LayoutAsync();

        var fields = host.View.GetVisualDescendants().OfType<TextBox>().Where(field => field.IsEffectivelyVisible).ToArray();
        Assert.That(fields, Has.Length.GreaterThan(20));
        Assert.That(SpellCheck.Current, Is.Null);

        for (var i = 0; i < 3; i++)
        {
            foreach (var field in fields)
            {
                field.Focus();
                await host.LayoutAsync(1);
            }
        }

        Assert.That(host.View.GetVisualDescendants().OfType<UnderlineLayer>(), Is.Empty, "There are no mistakes in the package");
        host.GetView(host.Package).Focus();
        Assert.That(SpellCheck.Current, Is.Null);
    }

    /// <summary>
    /// The page is closed while its field has the focus and unknown words are underlined.
    /// </summary>
    [AvaloniaTest]
    [TestCase(ViewMode.TreeFull)]
    [TestCase(ViewMode.Flat)]
    public async Task ClosedPage_IsReleased(ViewMode view)
    {
        FakeSpellingEngine.Install();
        using var host = await AppHost.StartAsync();
        await host.WaitForDictionariesAsync();
        AppSettings.Default.View = view;
        AppSettings.Default.Edit = EditMode.FixedPanel;
        var document = await OpenAndCloseAsync(host);

        for (var i = 0; i < 20 && document.IsAlive; i++)
        {
            await host.LayoutAsync(100);
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
        }

        Assert.That((SpellCheck.Current, document.IsAlive), Is.EqualTo(((FieldSpelling?)null, false)));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task<WeakReference> OpenAndCloseAsync(AppHost host)
    {
        host.Main.Open.Execute(TestPackages.CreateSimple(questions: 2));
        await host.WaitAsync(() => host.Main.ActiveDocument != null);
        var document = host.Document;
        var question = document.Package.Rounds[0].Themes[0].Questions[0];
        (question.Right[0], question.IsExpanded) = ("превет", true);
        document.Navigate.Execute(question);
        await host.LayoutAsync(300);

        var field = host.Window.GetVisualDescendants().OfType<AnswersView>().First(answers => answers.IsEffectivelyVisible).FindDescendant<TextBox>()!;
        field.Focus();
        await host.WaitForSpellingAsync();
        Assert.That(SpellingHost.GetUnderlined(field), Is.EqualTo(new[] { "превет" }));

        // The menu was used too
        await host.OpenMenuAsync(field, "превет");
        host.Press(Key.Escape);
        await host.WaitForSpellingAsync();

        document.Changed = false;
        await document.Close.ExecuteAsync(null);
        await host.WaitAsync(() => host.Main.DocList.Count == 0);
        return new WeakReference(document);
    }
}
