using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using NUnit.Framework;
using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views.Flat;
using SIQuester.Model;
using SIQuester.ViewModel;
using static SIQuester.Mac.Tests.FlatHost;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Commands of the context menu of tiles.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class FlatContextMenuTests
{
    private static string[] Themes(FlatHost host, int round) => [.. host.Package.Rounds[round].Themes.Select(theme => theme.Model.Name)];

    [AvaloniaTest]
    public async Task Menu_ContainsCommandsOfNode()
    {
        using var host = await FlatHost.StartAsync();

        async Task<string[]> open(IItemViewModel node)
        {
            var items = await host.OpenMenuAsync(node);
            Assert.That(host.Document.ActiveNode, Is.EqualTo(node), "The right button selects the tile");
            await host.App.ScreenshotAsync($"flat-menu-{node.GetType().Name}".ToLowerInvariant());
            await host.PressAsync(Key.Escape);
            Assert.That(host.AreTilesFocused, "The focus returns to tiles");
            return [.. items.Select(item => DocumentTestPage.GetTitle(item) + (item.IsEnabled ? "" : " (-)"))];
        }

        Assert.That(await open(host.Question(0, 0, 0)), Is.EqualTo(new[]
        {
            "Изменить",
            "Добавить вопрос слева", "Добавить вопрос справа", "Кадры из видео…",
            "Предпросмотр вопроса", "Тип вопроса", "Найти фильм…", "Сделать пустым",
            "Вырезать", "Копировать", "Вставить", "Дублировать",
            "Переместить левее (-)", "Переместить правее",
            "Удалить вопрос"
        }));

        Assert.That(await open(host.Question(0, 0, 8)), Does.Contain("Сделать непустым").And.Not.Contain("Предпросмотр вопроса").And.Not.Contain("Тип вопроса"));

        Assert.That(await open(host.Package.Rounds[0].Themes[1]), Is.EqualTo(new[]
        {
            "Изменить",
            "Добавить вопрос", "Добавить пустой вопрос", "Добавить тему выше", "Добавить тему ниже", "Кадры из видео…",
            "Отсортировать вопросы по стоимости", "Перемешать вопросы и стоимости", "Задать стоимости",
            "Вырезать", "Копировать", "Вставить (-)", "Дублировать",
            "Переместить выше", "Переместить ниже",
            "Удалить тему"
        }));

        Assert.That(await open(host.Package.Rounds[1]), Does.Contain("Добавить тему").And.Contain("Добавить раунд выше").And.Contain("Переместить ниже (-)").And.Contain("Удалить раунд"));
        Assert.That(await open(host.Package), Is.EqualTo(new[] { "Изменить", "Добавить раунд", "Задать стоимости", "Вставить (-)" }));
    }

    [AvaloniaTest]
    public async Task Captions_DependOnArrangement()
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(2, 2, 1), mode: FlatLayoutMode.List);

        async Task<string[]> open(IItemViewModel node)
        {
            var items = await host.OpenMenuAsync(node);
            await host.PressAsync(Key.Escape);
            return DocumentTestPage.GetTitles(items);
        }

        Assert.That(await open(host.Package.Rounds[0].Themes[0]), Does.Contain("Добавить тему справа").And.Contain("Переместить правее"));
        Assert.That(await open(host.Package.Rounds[0]), Does.Contain("Добавить раунд ниже").And.Contain("Переместить ниже"));

        AppSettings.Default.FlatLayoutMode = FlatLayoutMode.Table;
        AppSettings.Default.FlatScale = FlatScale.Round;
        await host.LayoutAsync();
        Assert.That(await open(host.Package.Rounds[0].Themes[0]), Does.Contain("Добавить тему ниже").And.Contain("Переместить ниже"));
        Assert.That(await open(host.Package.Rounds[0]), Does.Contain("Добавить раунд справа").And.Contain("Переместить правее"));
    }

    [AvaloniaTest]
    public async Task Neighbours_AreAdded_AndFocused()
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(1, 2, 2), edit: EditMode.FixedPanel);
        var before = host.GetXml();
        var theme = host.Package.Rounds[0].Themes[0];

        await host.ChooseAsync(theme.Questions[0], "Добавить вопрос справа");
        Assert.That(Answers(theme), Is.EqualTo(new[] { "R1T1Q1", "", "R1T1Q2" }));
        Assert.That(theme.Questions.Select(question => question.Model.Price), Is.EqualTo(new[] { 100, 200, 300 }), "Prices belong to places");
        Assert.That(host.Document.ActiveNode, Is.EqualTo(theme.Questions[1]));
        await host.TypeAsync("Новый вопрос");
        await host.PressAsync(Key.Escape);
        Assert.That(theme.Questions[1].Model.GetText(), Is.EqualTo("Новый вопрос"), "The new question can be typed at once");
        Assert.That(host.AreTilesFocused);

        await host.ChooseAsync(theme, "Добавить тему выше");
        await host.TypeAsync("Первая");
        await host.PressAsync(Key.Enter);
        Assert.That(Themes(host, 0), Is.EqualTo(new[] { "Первая", "R1T1", "R1T2" }));

        await host.ChooseAsync(host.Package.Rounds[0], "Добавить раунд ниже");
        await host.TypeAsync("Второй");
        await host.PressAsync(Key.Enter);
        Assert.That(host.Package.Rounds.Select(round => round.Model.Name), Is.EqualTo(new[] { "R1", "Второй" }));

        for (var i = 0; i < 6; i++)
        {
            host.Undo();
        }

        Assert.That(host.GetXml(), Is.EqualTo(before));
        Assert.That(host.Document.OperationsManager.Undo.CanBeExecuted, Is.False, "Every command and every typed text are single undo steps");
    }

    [AvaloniaTest]
    public async Task Nodes_AreDuplicatedAndMoved()
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(2, 2, 3));
        var before = host.GetXml();
        var theme = host.Package.Rounds[0].Themes[0];

        await host.ChooseAsync(theme.Questions[0], "Дублировать");
        Assert.That(Answers(theme), Is.EqualTo(new[] { "R1T1Q1", "R1T1Q1", "R1T1Q2", "R1T1Q3" }), "The copy is placed next to the original");
        Assert.That(host.Document.ActiveNode, Is.EqualTo(theme.Questions[1]));

        await host.ChooseAsync(theme.Questions[3], "Переместить левее");
        Assert.That(Answers(theme), Is.EqualTo(new[] { "R1T1Q1", "R1T1Q1", "R1T1Q3", "R1T1Q2" }));

        await host.ChooseAsync(host.Package.Rounds[0].Themes[1], "Переместить ниже");
        Assert.That(Themes(host, 1), Is.EqualTo(new[] { "R1T2", "R2T1", "R2T2" }), "The last theme passes to the next round, as with the keyboard");

        await host.ChooseAsync(host.Package.Rounds[1], "Переместить выше");
        Assert.That(host.Package.Rounds.Select(round => round.Model.Name), Is.EqualTo(new[] { "R2", "R1" }));
        Assert.That(host.Document.ActiveNode, Is.EqualTo(host.Package.Rounds[0]));

        for (var i = 0; i < 4; i++)
        {
            host.Undo();
        }

        await host.LayoutAsync();
        Assert.That(host.GetXml(), Is.EqualTo(before));
        Assert.That(host.Document.OperationsManager.Undo.CanBeExecuted, Is.False);
        Assert.That(host.Document.ActiveNode?.GetModel().Name, Is.EqualTo("R1T2").Or.EqualTo("R2"), "The selection stays in the package");
    }

    [AvaloniaTest]
    public async Task Properties_AreChanged()
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(1, 1, 3));
        var before = host.GetXml();
        var theme = host.Package.Rounds[0].Themes[0];

        await host.ChooseAsync(theme.Questions[1], "Тип вопроса", "С секретом");
        Assert.That(theme.Questions[1].TypeName, Is.EqualTo(QuestionTypes.Secret));

        await host.ChooseAsync(theme, "Задать стоимости", "10 +10");
        Assert.That(theme.Questions.Select(question => question.Model.Price), Is.EqualTo(new[] { 10, 20, 30 }));

        await host.ChooseAsync(theme.Questions[0], "Сделать пустым");
        Assert.That(theme.Questions[0].Model.Price, Is.EqualTo(Question.InvalidPrice));

        await host.ChooseAsync(theme.Questions[2], "Удалить вопрос");
        Assert.That(theme.Questions, Has.Count.EqualTo(2));

        await host.ChooseAsync(theme, "Изменить");
        Assert.That(host.FocusedElement, Is.TypeOf<TextBox>().With.Property(nameof(TextBox.Text)).EqualTo("R1T1"), "The panel is opened and the name can be typed");

        for (var i = 0; i < 4; i++)
        {
            host.Undo();
        }

        Assert.That(host.GetXml(), Is.EqualTo(before));
        Assert.That(host.Document.OperationsManager.Undo.CanBeExecuted, Is.False, "Every command is a single undo step");
    }

    [AvaloniaTest]
    public async Task CopiedNodes_ArePasted_ToEmptyPlaces()
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(1, 2, 2));
        var themes = host.Package.Rounds[0].Themes;

        await host.ChooseAsync(themes[0].Questions[1], "Копировать");
        await host.ChooseAsync(themes[1], "Вставить");
        await host.App.WaitAsync(() => themes[1].Questions.Count == 3);
        Assert.That(Answers(themes[1]), Is.EqualTo(new[] { "R1T2Q1", "R1T2Q2", "R1T1Q2" }));

        // The empty place to the right of tiles belongs to the theme, the place below them belongs to the package
        var row = host.View.FindDescendant<FlatRowView>(view => view.Cells.Any(cell => cell.Node == themes[1]))!;
        await ClickPlaceAsync(host, host.PointOf(row, 0.9));
        Assert.That(host.Document.ActiveNode, Is.EqualTo(themes[1]));
        Assert.That(DocumentTestPage.GetTitles(host.View.TileMenu!.Items.OfType<MenuItem>()), Does.Contain("Удалить тему"));
        await host.PressAsync(Key.Escape);

        await ClickPlaceAsync(host, host.PointOf(host.View, 0.5, 0.9));
        Assert.That(host.Document.ActiveNode, Is.EqualTo(host.Package));
        await host.PressAsync(Key.Escape);
    }

    private static async Task ClickPlaceAsync(FlatHost host, Point point)
    {
        Avalonia.Headless.HeadlessWindowExtensions.MouseMove(host.Window, point);
        Avalonia.Headless.HeadlessWindowExtensions.MouseDown(host.Window, point, MouseButton.Right);
        Avalonia.Headless.HeadlessWindowExtensions.MouseUp(host.Window, point, MouseButton.Right);
        await host.LayoutAsync();
    }
}
