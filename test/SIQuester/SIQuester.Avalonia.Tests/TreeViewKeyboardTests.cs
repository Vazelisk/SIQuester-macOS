using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using NUnit.Framework;
using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views.Tree;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Keyboard, clipboard and context menu of the tree.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class TreeViewKeyboardTests
{
    private static async Task<TreeHost> StartAsync(int rounds = 2, int themes = 2, int questions = 3)
    {
        var host = await TreeHost.StartAsync(TestPackages.CreateSimple(rounds, themes, questions));
        await host.SelectAsync(host.Package);
        return host;
    }

    private static void AssertActive(TreeHost host, IItemViewModel node)
    {
        Assert.That(NodeCommands.GetTitle(host.Document.ActiveNode!), Is.EqualTo(NodeCommands.GetTitle(node)));
        Assert.That(host.Document.ActiveNode, Is.EqualTo(node));
        Assert.That(host.Focused, Is.EqualTo(host.GetView(node)));
    }

    [AvaloniaTest]
    public async Task Arrows_MoveBetweenRows()
    {
        using var host = await StartAsync();
        var round = host.Package.Rounds[0];

        await host.PressAsync(Key.Up);
        AssertActive(host, host.Package);
        await host.PressAsync(Key.Down);
        AssertActive(host, round);
        Assert.That(AdornerLayer.GetAdornerLayer(host.GetView(round))!.Children, Is.Empty, "The row draws its own outline");
        await host.PressAsync(Key.Down);
        AssertActive(host, round.Themes[0]);

        await host.PressAsync(Key.Right);
        Assert.That(round.Themes[0].IsExpanded, Is.True);
        AssertActive(host, round.Themes[0]);
        await host.PressAsync(Key.Right);
        AssertActive(host, round.Themes[0].Questions[0]);

        await host.PressAsync(Key.Left);
        AssertActive(host, round.Themes[0]);
        await host.PressAsync(Key.Left);
        Assert.That(round.Themes[0].IsExpanded, Is.False);
        await host.PressAsync(Key.Left);
        AssertActive(host, round);

        await host.PressAsync(Key.End);
        AssertActive(host, host.Package.Rounds[1].Themes[1]);
        await host.PressAsync(Key.Home);
        AssertActive(host, host.Package);
    }

    [AvaloniaTest]
    public async Task Arrows_ScrollTree()
    {
        using var host = await TreeHost.StartAsync(TestPackages.CreateSimple(4, 10, 2), 1000, 500);
        await host.SelectAsync(host.Package);

        for (var i = 1; i < host.Rows.Count; i++)
        {
            await host.PressAsync(Key.Down);
            Assert.That(host.Document.ActiveNode, Is.EqualTo(host.Rows[i].Node));
            var bounds = host.GetView(host.Rows[i].Node).Bounds;
            Assert.That(bounds.Top >= 0 && bounds.Bottom <= host.Panel.Bounds.Height, Is.True, $"Row {i} must be visible: {bounds}");
        }

        await host.PressAsync(Key.PageUp);
        Assert.That(host.Rows.Items.First(row => row.Node == host.Document.ActiveNode).Index, Is.LessThan(host.Rows.Count - 5));
    }

    [AvaloniaTest]
    public async Task EnterAndF2_StartEditing()
    {
        using var host = await StartAsync();
        var theme = host.Package.Rounds[0].Themes[0];
        await host.SelectAsync(theme);

        await host.PressAsync(Key.Enter);
        var box = host.Find<TextBox>(theme, "nameBox");
        Assert.That(host.Focused, Is.EqualTo(box));
        Assert.That(box.SelectedText, Is.EqualTo("R1T1"));

        await host.PressAsync(Key.Escape);
        AssertActive(host, theme);
        await host.PressAsync(Key.F2);
        Assert.That(host.Focused, Is.EqualTo(box));

        theme.IsExpanded = true;
        await host.LayoutAsync();
        await host.SelectAsync(theme.Questions[0]);
        await host.PressAsync(Key.Enter);
        Assert.That(theme.Questions[0].IsExpanded, Is.True);
        Assert.That(host.GetView(theme.Questions[0]).IsKeyboardFocusWithin, Is.True);
    }

    [AvaloniaTest]
    public async Task Tab_GoesThroughEditors()
    {
        using var host = await StartAsync();
        var round = host.Package.Rounds[0];
        host.Find<TextBox>(round, "nameBox").Focus();

        await host.PressAsync(Key.Tab);
        await host.PressAsync(Key.Tab);
        Assert.That(host.Focused, Is.EqualTo(host.Find<TextBox>(round.Themes[0], "nameBox")), "Rows themselves are not stops");
        await host.PressAsync(Key.Tab);
        Assert.That(host.Focused, Is.EqualTo(host.Find<TextBox>(round.Themes[1], "nameBox")));

        // Shift+Tab from the first editor enters its row
        await host.PressAsync(Key.Tab, RawInputModifiers.Shift);
        await host.PressAsync(Key.Tab, RawInputModifiers.Shift);
        await host.PressAsync(Key.Tab, RawInputModifiers.Shift);
        Assert.That(host.Document.ActiveNode, Is.EqualTo(round).Or.EqualTo(round.Themes[0]));
    }

    [AvaloniaTest]
    [TestCase(Key.Back)]
    [TestCase(Key.Delete)]
    public async Task Delete_RemovesNode_AndActivatesNext(Key key)
    {
        using var host = await StartAsync();
        var theme = host.Package.Rounds[0].Themes[0];
        theme.IsExpanded = true;
        await host.LayoutAsync();
        var (first, second, third) = (theme.Questions[0], theme.Questions[1], theme.Questions[2]);
        await host.SelectAsync(second);

        await host.PressAsync(key);
        Assert.That(theme.Questions, Is.EqualTo(new[] { first, third }));
        AssertActive(host, third);

        // There is nothing after the last question, so the previous one is activated: the next press must not remove the whole theme
        await host.PressAsync(key);
        Assert.That(theme.Questions, Is.EqualTo(new[] { first }));
        AssertActive(host, first);

        host.Undo();
        host.Undo();
        Assert.That(theme.Questions, Is.EqualTo(new[] { first, second, third }));

        // Text fields handle the key themselves
        var box = host.Find<TextBox>(theme, "nameBox");
        box.Focus();
        box.SelectAll();
        await host.PressAsync(key);
        Assert.That(box.Text, Is.Null.Or.Empty);
        Assert.That(host.Package.Rounds[0].Themes, Has.Count.EqualTo(2));

        // The package cannot be removed
        await host.SelectAsync(host.Package);
        await host.PressAsync(key);
        Assert.That(host.Package.Rounds, Has.Count.EqualTo(2));
    }

    [AvaloniaTest]
    public async Task RemovedNode_DoesNotStayActive_AfterUndo()
    {
        using var host = await StartAsync();
        var round = host.Package.Rounds[0];
        await host.SelectAsync(round.Themes[0]);

        // The active copy disappears together with its row, and the user goes on with the original
        NodeCommands.Duplicate(round.Themes[0]);
        await host.LayoutAsync();
        AssertActive(host, round.Themes[1]);
        host.Undo();
        await host.LayoutAsync();
        AssertActive(host, round.Themes[0]);
        Assert.That(round.Themes[1].Model.Name, Is.EqualTo("R1T2"));

        // The last node is replaced by the previous one, as after deletion
        round.Themes[1].AddQuestion.Execute(null);
        await host.App.WaitAsync(() => host.Document.ActiveNode is QuestionViewModel);
        await host.LayoutAsync();
        host.Undo();
        await host.LayoutAsync();
        AssertActive(host, round.Themes[1].Questions[^1]);

        // The only node is replaced by its owner
        round.AddTheme.Execute(null);
        await host.LayoutAsync(200);
        var theme = round.Themes[^1];
        theme.Questions.Clear();
        theme.AddQuestion.Execute(null);
        await host.App.WaitAsync(() => host.Document.ActiveNode is QuestionViewModel question && question.OwnerTheme == theme);
        await host.LayoutAsync();
        host.Undo();
        await host.LayoutAsync();
        AssertActive(host, theme);
    }

    [AvaloniaTest]
    public async Task OptionArrows_MoveNode()
    {
        using var host = await StartAsync();
        var theme = host.Package.Rounds[0].Themes[0];
        theme.IsExpanded = true;
        await host.LayoutAsync();
        var before = host.GetXml();
        await host.SelectAsync(theme.Questions[0]);

        await host.PressAsync(Key.Down, RawInputModifiers.Alt);
        Assert.That(theme.Questions.Select(question => question.Right[0]), Is.EqualTo(new[] { "R1T1Q2", "R1T1Q1", "R1T1Q3" }));
        Assert.That(theme.Questions.Select(question => question.Model.Price), Is.EqualTo(new[] { 100, 200, 300 }), "Prices belong to places");
        AssertActive(host, theme.Questions[1]);

        await host.PressAsync(Key.Down, RawInputModifiers.Alt);
        await host.PressAsync(Key.Down, RawInputModifiers.Alt);
        Assert.That(theme.Questions[2].Right[0], Is.EqualTo("R1T1Q1"), "The last question stays in its place");
        AssertActive(host, theme.Questions[2]);

        host.Undo();
        host.Undo();
        Assert.That(host.GetXml(), Is.EqualTo(before));
    }

    [AvaloniaTest]
    public async Task MovedTheme_StaysExpanded()
    {
        using var host = await StartAsync();
        var round = host.Package.Rounds[0];
        round.Themes[0].IsExpanded = true;
        round.Themes[0].Questions[1].IsExpanded = true;
        await host.LayoutAsync();
        await host.SelectAsync(round.Themes[0]);

        await host.PressAsync(Key.Down, RawInputModifiers.Alt);
        Assert.That(round.Themes.Select(theme => theme.Model.Name), Is.EqualTo(new[] { "R1T2", "R1T1" }));
        Assert.That(round.Themes[1].IsExpanded, Is.True);
        Assert.That(round.Themes[1].Questions.Select(question => question.IsExpanded), Is.EqualTo(new[] { false, true, false }));
        AssertActive(host, round.Themes[1]);
    }

    [AvaloniaTest]
    public async Task CopyCutPaste_ProcessNodes()
    {
        using var host = await StartAsync();
        var (source, target) = (host.Package.Rounds[0].Themes[0], host.Package.Rounds[0].Themes[1]);
        source.IsExpanded = target.IsExpanded = true;
        await host.LayoutAsync();
        var before = host.GetXml();

        await host.SelectAsync(source.Questions[1]);
        await host.PressAsync(Key.C, RawInputModifiers.Control);
        await host.SelectAsync(target.Questions[0]);
        await host.PressAsync(Key.V, RawInputModifiers.Control);
        await host.App.WaitAsync(() => target.Questions.Count == 4);
        await host.LayoutAsync();
        Assert.That(target.Questions[1].Right[0], Is.EqualTo("R1T1Q2"), "A copy is inserted after the active question, as duplicates and frames are");
        Assert.That(target.Questions.Select(question => question.Model.Price), Is.EqualTo(new[] { 100, 200, 300, 400 }), "Prices are the same as after dragging");
        AssertActive(host, target.Questions[1]);

        await host.SelectAsync(source.Questions[1]);
        host.App.Window.Cut();
        await host.LayoutAsync();
        Assert.That(source.Questions, Has.Count.EqualTo(2));
        await host.SelectAsync(target);
        await host.PressAsync(Key.V, RawInputModifiers.Control);
        await host.App.WaitAsync(() => target.Questions.Count == 5);
        Assert.That(target.Questions[^1].Right[0], Is.EqualTo("R1T1Q2"));

        host.Undo();
        host.Undo();
        host.Undo();
        Assert.That(host.GetXml(), Is.EqualTo(before));
    }

    [AvaloniaTest]
    public async Task CommandsOfContextMenu_WorkWithNode()
    {
        using var host = await StartAsync();
        var round = host.Package.Rounds[0];
        var theme = round.Themes[0];
        theme.IsExpanded = true;
        await host.LayoutAsync();

        await ExecuteAsync(host, theme.Questions[0], "Добавить вопрос ниже");
        Assert.That(theme.Questions.Select(question => question.Right[0]), Is.EqualTo(new[] { "R1T1Q1", "", "R1T1Q2", "R1T1Q3" }));
        Assert.That(theme.Questions.Select(question => question.Model.Price), Is.EqualTo(new[] { 100, 200, 300, 400 }));
        Assert.That(host.GetView(theme.Questions[1]).IsKeyboardFocusWithin, Is.True);
        host.Undo();
        Assert.That(theme.Questions.Select(question => question.Model.Price), Is.EqualTo(new[] { 100, 200, 300 }));

        await ExecuteAsync(host, theme, "Дублировать");
        Assert.That(round.Themes.Select(item => item.Model.Name), Is.EqualTo(new[] { "R1T1", "R1T1", "R1T2" }));
        AssertActive(host, round.Themes[1]);
        host.Undo();

        await ExecuteAsync(host, round, "Добавить раунд выше");
        Assert.That(host.Package.Rounds.Select(item => item.Model.Name), Is.EqualTo(new[] { "3", "R1", "R2" }));
        host.Undo();

        await ExecuteAsync(host, round, "Свернуть всё внутри");
        Assert.That(theme.IsExpanded, Is.False);
        Assert.That(round.IsExpanded, Is.True);
        await ExecuteAsync(host, round, "Развернуть всё внутри");
        Assert.That(round.Themes.All(item => item.IsExpanded && item.Questions.All(question => question.IsExpanded)), Is.True);

        await ExecuteAsync(host, theme.Questions[0], "Сделать пустым");
        Assert.That(theme.Questions[0].Model.Price, Is.EqualTo(Question.InvalidPrice));
        host.Undo();

        await ExecuteAsync(host, theme, "Добавить пустой вопрос");
        Assert.That(theme.Questions[3].Model.Price, Is.EqualTo(Question.InvalidPrice));
        Assert.That(host.Document.ActiveNode, Is.EqualTo(theme.Questions[3]), "The new question can be far below");
        host.Undo();

        theme.Questions[0].Model.Price = 500;
        await ExecuteAsync(host, theme, "Отсортировать вопросы по стоимости");
        Assert.That(theme.Questions.Select(question => question.Right[0]), Is.EqualTo(new[] { "R1T1Q2", "R1T1Q3", "R1T1Q1" }));
        host.Undo();
        host.Undo();

        await ExecuteAsync(host, round, "Задать стоимости", "10 +10");
        Assert.That(round.Themes.Select(item => string.Join(" ", item.Questions.Select(question => question.Model.Price))), Is.EqualTo(new[] { "10 20 30", "10 20 30" }));
        host.Undo();
        Assert.That(theme.Questions[0].Model.Price, Is.EqualTo(100));

        await ExecuteAsync(host, theme.Questions[0], "Тип вопроса", "Для всех");
        Assert.That(theme.Questions[0].TypeName, Is.EqualTo(QuestionTypes.ForAll));
        host.Undo();

        await ExecuteAsync(host, theme, "Удалить тему");
        Assert.That(round.Themes, Has.Count.EqualTo(1));
        AssertActive(host, round.Themes[0]);
    }

    /// <summary>
    /// Opens the context menu of the row with the mouse and clicks its item. Items of submenus follow their owner.
    /// </summary>
    private static async Task ExecuteAsync(TreeHost host, IItemViewModel node, params string[] path)
    {
        await host.LayoutAsync();
        await host.ClickAsync(host.GetEmptyPoint(node), MouseButton.Right);
        Assert.That(host.Document.ActiveNode, Is.EqualTo(node), "The menu acts on the row under the pointer");

        foreach (var header in path)
        {
            var item = host.App.Window.GetMenuItem(header);
            Assert.That(item?.IsEffectivelyEnabled, Is.True, $"Menu item: {header}");
            await host.ClickAsync(item!);
        }

        await host.LayoutAsync();
    }

    [AvaloniaTest]
    public async Task ContextMenu_ContainsCommandsOfNode()
    {
        using var host = await StartAsync();
        await host.LayoutAsync();
        var round = host.Package.Rounds[0];

        string[] headers(IItemViewModel node) => [.. TreeContextMenu.Create(host.Document, node).Items.OfType<MenuItem>().Select(item => (string)item.Header!)];

        Assert.That(headers(host.Package), Is.EqualTo(new[] { "Добавить раунд", "Задать стоимости", "Вставить", "Развернуть всё внутри", "Свернуть всё внутри" }));

        Assert.That(headers(round.Themes[0]), Is.EqualTo(new[]
        {
            "Добавить вопрос", "Добавить пустой вопрос", "Добавить тему выше", "Добавить тему ниже", "Кадры из видео…",
            "Отсортировать вопросы по стоимости", "Перемешать вопросы и стоимости", "Задать стоимости",
            "Вырезать", "Копировать", "Вставить", "Дублировать", "Переместить выше", "Переместить ниже",
            "Развернуть всё внутри", "Свернуть всё внутри", "Удалить тему"
        }));

        Assert.That(headers(round.Themes[0].Questions[0]), Is.EqualTo(new[]
        {
            "Добавить вопрос выше", "Добавить вопрос ниже", "Кадры из видео…", "Предпросмотр вопроса", "Тип вопроса", "Найти фильм…", "Сделать пустым",
            "Вырезать", "Копировать", "Вставить", "Дублировать", "Переместить выше", "Переместить ниже",
            "Развернуть", "Удалить вопрос"
        }));

        var up = TreeContextMenu.Create(host.Document, round.Themes[0]).Items.OfType<MenuItem>().First(item => Equals(item.Header, "Переместить выше"));
        Assert.That(up.IsEnabled, Is.False, "The first theme cannot be moved up");
    }
}
