using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Platform;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using NUnit.Framework;
using SIPackages.Core;
using SIQuester.Mac.Controls;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Tools.Validation;
using SIQuester.Mac.Views;
using SIQuester.Mac.Views.Editors;
using SIQuester.Mac.Views.Tree;
using SIQuester.Model;
using SIQuester.ViewModel;
using System.Reflection;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Everyday work of an author: small mistakes are cancelled with Cmd+Z, and nothing unexpected is left in the package after that.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class EverydayTests
{
    /// <summary>
    /// Opens the package and expands its first question.
    /// </summary>
    private static async Task<(TreeHost Host, TestUser User, QuestionViewModel Question)> StartAsync(string? package = null)
    {
        var host = await TreeHost.StartAsync(package ?? TestPackages.CreateSimple());
        var theme = host.Package.Rounds[0].Themes[0];
        theme.IsExpanded = true;
        theme.Questions[0].IsExpanded = true;
        await host.LayoutAsync(200);
        return (host, new TestUser(host.App), theme.Questions[0]);
    }

    private static TextBox GetBox(Visual parent, string? text = null) =>
        parent.FindDescendant<TextBox>(box => box.IsEffectivelyVisible && (text == null || box.Text == text)) ?? throw new AssertionException($"There is no field \"{text}\"");

    private static bool CanUndo(TreeHost host) => host.Document.OperationsManager.Undo.CanBeExecuted;

    #region Undo of new items

    /// <summary>
    /// For the game an empty right answer means that any answer is right.
    /// </summary>
    [AvaloniaTest]
    public async Task UndoneAnswer_DisappearsCompletely()
    {
        var (host, user, question) = await StartAsync();
        using var _ = host;
        var before = host.GetXml();
        var answers = host.GetView(question).FindDescendant<TextListEditor>()!;

        await host.ClickAsync(GetBox(answers));
        await host.PressAsync(Key.End);
        await host.PressAsync(Key.Enter);
        await user.TypeAsync("RIO");
        await host.SelectAsync(question.OwnerTheme!);
        Assert.That(question.Right, Is.EqualTo(new[] { "R1T1Q1", "RIO" }));

        await user.PressAsync(Key.Z, command: true);
        Assert.That(question.Right, Is.EqualTo(new[] { "R1T1Q1" }));
        Assert.That(host.GetXml(), Is.EqualTo(before));
        Assert.That(CanUndo(host), Is.False);

        // The answer returns without moving the focus to it
        await user.PressAsync(Key.Z, command: true, shift: true);
        await host.LayoutAsync(200);
        Assert.That(question.Right, Is.EqualTo(new[] { "R1T1Q1", "RIO" }));
        Assert.That(host.Focused, Is.Not.InstanceOf<TextBox>());
    }

    [AvaloniaTest]
    public async Task ExtraAnswer_IsCancelled_AndTypingGoesOn()
    {
        var (host, user, question) = await StartAsync();
        using var _ = host;
        await host.ClickAsync(GetBox(host.GetView(question).FindDescendant<TextListEditor>()!));
        await host.PressAsync(Key.End);
        await host.PressAsync(Key.Enter);
        await user.PressAsync(Key.Z, command: true);
        await host.LayoutAsync(200);
        await user.TypeAsync("!");
        await host.SelectAsync(question.OwnerTheme!);
        Assert.That(question.Right, Is.EqualTo(new[] { "R1T1Q1!" }));
    }

    /// <summary>
    /// Commands of toolbars add an empty author or the word "Comment" in order to show a field for them.
    /// </summary>
    [AvaloniaTest]
    public async Task AddedInfo_IsSingleStep([Values("Авторы", "Источники", "Комментарии", "Комментарии ведущему", "Неправильные ответы")] string command)
    {
        var (host, user, question) = await StartAsync();
        using var _ = host;
        var before = host.GetXml();

        // The field is left empty
        await host.SelectAsync(question);
        await user.ClickAsync(command);
        await host.LayoutAsync(200);
        Assert.That((host.Focused as TextBox)?.Text, Is.Empty);
        await host.SelectAsync(question.OwnerTheme!);
        await host.LayoutAsync(200);
        Assert.That(host.GetXml(), Is.EqualTo(before));
        Assert.That(CanUndo(host), Is.False, "There is nothing to undo");

        // The field is filled
        await host.SelectAsync(question);
        await user.ClickAsync(command);
        await host.LayoutAsync(200);
        await user.TypeAsync("Текст");
        await host.SelectAsync(question.OwnerTheme!);
        var after = host.GetXml();
        Assert.That(after, Does.Contain(">Текст<"));
        await user.PressAsync(Key.Z, command: true);
        Assert.That(host.GetXml(), Is.EqualTo(before));
        Assert.That(CanUndo(host), Is.False);
        await user.PressAsync(Key.Z, command: true, shift: true);
        Assert.That(host.GetXml(), Is.EqualTo(after));
    }

    /// <summary>
    /// The command has been chosen by mistake: Cmd+Z cancels it and does not touch the previous change.
    /// </summary>
    [AvaloniaTest]
    public async Task EmptyComment_IsCancelled_WithUndo([Values("Комментарии", "Комментарии ведущему")] string command)
    {
        var (host, user, question) = await StartAsync();
        using var _ = host;
        question.OwnerTheme!.Model.Name = "Кино";
        var before = host.GetXml();
        await host.SelectAsync(question);
        await user.ClickAsync(command);
        await host.LayoutAsync(200);
        await user.PressAsync(Key.Z, command: true);
        await host.LayoutAsync(200);
        Assert.That(host.GetXml(), Is.EqualTo(before));
        await host.SelectAsync(question.OwnerTheme);
        Assert.That(host.GetXml(), Is.EqualTo(before));
        await user.PressAsync(Key.Z, command: true);
        Assert.That(question.OwnerTheme.Model.Name, Is.EqualTo("R1T1"));
    }

    [AvaloniaTest]
    public async Task PastedAnswers_AreSingleStep()
    {
        var (host, user, question) = await StartAsync();
        using var _ = host;
        var clipboard = host.App.Window.Clipboard!;
        var answers = host.GetView(question).FindDescendant<TextListEditor>()!;
        await Avalonia.Input.Platform.ClipboardExtensions.SetTextAsync(clipboard, "Рио\r\nRIO\r\nРио (2011)");
        await host.ClickAsync(GetBox(answers));
        await user.PressAsync(Key.A, command: true);
        await user.PressAsync(Key.V, command: true);
        Assert.That(question.Right, Is.EqualTo(new[] { "Рио", "RIO", "Рио (2011)" }));
        await user.PressAsync(Key.Z, command: true);
        Assert.That(question.Right, Is.EqualTo(new[] { "R1T1Q1" }));

        // A part of a line is pasted as it is
        await Avalonia.Input.Platform.ClipboardExtensions.SetTextAsync(clipboard, " (2010)\n");
        await host.ClickAsync(GetBox(answers));
        await host.PressAsync(Key.End);
        await user.PressAsync(Key.V, command: true);
        await host.SelectAsync(question.OwnerTheme!);
        Assert.That(question.Right, Is.EqualTo(new[] { "R1T1Q1 (2010)" }));
    }

    #endregion

    #region Selection after undo

    /// <summary>
    /// The question returns to its old place, and the user goes on working with it: Backspace must not delete its neighbour.
    /// </summary>
    [AvaloniaTest]
    public async Task UndoneMove_KeepsSelection([Values] bool isTree, [Values("Переместить ниже", "Дублировать")] string command)
    {
        using var host = await TreeHost.StartAsync(TestPackages.CreateSimple(rounds: 2, themes: 2, questions: 4));
        var user = new TestUser(host.App);
        var themes = host.Package.Rounds[0].Themes;
        themes[0].IsExpanded = themes[1].IsExpanded = true;
        NodeCommands.Show(host.Document, themes[0].Questions[1]);

        if (!isTree)
        {
            AppSettings.Default.View = ViewMode.Flat;
        }

        await host.LayoutAsync(300);
        await ExecuteMenuAsync(host, "Элемент", command);
        Assert.That(GetActiveAnswer(host), Is.EqualTo("R1T1Q2"));
        await user.PressAsync(Key.Z, command: true);
        await host.LayoutAsync(200);

        // A removed copy gives the selection back to its original
        Assert.That(GetActiveAnswer(host), Is.EqualTo("R1T1Q2"));
        await user.PressAsync(Key.Z, command: true, shift: true);
        await host.LayoutAsync(200);

        if (command == "Переместить ниже")
        {
            Assert.That((GetActiveAnswer(host), themes[0].Questions.IndexOf((QuestionViewModel)host.Document.ActiveNode!)), Is.EqualTo(("R1T1Q2", 2)));
        }
    }

    [AvaloniaTest]
    public async Task UndoneDragging_KeepsSelection()
    {
        using var host = await TreeHost.StartAsync(TestPackages.CreateSimple(rounds: 1, themes: 2, questions: 3));
        var themes = host.Package.Rounds[0].Themes;
        themes[0].IsExpanded = themes[1].IsExpanded = true;
        await host.LayoutAsync(200);
        await host.DragAsync(host.GetEmptyPoint(themes[0].Questions[2]), host.GetEmptyPoint(themes[1].Questions[0], 0.1));
        Assert.That(FlatHost.Answers(themes[1]), Is.EqualTo(new[] { "R1T1Q3", "R1T2Q1", "R1T2Q2", "R1T2Q3" }));
        host.Undo();
        await host.LayoutAsync(200);
        Assert.That(GetActiveAnswer(host), Is.EqualTo("R1T1Q3"));
        Assert.That((host.Focused as TreeRowView)?.Row?.Node, Is.EqualTo(themes[0].Questions[2]));
    }

    /// <summary>
    /// The whole theme or round has been moved, and a question inside its copy has been selected after that.
    /// </summary>
    [AvaloniaTest]
    public async Task UndoneMoveOfOwner_KeepsSelectedQuestion([Values] bool isRound)
    {
        using var host = await TreeHost.StartAsync(TestPackages.CreateSimple(rounds: 3, themes: 3, questions: 3));
        var user = new TestUser(host.App);
        var rounds = host.Package.Rounds;
        NodeCommands.Show(host.Document, isRound ? rounds[0] : rounds[0].Themes[0]);
        await host.LayoutAsync(200);
        await ExecuteMenuAsync(host, "Элемент", "Переместить ниже");
        var question = (isRound ? rounds[1].Themes[2] : rounds[0].Themes[1]).Questions[1];
        var answer = question.Right[0];
        NodeCommands.Show(host.Document, question);
        await host.LayoutAsync(200);

        foreach (var isRedo in new[] { false, true })
        {
            await user.PressAsync(Key.Z, command: true, shift: isRedo);
            await host.LayoutAsync(300);
            Assert.That(GetActiveAnswer(host), Is.EqualTo(answer));
            Assert.That((host.Focused as TreeRowView)?.Row?.Node, Is.EqualTo(host.Document.ActiveNode));
        }
    }

    /// <summary>
    /// The theme must not become selected: one more Backspace would delete it with all its questions.
    /// </summary>
    [AvaloniaTest]
    public async Task UndoneLastQuestion_IsReplacedByPreviousOne()
    {
        var (host, user, question) = await StartAsync();
        using var _ = host;
        var theme = question.OwnerTheme!;
        await host.SelectAsync(theme.Questions[2]);
        await user.PressAsync(Key.D, command: true);
        Assert.That(theme.Questions, Has.Count.EqualTo(4));
        await user.PressAsync(Key.Z, command: true);
        await host.LayoutAsync(200);
        Assert.That(host.Document.ActiveNode, Is.EqualTo(theme.Questions[2]));
    }

    /// <summary>
    /// Tiles show only prices, so an undone text is shown by the panel of its question.
    /// </summary>
    [AvaloniaTest]
    public async Task UndoneText_IsShownInTiles()
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(questions: 5), edit: EditMode.FixedPanel);
        var user = new TestUser(host.App);
        var questions = host.Package.Rounds[0].Themes[0].Questions;
        await host.ClickAsync(questions[1]);
        await host.ClickAsync(FlatHost.Find<TextListEditor>(host.Panel));
        await host.PressAsync(Key.End);
        await host.TypeAsync("!");
        await host.ClickAsync(questions[4]);
        Assert.That(questions[1].Right, Is.EqualTo(new[] { "R1T1Q2!" }));

        await user.PressAsync(Key.Z, command: true);
        await host.LayoutAsync(200);
        Assert.That(questions[1].Right, Is.EqualTo(new[] { "R1T1Q2" }));
        Assert.That(host.Document.ActiveNode, Is.EqualTo(questions[1]));

        // Prices are visible on tiles
        questions[3].Model.Price = 1000;
        await host.ClickAsync(questions[4]);
        await user.PressAsync(Key.Z, command: true);
        await host.LayoutAsync(200);
        Assert.That(host.Document.ActiveNode, Is.EqualTo(questions[4]));
    }

    private static string? GetActiveAnswer(TreeHost host) => (host.Document.ActiveNode as QuestionViewModel)?.Right[0];

    /// <summary>
    /// Selects a command of the system menu.
    /// </summary>
    private static async Task ExecuteMenuAsync(TreeHost host, string menu, string command)
    {
        var item = GetMenu(host, menu).Items.OfType<NativeMenuItem>().Single(item => item.Header == command);
        Assert.That(item.IsEnabled, Is.True, command);
        ((INativeMenuItemExporterEventsImplBridge)item).RaiseClicked();
        await host.LayoutAsync(200);
    }

    /// <summary>
    /// Gets the menu updated as it is before showing.
    /// </summary>
    private static NativeMenu GetMenu(TreeHost host, string header)
    {
        var menu = NativeMenu.GetMenu(host.App.Window)!.Items.OfType<NativeMenuItem>().Single(item => item.Header == header).Menu!;
        typeof(NativeMenu).GetMethods(BindingFlags.Instance | BindingFlags.NonPublic).Single(method => method.Name.EndsWith("RaiseNeedsUpdate")).Invoke(menu, null);
        return menu;
    }

    #endregion

    #region Found places

    /// <summary>
    /// The found text has the same frame as the text being edited: Backspace must correct it, but not delete the question.
    /// </summary>
    [AvaloniaTest]
    public async Task FoundText_IsReadyForCorrection([Values] bool isTree)
    {
        using var host = await TreeHost.StartAsync(TestPackages.CreateSimple(rounds: 2, themes: 2, questions: 3));
        var theme = host.Package.Rounds[1].Themes[1];
        var item = NodeCommands.GetBody(theme.Questions[2])![0];
        var text = item.Model.Value;

        if (!isTree)
        {
            AppSettings.Default.Edit = EditMode.FixedPanel;
            AppSettings.Default.View = ViewMode.Flat;
        }

        await host.LayoutAsync(200);

        // The second time the question is expanded and active
        for (var i = 1; i <= 2; i++)
        {
            DocumentNavigator.GetNavigation(host.Document, item, true)!();
            await host.LayoutAsync(400);
            Assert.That((host.Focused as TextBox)?.Text, Is.EqualTo(text));
            await host.PressAsync(Key.Back);
            text = text[..^1];
            NodeCommands.Show(host.Document, theme);
            host.App.Window.FlushEditing();
            Assert.That((theme.Questions.Count, item.Model.Value), Is.EqualTo((3, text)));
        }
    }

    [AvaloniaTest]
    public async Task FoundPicture_IsRemovedWithoutQuestion()
    {
        var (host, _, question) = await StartAsync(await TestImages.CreatePackageAsync(("1.png", TestPackages.Picture), ("2.png", TestPackages.Picture)));
        using var _ = host;
        question.IsExpanded = false;
        var theme = question.OwnerTheme!;
        var count = theme.Questions.Count;
        var picture = question.GetContent().First(item => item.Model.Type == ContentTypes.Image);
        DocumentNavigator.GetNavigation(host.Document, picture, true)!();
        await host.LayoutAsync(400);
        Assert.That((host.Focused as ContentItemView)?.Item, Is.EqualTo(picture));
        await host.PressAsync(Key.Back);
        Assert.That((theme.Questions.Count, question.GetContent().Contains(picture)), Is.EqualTo((count, false)));
    }

    #endregion

    #region Complex answer

    /// <summary>
    /// The game shows an empty complex answer instead of the right one, so it must not be added unnoticed.
    /// </summary>
    [AvaloniaTest]
    public async Task ComplexAnswer_IsFilledAtOnce([Values] bool isExpanded)
    {
        var (host, user, question) = await StartAsync();
        using var _ = host;
        question.IsExpanded = isExpanded;
        await host.LayoutAsync(200);
        await host.SelectAsync(question);
        await user.ClickAsync("Добавить сложный ответ");
        await host.LayoutAsync(300);
        await user.TypeAsync("Постер");
        await host.SelectAsync(question.OwnerTheme!);
        Assert.That(question.Model.Parameters[QuestionParameterNames.Answer].ContentValue!.Select(item => item.Value), Is.EqualTo(new[] { "Постер" }));
    }

    [AvaloniaTest]
    public async Task ComplexAnswer_IsFilledAtOnce_InTiles([Values] EditMode mode)
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(), edit: mode);
        var user = new TestUser(host.App);
        var question = host.Question(0, 0, 1);
        await host.ClickAsync(question);
        await user.ClickAsync("Добавить сложный ответ");
        await host.LayoutAsync(400);
        await user.TypeAsync("Постер");
        await host.ClickAsync(host.Question(0, 0, 2));
        Assert.That(question.Model.Parameters[QuestionParameterNames.Answer].ContentValue!.Select(item => item.Value), Is.EqualTo(new[] { "Постер" }));
        Assert.That(NodeCommands.GetBody(question)![0].Model.Value, Is.EqualTo("Вопрос 1-1-2"));
    }

    #endregion

    #region Focus

    /// <summary>
    /// The field being edited disappears, but the keyboard goes on working: with the question.
    /// </summary>
    [AvaloniaTest]
    public async Task UndoneAuthor_ReturnsFocusToQuestion()
    {
        var (host, user, question) = await StartAsync();
        using var _ = host;
        await host.SelectAsync(question);
        await user.ClickAsync("Авторы");
        await host.LayoutAsync(200);
        await user.TypeAsync("Иванов");
        await user.PressAsync(Key.Z, command: true);
        await host.LayoutAsync(300);
        Assert.That((host.Focused as TreeRowView)?.Row?.Node, Is.EqualTo(question));
    }

    [AvaloniaTest]
    public async Task EmptiedQuestion_KeepsFocus()
    {
        var (host, user, question) = await StartAsync();
        using var _ = host;
        await host.ClickAsync(GetBox(host.GetView(question).FindDescendant<TextListEditor>()!));
        await user.TypeAsync("!");
        await user.ClickAsync("Сделать пустым");
        await host.LayoutAsync(300);
        Assert.That((host.Focused as TreeRowView)?.Row?.Node, Is.EqualTo(question));
    }

    [AvaloniaTest]
    public async Task CommonDuration_ReturnsFocusToFrames()
    {
        var (host, user, question) = await StartAsync(EditorHost.CreateFrames());
        using var _ = host;
        var frames = host.GetView(question).FindDescendant<ContentItemsView>(view => view.Summary != null)!;
        await host.ClickAsync(frames.Summary!.Duration);
        await user.PressAsync(Key.A, command: true);
        await user.TypeAsync("7");
        await host.PressAsync(Key.Enter);
        await host.LayoutAsync(200);
        Assert.That(question.GetContent().Where(item => item.Model.Type == ContentTypes.Image).Select(item => item.Model.Duration.TotalSeconds), Is.All.EqualTo(7));
        Assert.That(host.Focused, Is.InstanceOf<ContentItemView>());
    }

    #endregion

    /// <summary>
    /// The title of the window has the same name and the same mark of changes as the tab.
    /// </summary>
    [AvaloniaTest]
    public async Task WindowTitle_FollowsPackage()
    {
        var (host, user, question) = await StartAsync();
        using var _ = host;
        var window = host.App.Window;
        Assert.That(window.Title, Is.EqualTo($"{host.Document.Header} — SIQuester").And.Not.Contain("*"));
        question.OwnerTheme!.Model.Name = "Кино";
        Assert.That(window.Title, Is.EqualTo($"{host.Document.Header} — SIQuester").And.Contain("*"));
        await user.PressAsync(Key.S, command: true);
        await host.App.WaitAsync(() => !host.Document.Header.Contains('*'));
        Assert.That(window.Title, Is.EqualTo($"{host.Document.Header} — SIQuester").And.Not.Contain("*"));
        host.App.Main.DocList.Clear();
        await host.LayoutAsync(200);
        Assert.That(window.Title, Is.EqualTo("SIQuester"));
    }

    /// <summary>
    /// Toolbars hide commands for a question marked as empty, and the menu must not fill it by chance.
    /// </summary>
    [AvaloniaTest]
    public async Task EmptyQuestion_HasNoCommandsToSetUp()
    {
        var (host, user, question) = await StartAsync();
        using var _ = host;
        string[] commands = ["Добавить вложенный элемент", "Предпросмотр вопроса", "Добавить сложный ответ", "Неправильные ответы", "Авторы", "Комментарии ведущему"];

        NativeMenuItem[] getItems() =>
        [
            .. GetMenu(host, "Элемент").Items.OfType<NativeMenuItem>().Where(item => commands.Contains(item.Header)),
            .. GetMenu(host, "Элемент").Items.OfType<NativeMenuItem>().Where(item => item.Menu != null).SelectMany(item => item.Menu!.Items.OfType<NativeMenuItem>())
        ];

        await host.SelectAsync(question);
        Assert.That(getItems().Length, Is.GreaterThan(commands.Length + 8));
        Assert.That(getItems().Where(item => !item.IsEnabled).Select(item => item.Header), Is.Empty);
        await user.ClickAsync("Сделать пустым");
        await host.LayoutAsync(200);
        Assert.That(getItems().Where(item => item.IsEnabled).Select(item => item.Header), Is.Empty);
    }
}
