using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using NUnit.Framework;
using SIPackages.Core;
using SIQuester.Mac.Controls;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views.Flat;
using SIQuester.Model;
using SIQuester.ViewModel;
using static SIQuester.Mac.Tests.FlatHost;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Appearance of tiles at all scales: names, prices, content of questions, marks of unfinished parts, tooltips.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class FlatAppearanceTests
{
    [AvaloniaTest]
    public async Task AllScalesAndLayouts_AreShown(
        [Values(FlatScale.Round, FlatScale.Theme, FlatScale.Question)] FlatScale scale,
        [Values(FlatLayoutMode.Table, FlatLayoutMode.List)] FlatLayoutMode mode)
    {
        using var host = await FlatHost.StartAsync(scale: scale, mode: mode, edit: EditMode.FloatPanel);
        await host.ClickAsync(scale == FlatScale.Round ? host.Package.Rounds[0].Themes[1] : host.Question(0, 0, 1));
        await host.App.ScreenshotAsync($"flat-{scale}-{mode}".ToLowerInvariant());

        // Every visible cell is inside its row and cells do not overlap
        foreach (var row in host.View.GetVisualDescendants().OfType<FlatRowView>())
        {
            var cells = row.Cells.Where(cell => cell.Cell.Kind != FlatCellKind.RoundPanel).OrderBy(cell => cell.Bounds.X).ToArray();

            for (var i = 1; i < cells.Length; i++)
            {
                Assert.That(cells[i].Bounds.X, Is.GreaterThanOrEqualTo(cells[i - 1].Bounds.Right), $"{row.Row.Data.Kind}: {cells[i].Cell.Kind}");
            }
        }
    }

    [AvaloniaTest]
    public async Task Themes_ChangeColours([Values] ThemeOption theme)
    {
        using var host = await FlatHost.StartAsync(scale: FlatScale.Question, theme: theme);
        await host.ClickAsync(host.Question(0, 0, 0));
        await host.App.ScreenshotAsync($"flat-colours-{theme}".ToLowerInvariant());

        AppSettings.Default.FlatScale = FlatScale.Theme;
        await host.LayoutAsync();
        await host.App.ScreenshotAsync($"flat-colours-{theme}-tiles".ToLowerInvariant());
    }

    [AvaloniaTest]
    public async Task Tiles_ShowPricesTypesAndEmptyQuestions()
    {
        using var host = await FlatHost.StartAsync();
        var theme = host.Package.Rounds[0].Themes[0];

        Assert.That(ShownPrices(host, theme), Is.EqualTo(new[] { "100", "200", "300", "400", "500", "600", "700", "800", "", "900", "1000", "1100" }));

        string[] classes(int index) => [.. host.Cell(theme.Questions[index]).Classes.Where(name => name is "stake" or "secret" or "noRisk" or "forAll" or "stakeAll")];
        Assert.That(classes(0), Is.Empty);
        Assert.That(classes(1), Is.EqualTo(new[] { "stake" }));
        Assert.That(classes(2), Is.EqualTo(new[] { "secret" }));
        Assert.That(classes(7), Is.EqualTo(new[] { "noRisk" }));
        Assert.That(classes(10), Is.EqualTo(new[] { "stakeAll" }));
        Assert.That(classes(11), Is.EqualTo(new[] { "forAll" }));
        Assert.That(host.Cell(host.Package.Rounds[1]).Classes, Does.Contain("final"));
    }

    [AvaloniaTest]
    public async Task EmptyPackage_OffersToAddRound()
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(0));
        var button = FlatHost.FindButton(host.View, "Добавить раунд");
        await host.App.ScreenshotAsync("flat-no-rounds");

        await host.ClickAsync(button);
        Assert.That(host.Package.Rounds, Has.Count.EqualTo(1));
        Assert.That(host.Document.ActiveNode, Is.EqualTo(host.Package.Rounds[0]));
        Assert.That(button.IsEffectivelyVisible, Is.False);
        Assert.That(host.AreTilesFocused);

        host.Undo();
        await host.LayoutAsync();
        Assert.That(button.IsEffectivelyVisible);
    }

    [AvaloniaTest]
    public async Task Card_ShowsContentAndAnswers()
    {
        using var host = await FlatHost.StartAsync(scale: FlatScale.Question, mode: FlatLayoutMode.List, height: 2400);

        string text(QuestionViewModel question) => string.Join("|", host.Cell(question).GetVisualDescendants().OfType<TextBlock>().Select(block => block.Text));

        var secret = text(host.Question(0, 0, 4));
        Assert.That(secret, Does.Contain("С секретом"));
        Assert.That(secret, Does.Contain("Тема|Новая тема"));
        Assert.That(secret, Does.Contain("Режим передачи|Кому угодно"));
        Assert.That(secret, Does.Contain("Стоимость|100–1000 с шагом 200"));
        Assert.That(text(host.Question(0, 0, 8)), Is.EqualTo("(пустой)"));

        var picture = host.Cell(host.Question(0, 1, 2));
        await host.App.WaitAsync(() => picture.FindDescendant<MediaImage>()?.Source != null);
        Assert.That(text(host.Question(0, 1, 2)), Does.EndWith("Устный комментарий для изображения|Изображение"));

        var options = host.Cell(host.Question(0, 2, 0)).GetVisualDescendants().OfType<Border>().Where(border => border.Classes.Contains("option")).ToArray();
        Assert.That(options, Has.Length.EqualTo(4));
        Assert.That(options.Single(option => option.Classes.Contains("right")).FindDescendant<TextBlock>()!.Text, Is.EqualTo("C"));

        Assert.That(text(host.Question(0, 2, 1)), Does.EndWith("100 ± 5"));
        Assert.That(text(host.Question(0, 3, 2)), Does.EndWith("Мини-игра (HTML)"));
    }

    [AvaloniaTest]
    public async Task UnfinishedQuestions_AreMarked()
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(1, 1, 5), edit: EditMode.FixedPanel);
        var questions = host.Package.Rounds[0].Themes[0].Questions;

        string[] marks(QuestionViewModel question) =>
            [.. host.Cell(question).GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Ellipse>().Select(mark => mark.Classes.Last())];

        Assert.That(questions.SelectMany(marks), Is.Empty);

        questions[0].Right[0] = "";
        questions[1].Parameters.First().Value.ContentValue![0].Model.Value = " ";
        questions[2].Parameters.First().Value.ContentValue!.Add(new ContentItemViewModel(new SIPackages.ContentItem { Type = ContentTypes.Image, IsRef = true, Value = "нет.png" }));
        questions[3].SwitchEmpty.Execute(null);
        await host.LayoutAsync();

        Assert.That(marks(questions[0]), Is.EqualTo(new[] { "noAnswer" }));
        Assert.That(marks(questions[1]), Is.EqualTo(new[] { "noContent" }));
        Assert.That(marks(questions[2]), Is.EqualTo(new[] { "missingFile" }));
        Assert.That(marks(questions[3]), Is.Empty, "An empty question is not an unfinished one");

        var mark = host.Cell(questions[2]).FindDescendant<Avalonia.Controls.Shapes.Ellipse>()!;
        Assert.That(ToolTip.GetTip(mark), Is.EqualTo("Нет в пакете: нет.png"));
        await host.App.ScreenshotAsync("flat-marks");

        AppSettings.Default.FlatScale = FlatScale.Round;
        await host.LayoutAsync();
        var theme = host.Cell(host.Package.Rounds[0].Themes[0]).FindDescendant<Avalonia.Controls.Shapes.Ellipse>()!;
        Assert.That(theme.IsVisible);
        Assert.That(ToolTip.GetTip(theme)!.ToString()!.ReplaceLineEndings("|"), Is.EqualTo("Вопросов без содержимого: 1|Вопросов без ответа: 1|Вопросов с отсутствующими файлами: 1"));

        AppSettings.Default.FlatScale = FlatScale.Question;
        await host.LayoutAsync();
        await host.App.ScreenshotAsync("flat-marks-cards");
        Assert.That(host.Cell(questions[0]).GetVisualDescendants().OfType<TextBlock>().Select(block => block.Text), Does.Contain("Нет правильного ответа"));
    }

    [AvaloniaTest]
    public async Task ToolTip_ShowsQuestion_WhenItIsAllowed()
    {
        using var host = await FlatHost.StartAsync();
        var cell = host.Cell(host.Question(0, 1, 2));

        ToolTip.SetIsOpen(cell, true);
        await host.LayoutAsync();
        Assert.That(ToolTip.GetIsOpen(cell));
        var texts = ((Control)ToolTip.GetTip(cell)!).GetVisualDescendants().OfType<TextBlock>().Select(block => block.Text).ToArray();
        Assert.That(texts, Does.Contain("300").And.Contain("Изображение"));
        ToolTip.SetIsOpen(cell, false);

        AppSettings.Default.ShowToolTips = false;
        ToolTip.SetIsOpen(cell, true);
        Assert.That(ToolTip.GetIsOpen(cell), Is.False);

        // Long names can be cut off, so full names are always available
        var title = host.Cell(host.Package.Rounds[0].Themes[1]);
        ToolTip.SetIsOpen(title, true);
        Assert.That(ToolTip.GetIsOpen(title));
        Assert.That(ToolTip.GetTip(title), Is.EqualTo("Контент вопросов"));
    }

    /// <summary>
    /// The card of a question covers tiles of the next themes, but they can be clicked at once as in the original.
    /// </summary>
    /// <param name="step">Distance between two positions of the pointer: they are sent 60 times per second.</param>
    [AvaloniaTest]
    public async Task Click_SelectsTile_CoveredWithCard([Values(8, 40)] int step)
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(1, 6, 5));
        var (start, target) = (host.Cell(host.Question(0, 0, 1)), host.Cell(host.Question(0, 3, 3)));
        var (from, path) = (host.PointOf(start), host.PointOf(target) - host.PointOf(start));
        await OpenCardAsync(host, start, from + path);

        for (var i = step; i < path.Y; i += step)
        {
            host.Window.MouseMove(from + path * i / path.Y);
            await host.LayoutAsync(16);
        }

        host.Window.MouseMove(from + path);
        host.Window.MouseDown(from + path, MouseButton.Left);
        host.Window.MouseUp(from + path, MouseButton.Left);
        Assert.That(host.Document.ActiveNode, Is.EqualTo(host.Question(0, 3, 3)));
    }

    /// <summary>
    /// There is no space below the tile, so its card is opened above the pointer and covers it.
    /// </summary>
    [AvaloniaTest]
    public async Task Click_SelectsTile_CoveredWithItsOwnCard()
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(1, 6, 5), width: 900, height: 440);
        var question = host.Package.Rounds[0].Themes.Select(theme => theme.Questions[1]).Last(item => host.PointOf(host.Cell(item)).Y < 430);
        var point = host.PointOf(host.Cell(question));
        await OpenCardAsync(host, host.Cell(question), point);

        host.Window.MouseDown(point, MouseButton.Left);
        host.Window.MouseUp(point, MouseButton.Left);
        Assert.That(host.Document.ActiveNode, Is.EqualTo(question));
    }

    /// <summary>
    /// Creation of a card for every tile going under the pointer would make scrolling ten times slower.
    /// </summary>
    [AvaloniaTest]
    public async Task Card_IsHidden_WhileTilesAreScrolled()
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(3, 8, 5), width: 900, height: 600);
        var tile = host.Cell(host.Question(0, 5, 1));
        var point = host.PointOf(tile);
        await OpenCardAsync(host, tile, point + new Point(0, 40));

        for (var i = 0; i < 3; i++)
        {
            host.Window.MouseWheel(point, new Vector(0, -1));
            await host.LayoutAsync();
            Assert.That(host.Window.GetVisualDescendants().OfType<ToolTip>(), Is.Empty);
        }

        // The pointer moves again
        host.Window.MouseMove(point + new Point(1, 0));
        var next = (host.Window.InputHitTest(point) as Visual)!.FindAncestorOfType<FlatCellView>(true)!;
        Assert.That(next, Is.Not.EqualTo(tile));
        await host.App.WaitAsync(() => ToolTip.GetIsOpen(next));
    }

    /// <summary>
    /// The pointer rests while the user works with the keyboard.
    /// </summary>
    [AvaloniaTest]
    public async Task Card_DoesNotHideTile_SelectedWithArrows()
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(1, 6, 5));
        await host.ClickAsync(host.Question(0, 2, 1));
        await OpenCardAsync(host, host.Cell(host.Question(0, 1, 1)), host.PointOf(host.Cell(host.Question(0, 3, 1))));

        await host.PressAsync(Key.Down);
        Assert.That(host.Document.ActiveNode, Is.EqualTo(host.Question(0, 3, 1)));
        Assert.That(host.Window.GetVisualDescendants().OfType<ToolTip>(), Is.Empty);
    }

    private static async Task OpenCardAsync(FlatHost host, Control tile, Point coveredPoint)
    {
        host.Window.MouseMove(host.PointOf(tile));
        await host.App.WaitAsync(() => ToolTip.GetIsOpen(tile));
        await host.LayoutAsync();
        var card = ((Control)ToolTip.GetTip(tile)!).FindAncestorOfType<ToolTip>()!;
        Assert.That(new Rect(card.TranslatePoint(default, host.Window)!.Value, card.Bounds.Size).Contains(coveredPoint), "The card covers the point");
    }

    [Test]
    public void Durations_AreDescribedTogether()
    {
        static TimeSpan[] seconds(params double[] values) => [.. values.Select(TimeSpan.FromSeconds)];
        Assert.That(QuestionCardContent.GetSequenceText(seconds(0, 0)), Is.Null);
        Assert.That(QuestionCardContent.GetSequenceText(seconds(5, 5, 5)), Is.EqualTo("3 × 5 с = 15 с"));
        Assert.That(QuestionCardContent.GetSequenceText(seconds(2.5, 4)), Is.EqualTo("6,5 с"));
        Assert.That(QuestionCardContent.GetSequenceText(seconds(20, 20, 20, 20)), Is.EqualTo("4 × 20 с = 1 мин 20 с"));
    }
}
