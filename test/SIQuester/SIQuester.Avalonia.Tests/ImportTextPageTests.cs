using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using NUnit.Framework;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views.Workspaces.TextImport;
using SIQuester.Model;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Look of the text import page in different themes and window sizes.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class ImportTextPageTests
{
    [AvaloniaTest]
    [TestCase(ThemeOption.Light, 1400, 860)]
    [TestCase(ThemeOption.Dark, 1100, 700)]
    [TestCase(ThemeOption.DarkGray, 760, 600)]
    [TestCase(ThemeOption.Light, 760, 600)]
    public async Task AllSteps_FitWindow(ThemeOption theme, int width, int height)
    {
        using var page = await ImportTextPage.OpenAsync(width: width, height: height);
        AppSettings.Default.Theme = theme;
        await CheckAsync("empty");

        await page.StartAsync(ImportTextPage.TextWithProblems);
        await CheckAsync("templates");

        await page.ClickAsync("autoButton");
        await CheckAsync("detected");

        await page.ClickAsync("goButton");
        await CheckAsync("problem");
        CheckRepair("skipAllButton");

        // The last question of a theme is followed by the name of the next one
        await page.ClickAsync("skipButton");
        await CheckAsync("problem-last");
        CheckRepair("skipButton");

        // Everything required for the repair must be visible at once
        void CheckRepair(string button)
        {
            foreach (var control in new Control[] { page.FragmentBox, page.View.Get<Button>(button), page.TemplateBox(TemplateKind.Question) })
            {
                Assert.That(page.IsReachable(control), Is.True, control.Name);
            }
        }

        async Task CheckAsync(string step)
        {
            await page.Host.ScreenshotAsync($"import-{step}-{theme}-{width}");
            PageLayout.AssertNothingIsCut(page.View);
        }
    }
}
