using Avalonia;
using Avalonia.Headless.NUnit;
using NUnit.Framework;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views.Tree;
using SIQuester.Model;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Nothing is cut off in windows of different sizes. Screenshots are saved when their folder is set.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class TreeViewLayoutTests
{
    [AvaloniaTest]
    [TestCase(1400, 860, false, ThemeOption.Light)]
    [TestCase(1100, 700, true, ThemeOption.DarkGray)]
    [TestCase(760, 600, false, ThemeOption.Dark)]
    [TestCase(760, 600, true, ThemeOption.Light)]
    public async Task DemoPackage_FitsWindow(int width, int height, bool isSideOpened, ThemeOption theme)
    {
        using var host = await TreeHost.StartAsync(TestEnvironment.CopyPackage(TestEnvironment.DemoPackage), width, height);
        AppSettings.Default.Theme = theme;
        host.Document.SideIndex = 2;
        host.Document.IsSideOpened = isSideOpened;

        foreach (var item in host.Package.Rounds.SelectMany(round => round.Themes))
        {
            item.IsExpanded = true;
        }

        await CheckAsync(host, $"layout-{width}{(isSideOpened ? "-side" : "")}");
    }

    [AvaloniaTest]
    public async Task LongTexts_AreWrapped()
    {
        using var host = await TreeHost.StartAsync(TestPackages.CreateSimple(1, 1, 2), 760, 600);
        var theme = host.Package.Rounds[0].Themes[0];
        var name = string.Join(' ', Enumerable.Repeat("Очень длинное название", 12));

        host.Package.Model.Name = host.Package.Rounds[0].Model.Name = theme.Model.Name = name;
        host.Package.Model.ContactUri = "https://example.com/" + new string('a', 100);
        host.Package.Rounds[0].Model.Type = "очень-необычный-тип-раунда-другой-программы";
        theme.Questions[0].Right[0] = name;
        NodeCommands.GetBody(theme.Questions[0])![0].Model.Value = name;
        theme.IsExpanded = true;

        await CheckAsync(host, "layout-long");
    }

    /// <summary>
    /// Goes through the whole tree and checks every screen.
    /// </summary>
    private static async Task CheckAsync(TreeHost host, string name)
    {
        await host.LayoutAsync();
        host.Panel.Offset = default;

        for (var page = 1; ; page++)
        {
            await host.ScreenshotAsync($"{name}-{page}");
            PageLayout.AssertNothingIsCut(host.View);

            foreach (var view in host.Panel.RealizedViews.Where(view => view.Row!.Node is QuestionViewModel))
            {
                Assert.That(view.Bounds.Height, Is.LessThan(160), $"A short form must be short: {NodeCommands.GetTitle(view.Row!.Node)}");
            }

            if (host.Panel.Offset.Y >= host.Panel.Extent.Height - host.Panel.Viewport.Height - 1)
            {
                break;
            }

            host.Panel.Offset += new Vector(0, host.Panel.Viewport.Height - 60);
            await host.LayoutAsync();
        }
    }
}
