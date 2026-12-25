using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using NUnit.Framework;
using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Controls;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views;
using SIQuester.Mac.Views.Editors;
using SIQuester.Mac.Views.Tree;
using SIQuester.Model;
using SIQuester.ViewModel;
using System.Reflection;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Everyday typing in the tree: a text goes where the user has clicked, nothing is lost and nothing extra is deleted or left in the package.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class TypingTests
{
    /// <summary>
    /// Opens the package and expands its first question.
    /// </summary>
    private static async Task<(TreeHost host, QuestionViewModel question)> StartAsync(string? package = null)
    {
        var host = await TreeHost.StartAsync(package ?? TestPackages.CreateSimple());
        var theme = host.Package.Rounds[0].Themes[0];
        theme.IsExpanded = true;
        theme.Questions[0].IsExpanded = true;
        await host.LayoutAsync(200);
        return (host, theme.Questions[0]);
    }

    private static TextBox GetBox(Visual parent, string? text = null) =>
        parent.FindDescendant<TextBox>(box => box.IsEffectivelyVisible && (text == null || box.Text == text)) ?? throw new AssertionException($"There is no field {text}");

    /// <summary>
    /// Presses the key once and holds it: the system repeats the event.
    /// </summary>
    private static async Task HoldAsync(TreeHost host, Key key, int count)
    {
        for (var i = 0; i < count; i++)
        {
            host.App.Window.KeyPress(key, RawInputModifiers.None, PhysicalKey.None, null);
            await host.LayoutAsync(20);
        }

        host.App.Window.KeyRelease(key, RawInputModifiers.None, PhysicalKey.None, null);
        await host.LayoutAsync();
    }

    /// <summary>
    /// Switches to another application or back.
    /// </summary>
    private static async Task SetActiveAsync(TreeHost host, bool isActive)
    {
        var platform = typeof(TopLevel).GetProperty("PlatformImpl", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!.GetValue(host.App.Window)!;

        foreach (var name in isActive ? new[] { "Activated" } : ["Deactivated", "LostFocus"])
        {
            (platform.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!.GetValue(platform) as Action)?.Invoke();
        }

        await host.LayoutAsync();
    }

    #region Clicks

    [AvaloniaTest]
    public async Task ClickAfterText_PutsCaretToItsEnd()
    {
        var (host, question) = await StartAsync();
        using var _ = host;
        var theme = question.OwnerTheme!;
        theme.Info.Comments.Text = "Первая строка\nВторая";
        await host.LayoutAsync();

        // Question text: the field is much wider than the text
        var text = GetBox(host.GetView(question), "Вопрос 1-1-1");
        await host.ClickAsync(host.GetPoint(text, 0.97));
        host.Type("!");
        Assert.That(text.Text, Is.EqualTo("Вопрос 1-1-1!"));

        // The end of the first line, the free place under the last one is not needed
        var comments = GetBox(host.GetView(theme), "Первая строка\nВторая");
        await host.ClickAsync(host.GetPoint(comments, 0.9, 0.25));
        host.Type("!");
        Assert.That(comments.Text, Is.EqualTo("Первая строка!\nВторая"));

        // A selection can be started after the text too
        host.App.Window.MouseDown(host.GetPoint(comments, 0.9, 0.75), MouseButton.Left);
        host.App.Window.MouseMove(host.GetPoint(comments, 0, 0.75), RawInputModifiers.LeftMouseButton);
        host.App.Window.MouseUp(host.GetPoint(comments, 0, 0.75), MouseButton.Left);
        Assert.That(comments.SelectedText, Is.EqualTo("Вторая"));
    }

    [AvaloniaTest]
    public async Task TextIsPasted_FromMenu_UnderPointer()
    {
        var (host, question) = await StartAsync();
        using var _ = host;
        await Avalonia.Input.Platform.ClipboardExtensions.SetTextAsync(host.App.Window.Clipboard!, "!");
        var text = GetBox(host.GetView(question), "Вопрос 1-1-1");
        await host.ClickAsync(host.GetPoint(text, 0.97), MouseButton.Right);
        await host.ClickAsync(host.App.Window.GetMenuItem("Вставить")!);
        Assert.That(text.Text, Is.EqualTo("Вопрос 1-1-1!"));

        // The selection stays when it is clicked
        text.SelectAll();
        await host.ClickAsync(host.GetPoint(text, 0.1), MouseButton.Right);
        Assert.That(text.SelectedText, Is.EqualTo("Вопрос 1-1-1!"));
        await host.ClickAsync(host.App.Window.GetMenuItem("Вставить")!);
        Assert.That(text.Text, Is.EqualTo("!"));
    }

    [AvaloniaTest]
    public async Task ClickNearAnswer_StartsEditing()
    {
        var (host, question) = await StartAsync();
        using var _ = host;
        var answers = host.GetView(question).FindDescendant<TextListEditor>()!;
        Assert.That(answers.Bounds.Width, Is.GreaterThan(3 * GetBox(answers).Bounds.Width), "The coloured field is wider than the answer");

        await host.ClickAsync(host.GetPoint(answers, 0.9));
        Assert.That(GetBox(answers).IsFocused, Is.True);
        host.Type(" (2010)");
        await host.PressAsync(Key.Back);
        await host.SelectAsync(question.OwnerTheme!);
        Assert.That(question.Right, Is.EqualTo(new[] { "R1T1Q1 (2010" }));
        Assert.That(question.OwnerTheme!.Questions, Has.Count.EqualTo(3), "Backspace has edited the text, not the package");
    }

    [AvaloniaTest]
    public async Task DoubleClickOnAnswer_PutsCaretToItsEnd()
    {
        using var host = await TreeHost.StartAsync(TestPackages.CreateSimple());
        var theme = host.Package.Rounds[0].Themes[0];
        theme.IsExpanded = true;
        await host.LayoutAsync(200);
        var question = theme.Questions[1];
        var label = host.GetView(question).GetVisualDescendants().OfType<TextBlock>().First(block => block.Text == "R1T1Q2");
        await host.DoubleClickAsync(host.GetPoint(label));
        await host.LayoutAsync(200);
        host.Type("!");
        Assert.That(((TextBox)host.Focused!).Text, Is.EqualTo("R1T1Q2!"));
    }

    #endregion

    #region Backspace

    [AvaloniaTest]
    public async Task HeldBackspace_DeletesOnlyText()
    {
        var (host, question) = await StartAsync();
        using var _ = host;
        var theme = question.OwnerTheme!;
        question.Info.Authors.Add("Иван");
        await host.LayoutAsync();
        await host.ClickAsync(GetBox(host.GetView(question), "Иван"));
        await host.PressAsync(Key.End);
        await HoldAsync(host, Key.Back, 20);
        Assert.That(question.Info.Authors, Is.Empty);
        Assert.That(theme.Questions, Has.Count.EqualTo(3));

        // One more press must not delete the question either: the user has not selected it
        await host.PressAsync(Key.Back);
        Assert.That(theme.Questions, Has.Count.EqualTo(3));

        // The keyboard can be used further
        await host.PressAsync(Key.Down);
        Assert.That(host.Focused, Is.InstanceOf<TreeRowView>());

        // A selected question is deleted once
        await host.SelectAsync(theme.Questions[1]);
        await HoldAsync(host, Key.Back, 5);
        Assert.That(theme.Questions.Select(item => item.Right[0]), Is.EqualTo(new[] { "R1T1Q1", "R1T1Q3" }));
        await host.PressAsync(Key.Back);
        Assert.That(theme.Questions, Has.Count.EqualTo(1));
    }

    [AvaloniaTest]
    public async Task HeldBackspace_KeepsFrames()
    {
        var folder = TestPictures.CreateFolder(["1.png", "2.png", "3.png"]);
        var (host, question) = await StartAsync();
        using var _ = host;
        await host.DropFilesAsync(host.GetPoint(GetBox(host.GetView(question), "Вопрос 1-1-1")), [.. Directory.GetFiles(folder)]);
        await host.LayoutAsync(200);
        var content = NodeCommands.GetBody(question)!;
        Assert.That(content, Has.Count.EqualTo(4), "Text and three frames");

        await host.ClickAsync(GetBox(host.GetView(question), "Вопрос 1-1-1"));
        await host.PressAsync(Key.End);
        await HoldAsync(host, Key.Back, 30);
        Assert.That(content.Select(item => item.Model.Value), Is.EqualTo(new[] { "1.png", "2.png", "3.png" }));
    }

    [AvaloniaTest]
    public async Task Backspace_RemovesEmptyOption()
    {
        var (host, question) = await StartAsync();
        using var _ = host;
        question.SetAnswerType.Execute(StepParameterValues.SetAnswerTypeType_Select);
        await host.LayoutAsync(200);
        var options = question.AnswerOptions!.GroupValue!;
        var count = options.Count;

        // The last option is finished with Enter as all others, but there is nothing to add
        var last = host.GetView(question).FindDescendant<AnswerOptionsEditor>()!.Rows[^1];
        await host.ClickAsync(last.FindDescendant<TextBox>()!);
        host.Type("Последний");
        await host.PressAsync(Key.Enter);
        Assert.That(options, Has.Count.EqualTo(count + 1));
        await host.PressAsync(Key.Back);
        Assert.That(options, Has.Count.EqualTo(count));
        Assert.That((host.Focused as TextBox)?.Text, Is.EqualTo("Последний"));
        host.Undo();
        Assert.That(options, Has.Count.EqualTo(count + 1));
    }

    #endregion

    #region Empty items

    /// <summary>
    /// For the game an empty right answer means that any answer is right, see AnswerChecker.IsAnswerRight in SICore.
    /// </summary>
    [AvaloniaTest]
    public async Task AnswerLeftEmpty_DisappearsWithoutTrace()
    {
        var (host, question) = await StartAsync();
        using var _ = host;
        var before = host.GetXml();
        var answers = host.GetView(question).FindDescendant<TextListEditor>()!;

        await host.ClickAsync(GetBox(answers));
        await host.PressAsync(Key.Enter);
        Assert.That(question.Right, Has.Count.EqualTo(2));

        // The user looks for the answer in a browser
        await SetActiveAsync(host, false);
        await SetActiveAsync(host, true);
        Assert.That(question.Right, Has.Count.EqualTo(2));
        Assert.That((host.Focused as TextBox)?.Text, Is.Empty);

        await host.SelectAsync(question.OwnerTheme!);
        Assert.That(host.GetXml(), Is.EqualTo(before));
        Assert.That(host.Document.OperationsManager.Undo.CanBeExecuted, Is.False, "There is nothing to undo");

        // An alternative answer has been cleared
        await host.ClickAsync(GetBox(answers));
        await host.PressAsync(Key.Enter);
        host.Type("Другой ответ");
        await host.SelectAsync(question.OwnerTheme!);
        Assert.That(question.Right, Has.Count.EqualTo(2));
        await host.ClickAsync(GetBox(answers, "Другой ответ"));
        GetBox(answers, "Другой ответ").SelectAll();
        await host.PressAsync(Key.Back);
        await host.SelectAsync(question.OwnerTheme!);
        Assert.That(host.GetXml(), Is.EqualTo(before));

        // The only answer is not removed
        await host.ClickAsync(GetBox(answers));
        GetBox(answers).SelectAll();
        await host.PressAsync(Key.Back);
        await host.SelectAsync(question.OwnerTheme!);
        Assert.That(question.Right, Is.EqualTo(new[] { "" }));
    }

    [AvaloniaTest]
    public async Task AnswerLeftEmpty_BeforeNextQuestion_IsNotUndone()
    {
        var (host, question) = await StartAsync();
        using var _ = host;
        var user = new TestUser(host.App);
        await host.ClickAsync(GetBox(host.GetView(question).FindDescendant<TextListEditor>()!));
        await host.PressAsync(Key.End);
        host.Type("!");
        await host.PressAsync(Key.Enter);
        await user.PressAsync(Key.Enter, command: true, shift: true);
        Assert.That(question.OwnerTheme!.Questions, Has.Count.EqualTo(4));
        Assert.That(question.Right, Is.EqualTo(new[] { "R1T1Q1!" }));

        host.Undo();
        Assert.That(question.OwnerTheme!.Questions, Has.Count.EqualTo(3));
        host.Undo();
        Assert.That(question.Right, Is.EqualTo(new[] { "R1T1Q1" }));
        Assert.That(host.Document.OperationsManager.Undo.CanBeExecuted, Is.False);
    }

    [AvaloniaTest]
    public async Task EmptyComment_WaitsForText()
    {
        var (host, question) = await StartAsync();
        using var _ = host;
        var user = new TestUser(host.App);

        foreach (var name in new[] { "Комментарии", "Комментарии ведущему" })
        {
            await host.SelectAsync(question);
            await user.ClickAsync(name);
            await host.LayoutAsync(200);
            Assert.That(host.Focused, Is.InstanceOf<CommitTextBox>());

            // The text is copied from another application
            await SetActiveAsync(host, false);
            await SetActiveAsync(host, true);
            Assert.That(host.Focused, Is.InstanceOf<CommitTextBox>(), name);

            // Saving writes everything that has been typed
            host.App.Window.FlushEditing();
            await host.LayoutAsync(200);
            Assert.That(host.Focused, Is.InstanceOf<CommitTextBox>(), name);
            host.Type(name);
            await host.SelectAsync(question);
        }

        Assert.That(question.Info.Comments.Text, Is.EqualTo("Комментарии"));
        Assert.That(question.Info.ShowmanComments.Text, Is.EqualTo("Комментарии ведущему"));

        // A field left empty disappears
        var next = question.OwnerTheme!.Questions[1];
        await host.SelectAsync(next);
        await user.ClickAsync("Комментарии");
        await host.LayoutAsync(200);
        Assert.That(host.GetView(next).FindDescendant<InfoHost>(item => item.IsEffectivelyVisible), Is.Not.Null);
        await host.SelectAsync(question);
        await host.LayoutAsync(200);
        Assert.That(next.Info.Comments.Text, Is.Empty);
        Assert.That(host.GetView(next).FindDescendant<InfoHost>(item => item.IsEffectivelyVisible), Is.Null);
    }

    #endregion

    /// <summary>
    /// A click on a button of the row must not move the focus from the edited field: buttons are created again when the focus is lost.
    /// </summary>
    [AvaloniaTest]
    public async Task EditedComment_IsRemoved_ByItsButton()
    {
        var (host, question) = await StartAsync();
        using var _ = host;
        question.Info.Comments.Text = "Комментарий к вопросу";
        await host.LayoutAsync(200);
        await host.ClickAsync(GetBox(host.GetView(question), "Комментарий к вопросу"));
        await host.ClickAsync(host.GetView(question).FindDescendant<CommentRow>()!.Buttons!.Children[0]);
        await host.LayoutAsync(200);
        Assert.That(question.Info.Comments.Text, Is.Empty);
        Assert.That(host.GetView(question).FindDescendant<CommentRow>(row => row.IsEffectivelyVisible), Is.Null);
    }

    /// <summary>
    /// Undo of a change which is not visible looks like nothing has happened, and the user undoes one more change.
    /// </summary>
    [AvaloniaTest]
    public async Task UndoneChange_IsShown([Values] bool isTree)
    {
        using var host = await TreeHost.StartAsync(TestPackages.CreateSimple(rounds: 3, themes: 20, questions: 5));

        foreach (var theme in host.Package.Rounds.SelectMany(round => round.Themes))
        {
            theme.IsExpanded = true;
        }

        await host.LayoutAsync(200);
        var questions = host.Package.Rounds[0].Themes[0].Questions;
        var (first, last) = (questions[0], host.Package.Rounds[^1].Themes[^1].Questions[^1]);
        await host.ClickAsync(host.Find<TextBox>(first, "priceBox"));
        await host.PressAsync(Key.Up);
        await host.PressAsync(Key.Enter);
        await host.PressAsync(Key.Down);
        await host.PressAsync(Key.Back);
        Assert.That(questions, Has.Count.EqualTo(4));

        if (!isTree)
        {
            AppSettings.Default.View = ViewMode.Flat;
            await host.LayoutAsync(300);
        }

        bool isShown(IItemViewModel node) => isTree ? host.View.IsShown(node) : host.App.Window.FindDescendant<FlatDocView>()!.IsShown(node);

        async Task leaveAsync()
        {
            NodeCommands.Show(host.Document, last);
            await host.LayoutAsync(300);
            Assert.That(isShown(first), Is.False);
        }

        await leaveAsync();
        host.Undo();
        await host.LayoutAsync(200);
        Assert.That(host.Document.ActiveNode, Is.EqualTo(questions[1]), "The restored question");
        Assert.That(questions, Has.Count.EqualTo(5));

        await leaveAsync();
        host.Undo();
        await host.LayoutAsync(200);
        Assert.That(host.Document.ActiveNode, Is.EqualTo(first));
        Assert.That(first.Model.Price, Is.EqualTo(100));

        await leaveAsync();
        host.App.Window.Redo();
        host.App.Window.Redo();
        await host.LayoutAsync(300);
        Assert.That(questions, Has.Count.EqualTo(4));
        Assert.That(isShown(first), Is.True);

        // The selection does not jump when the change is visible
        NodeCommands.Show(host.Document, questions[2]);
        await host.LayoutAsync(300);
        host.Undo();
        await host.LayoutAsync(300);
        Assert.That(questions, Has.Count.EqualTo(5));
        Assert.That(host.Document.ActiveNode, Is.EqualTo(questions[3]));
    }

    [AvaloniaTest]
    public async Task CopiedFiles_ArePasted_FromMenuOfFrame()
    {
        var folder = TestPictures.CreateFolder(["1.png", "2.png", "3.png"]);
        var files = Directory.GetFiles(folder).Order().ToArray();
        var (host, question) = await StartAsync();
        using var _ = host;
        var content = NodeCommands.GetBody(question)!;
        await host.DropFilesAsync(host.GetPoint(GetBox(host.GetView(question), "Вопрос 1-1-1")), files[..2]);
        await host.LayoutAsync(200);
        await host.App.Window.Clipboard!.SetDataAsync(await host.CreateFilesAsync(files[2]));

        var frame = host.GetView(question).GetVisualDescendants().OfType<ContentItemView>().First(view => view.Item.Model.Value == "1.png");
        await host.ClickAsync(frame);
        await host.ClickAsync(host.GetPoint(frame), MouseButton.Right);
        await host.ClickAsync(host.App.Window.GetMenuItem("Вставить")!);
        await host.LayoutAsync(200);
        Assert.That(content.Where(item => item.Model.IsRef).Select(item => item.Model.Value), Is.EqualTo(new[] { "1.png", "3.png", "2.png" }));
    }

    [AvaloniaTest]
    public async Task CommandsOfAnswers_Disappear_TogetherWithList()
    {
        var (host, question) = await StartAsync();
        using var _ = host;
        await host.ClickAsync(GetBox(host.GetView(question).FindDescendant<TextListEditor>()!));
        Assert.That(host.Document.ActiveItem, Is.EqualTo(question.Right));
        question.SetAnswerType.Execute(StepParameterValues.SetAnswerTypeType_Select);
        await host.LayoutAsync(200);
        Assert.That(host.Document.ActiveItem, Is.Null);
    }

    [AvaloniaTest]
    public async Task LinkMenu_StaysOpened_WhileAuthorIsEdited()
    {
        var (host, question) = await StartAsync();
        using var _ = host;
        host.Document.Authors.Collection.Add(new AuthorInfo { Id = "a1", Name = "Анна", Surname = "Смирнова" });
        question.Info.Authors.Add("Иван");
        await host.LayoutAsync(200);
        await host.ClickAsync(GetBox(host.GetView(question), "Иван"));
        var row = host.GetView(question).FindDescendant<LinksRow>()!;
        await host.ClickAsync(row.Buttons!.Children[^1]);
        await host.LayoutAsync(200);
        await host.PressAsync(Key.Enter);
        Assert.That(question.Info.Authors, Is.EqualTo(new[] { "@a1" }));
    }
}
