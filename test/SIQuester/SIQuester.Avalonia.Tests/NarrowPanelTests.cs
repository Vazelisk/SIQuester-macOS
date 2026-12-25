using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using NUnit.Framework;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views.Editors;

namespace SIQuester.Mac.Tests;

/// <summary>
/// All editors of a question in the narrow panel of the tiles view.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class NarrowPanelTests
{
    /// <summary>
    /// Shows all questions of the demo package in the width of the narrow panel.
    /// </summary>
    [TestCase(256)]
    [TestCase(376)]
    [AvaloniaTest]
    public async Task AllEditors_FitNarrowPanel(int width)
    {
        using var host = await EditorHost.StartAsync(TestEnvironment.CopyPackage(TestEnvironment.DemoPackage), 1600, 1000);
        var questions = host.Document.Package.Rounds[0].Themes.SelectMany(theme => theme.Questions).ToArray();

        foreach (var (index, group) in questions.Chunk(1600 / (width + 20) * 2).Index())
        {
            host.Clear();
            var place = new WrapPanel { ItemSpacing = 16, LineSpacing = 16 };

            foreach (var question in group)
            {
                place.Children.Add(new StackPanel
                {
                    Width = width,
                    DataContext = question,
                    Children = { new QuestionParametersView { ImageSize = 120 }, new AnswersView { Margin = new Thickness(0, 8, 0, 0) } }
                });
            }

            await host.ShowAsync(place, questions[0]);
            await host.LayoutAsync(200);
            await host.ScreenshotAsync($"editors-panel-{width}-{index + 1}");

            foreach (var editors in place.Children)
            {
                PageLayout.AssertNothingIsCut(editors);
            }
        }
    }
}
