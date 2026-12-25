using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using NUnit.Framework;
using SIPackages.Core;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views.Editors;
using SIQuester.Mac.Views.Flat;
using SIQuester.Model;
using static SIQuester.Mac.Tests.FlatHost;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Typing in the panel at the right side of tiles: focus, keys, the text which has not been written yet.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class FlatEditKeyboardTests
{
    [AvaloniaTest]
    public async Task Enter_StartsEditing_And_Escape_ReturnsToTiles()
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(1, 2, 2));
        var theme = host.Package.Rounds[0].Themes[0];
        await host.ClickAsync(theme);

        // Editors are hidden in the reading mode: the panel is opened
        await host.PressAsync(Key.Enter);
        Assert.That(AppSettings.Default.Edit, Is.EqualTo(EditMode.FixedPanel));
        Assert.That(host.FocusedElement, Is.EqualTo(MainField(host.Panel)));

        await host.TypeAsync("Кино");
        await host.PressAsync(Key.Enter);
        Assert.That(theme.Model.Name, Is.EqualTo("Кино"));
        Assert.That(host.AreTilesFocused);

        await host.PressAsync(Key.F2);
        Assert.That(host.FocusedElement, Is.EqualTo(MainField(host.Panel)));
        await host.PressAsync(Key.Escape);
        Assert.That(host.AreTilesFocused);

        await host.PressAsync(Key.Down);
        Assert.That(host.Document.ActiveNode, Is.EqualTo(host.Package.Rounds[0].Themes[1]), "Arrows select tiles again");

        await host.ClickAsync(host.Cell(host.Package.Rounds[0]), count: 2);
        Assert.That(host.FocusedElement, Is.EqualTo(MainField(host.Panel)), "A double click starts editing");
    }

    /// <summary>
    /// Fields of the floating panel are hidden at first. They can be reached without a mouse.
    /// </summary>
    [AvaloniaTest]
    public async Task Tab_OpensFloatingFields_And_Escape_HidesThem()
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(1, 2, 3), edit: EditMode.FloatPanel);
        await host.ClickAsync(host.Package.Rounds[0].Themes[0]);
        await host.PressAsync(Key.Escape);
        await host.PressAsync(Key.Right);
        var question = host.Question(0, 0, 0);
        Assert.That((host.Document.ActiveNode, host.AreTilesFocused), Is.EqualTo((question, true)));

        var panel = Find<FloatingPanel>(host.View);
        await host.PressAsync(Key.Tab);
        Assert.That((panel.IsExpanded, panel.Editors.IsKeyboardFocusWithin), Is.EqualTo((true, true)));

        await host.TypeAsync("Новый текст");
        await host.PressAsync(Key.Escape);
        Assert.That(question.Model.GetText(), Is.EqualTo("Новый текст"));
        Assert.That((host.AreTilesFocused, panel.IsExpanded), Is.EqualTo((true, true)), "The next question can be opened with arrows");

        await host.PressAsync(Key.Right);
        await host.PressAsync(Key.Escape);
        Assert.That((host.AreTilesFocused, panel.IsExpanded), Is.EqualTo((true, false)));
        Assert.That(host.Document.ActiveNode, Is.EqualTo(host.Question(0, 0, 1)));
    }

    [AvaloniaTest]
    public async Task Escape_ForgetsTypedName_ButKeepsLongTexts()
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(1, 1, 2), edit: EditMode.FixedPanel);
        var theme = host.Package.Rounds[0].Themes[0];

        await host.ClickAsync(theme);
        await host.PressAsync(Key.Enter);
        await host.TypeAsync("Кино");
        await host.PressAsync(Key.Escape);
        Assert.That(host.AreTilesFocused);
        Assert.That(theme.Model.Name, Is.EqualTo("R1T1"));
        Assert.That(MainField(host.Panel).Text, Is.EqualTo("R1T1"));

        // It would be a pity to lose a long text because of a single key
        await host.ClickAsync(theme.Questions[0]);
        await host.PressAsync(Key.Enter);
        await host.TypeAsync("Кто снял фильм «Олдбой»?");
        await host.PressAsync(Key.Escape);
        Assert.That(host.AreTilesFocused);
        Assert.That(theme.Questions[0].Model.GetText(), Is.EqualTo("Кто снял фильм «Олдбой»?"));

        host.Undo();
        Assert.That(theme.Questions[0].Model.GetText(), Is.EqualTo("Вопрос 1-1-1"));
        Assert.That(host.Document.OperationsManager.Undo.CanBeExecuted, Is.False);
    }

    [AvaloniaTest]
    public async Task SameField_IsEdited_InNextQuestion()
    {
        const RawInputModifiers commandOption = RawInputModifiers.Control | RawInputModifiers.Alt;

        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(1, 2, 2), edit: EditMode.FixedPanel);
        var questions = host.Package.Rounds[0].Themes.SelectMany(theme => theme.Questions).ToArray();
        await host.ClickAsync(questions[0]);
        await host.ClickAsync(Find<AnswersView>(host.Panel).FindDescendant<TextBox>()!);

        // Answers are typed one after another without the mouse, also in the next theme
        for (var i = 0; i < questions.Length; i++)
        {
            Assert.That((host.FocusedElement as TextBox)?.Text, Is.EqualTo(questions[i].Right[0]));
            await host.PressAsync(Key.A, RawInputModifiers.Control);
            await host.TypeAsync($"Ответ {i}");
            await host.PressAsync(Key.Right, commandOption);
        }

        Assert.That(host.Document.ActiveNode, Is.EqualTo(questions[^1]), "There are no more questions");
        host.View.FocusTiles();
        Assert.That(questions.Select(question => question.Right[0]), Is.EqualTo(new[] { "Ответ 0", "Ответ 1", "Ответ 2", "Ответ 3" }));

        // Without a field only the selection is moved. Titles are skipped
        await host.PressAsync(Key.Left, commandOption);
        await host.PressAsync(Key.Left, commandOption);
        Assert.That(host.Document.ActiveNode, Is.EqualTo(questions[1]));
        Assert.That(host.AreTilesFocused);

        await host.ClickAsync(FindButton(host.Panel, "Следующий вопрос"));
        Assert.That(host.Panel.Node, Is.EqualTo(questions[2]));
        await host.ClickAsync(FindButton(host.Panel, "Предыдущий вопрос"));
        Assert.That(host.Panel.Node, Is.EqualTo(questions[1]));

        // The price field is kept too
        MainField(host.Panel).Focus();
        await host.PressAsync(Key.Left, commandOption);
        Assert.That(host.FocusedElement, Is.EqualTo(MainField(host.Panel)));
        Assert.That(host.Panel.Node, Is.EqualTo(questions[0]));
    }

    [AvaloniaTest]
    public async Task MediaQuestion_IsEdited_FromItsAnswer()
    {
        using var host = await FlatHost.StartAsync(edit: EditMode.FixedPanel);
        var question = host.Question(0, 1, 3);
        Assert.That(question.Model.GetContent().Select(item => item.Type), Is.EqualTo(new[] { ContentTypes.Audio }));

        await host.ClickAsync(question);
        await host.PressAsync(Key.Enter);
        Assert.That((host.FocusedElement as TextBox)?.Text, Is.EqualTo("Аудио"), "There is no text to edit, but the answer is always needed");
    }

    [AvaloniaTest]
    public async Task TypedText_IsWritten_BeforeOtherNodeIsShown()
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(1, 2, 2), edit: EditMode.FixedPanel);
        var themes = host.Package.Rounds[0].Themes;

        await host.ClickAsync(themes[0]);
        MainField(host.Panel).Focus();
        MainField(host.Panel).SelectAll();
        await host.TypeAsync("Кино");
        await host.ClickAsync(themes[1]);

        Assert.That(themes[0].Model.Name, Is.EqualTo("Кино"));
        Assert.That(themes[1].Model.Name, Is.EqualTo("R1T2"));
        Assert.That(MainField(host.Panel).Text, Is.EqualTo("R1T2"));

        // The node is changed without moving the focus, for example by the search
        MainField(host.Panel).Focus();
        MainField(host.Panel).SelectAll();
        await host.TypeAsync("Книги");
        host.Document.Navigate.Execute(themes[0]);
        await host.LayoutAsync();
        Assert.That(themes[1].Model.Name, Is.EqualTo("Книги"));
        Assert.That(themes[0].Model.Name, Is.EqualTo("Кино"));

        // A price is an undo step of its own
        await host.ClickAsync(host.Question(0, 0, 0));
        MainField(host.Panel).Focus();
        MainField(host.Panel).SelectAll();
        await host.TypeAsync("150");
        await host.ClickAsync(host.Question(0, 0, 1));
        Assert.That(host.Question(0, 0, 0).Model.Price, Is.EqualTo(150));
        Assert.That(host.Question(0, 0, 1).Model.Price, Is.EqualTo(200));

        host.Undo();
        Assert.That(host.Question(0, 0, 0).Model.Price, Is.EqualTo(100));
        host.Undo();
        host.Undo();
        Assert.That(themes.Select(theme => theme.Model.Name), Is.EqualTo(new[] { "R1T1", "R1T2" }));
        Assert.That(host.Document.OperationsManager.Undo.CanBeExecuted, Is.False, "Visiting fields must not change the package");
    }
}
