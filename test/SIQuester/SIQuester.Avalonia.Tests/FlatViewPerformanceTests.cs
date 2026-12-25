using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using NUnit.Framework;
using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Controls;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views;
using SIQuester.Mac.Views.Flat;
using SIQuester.Model;
using System.Diagnostics;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Large packages in the tiles view. Time limits have a big reserve: they catch only a wrong algorithm, not a slow computer.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class FlatViewPerformanceTests
{
    /// <summary>
    /// Copies a real package. They are not a part of the repository, so the tests which need them are skipped without it.
    /// </summary>
    private static string GetSample(string name)
    {
        var path = Path.Combine(TestEnvironment.SampleFolder, name);

        if (!File.Exists(path))
        {
            Assert.Ignore($"There is no {name}: set the SIQ_SAMPLES variable");
        }

        return TestEnvironment.CopyPackage(path);
    }

    private static bool ArePicturesLoaded(FlatCellView card) => card.GetVisualDescendants().OfType<MediaImage>().All(image => image.Source != null || image.HasError);

    /// <summary>
    /// Creates a package where every question is a sequence of pictures.
    /// </summary>
    private static async Task<string> CreateLargePackageAsync(int themes, int questions, int pictures)
    {
        var path = Path.Combine(TestEnvironment.CreateFolder(), "large.siq");

        using var stream = File.Create(path);
        using var document = SIDocument.Create("Большой пакет", "Автор", stream);
        var round = new Round { Name = "1" };
        document.Package.Rounds.Add(round);

        for (var t = 1; t <= themes; t++)
        {
            var theme = new Theme { Name = $"Тема {t}" };
            round.Themes.Add(theme);

            for (var q = 1; q <= questions; q++)
            {
                var question = TestPackages.CreateQuestion(q * 100, "Что это?", $"Ответ {t}-{q}");
                theme.Questions.Add(question);

                for (var p = 1; p <= pictures; p++)
                {
                    var name = $"{t}_{q}_{p}.png";
                    await document.Images.AddFileAsync(name, new MemoryStream(TestPackages.Picture));
                    question.Parameters[QuestionParameterNames.Question].ContentValue!.Add(new ContentItem { Type = ContentTypes.Image, IsRef = true, Value = name, Duration = TimeSpan.FromSeconds(5) });
                }
            }
        }

        document.Save();
        return path;
    }

    [AvaloniaTest]
    public async Task LargePackage_CreatesOnlyVisibleRows()
    {
        using var host = await FlatHost.StartAsync(await CreateLargePackageAsync(100, 5, 6), FlatScale.Question);
        var rows = host.View.TilesLayout.Rows.Count;
        Assert.That(rows, Is.EqualTo(102));

        int realized() => host.View.GetVisualDescendants().OfType<FlatRowView>().Count();
        Assert.That(realized(), Is.LessThan(20));

        var watch = Stopwatch.StartNew();
        host.Document.Navigate.Execute(host.Question(0, 99, 4));
        await host.App.WaitAsync(() => host.View.FindCell(host.Question(0, 99, 4)) != null);
        TestContext.Out.WriteLine($"Jump to the end: {watch.ElapsedMilliseconds} ms");
        Assert.That(realized(), Is.LessThan(20));

        // A change of one question must not create all rows again
        watch.Restart();
        host.Question(0, 99, 4).Model.Price = 777;
        await host.App.WaitAsync(() => host.Cell(host.Question(0, 99, 4)).FindDescendant<TextBlock>(text => text.Classes.Contains("price"))!.Text == "777");
        Assert.That(watch.ElapsedMilliseconds, Is.LessThan(1500 * TestEnvironment.TimeFactor));
    }

    [AvaloniaTest]
    public async Task UserPackage_IsOpenedFast([Values(FlatScale.Round, FlatScale.Theme, FlatScale.Question)] FlatScale scale, [Values] FlatLayoutMode mode)
    {
        var package = GetSample("full.siq");
        using var host = await FlatHost.StartAsync(package, scale, mode, EditMode.FixedPanel);

        // The first view of the process compiles code and loads styles, so the second one is measured
        var page = host.View.FindAncestor<DocumentView>()!;
        await host.App.WaitAsync(() => host.View.GetVisualDescendants().OfType<QuestionCardView>().All(card => ArePicturesLoaded(card)));
        var watch = Stopwatch.StartNew();
        var view = new FlatDocView();
        page.contentHost.Child = view;
        page.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        var time = watch.ElapsedMilliseconds;

        Assert.That(view.GetVisualDescendants().OfType<FlatCellView>().Count(), Is.GreaterThan(10));
        await host.App.ScreenshotAsync($"user-{scale}-{mode}".ToLowerInvariant());
        TestContext.Out.WriteLine($"{scale} {mode}: {time} ms");
        Assert.That(time, Is.LessThan(1500 * TestEnvironment.TimeFactor), "Milliseconds");
    }

    [AvaloniaTest]
    public async Task UserPackage_ShowsThumbnails()
    {
        using var host = await FlatHost.StartAsync(GetSample("draft.siq"), FlatScale.Question, FlatLayoutMode.List);
        await host.App.WaitAsync(() => ArePicturesLoaded(host.Cell(host.Question(0, 0, 0))));
        Assert.That(host.Cell(host.Question(0, 0, 0)).GetVisualDescendants().OfType<MediaImage>().Count(), Is.EqualTo(6));
        await host.App.ScreenshotAsync("user-draft");
    }

    [AvaloniaTest]
    public async Task Selection_FollowsPressedArrow()
    {
        using var host = await FlatHost.StartAsync(GetSample("full.siq"), edit: EditMode.FixedPanel);
        await host.ClickAsync(host.Question(0, 0, 0));
        var panel = FlatHost.Find<NodeEditPanel>(host.View);
        var shown = new HashSet<object?>();
        panel.LayoutUpdated += (_, _) => shown.Add(panel.Node);

        // The system repeats the key while it is pressed. Editors of questions which are passed by must not be created.
        // Events are raised directly: the headless window also performs background jobs after every key
        for (var i = 0; i < 20; i++)
        {
            var tiles = (Control)host.FocusedElement!;
            tiles.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Source = tiles, Key = Key.Right });
            Dispatcher.UIThread.RunJobs(DispatcherPriority.Input);
        }

        Assert.That(host.Document.ActiveNode, Is.EqualTo(host.Question(0, 4, 0)));
        Assert.That(host.Cell(host.Question(0, 4, 0)).Classes, Does.Contain("selected"));
        await host.LayoutAsync();
        Assert.That(panel.Node, Is.EqualTo(host.Question(0, 4, 0)));
        Assert.That(shown, Has.Count.LessThan(5));
    }
}
