using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using NUnit.Framework;
using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Controls;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views.Editors;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Parameters of a question: type, special parameters, complex answer, time.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class QuestionParametersTests
{
    private static async Task<(EditorHost host, QuestionParametersView view)> StartAsync()
    {
        var host = await EditorHost.StartAsync(TestPackages.CreateSimple());
        return (host, await host.ShowAsync(new QuestionParametersView(), host.Question));
    }

    private static string[] GetKeys(QuestionParametersView view) => [.. view.Rows.Select(row => row.Key)];

    private static ParameterRow GetRow(QuestionParametersView view, string key) => view.Rows.First(row => row.Key == key);

    private static string? GetValue(EditorHost host, string key) => EditorHost.GetParameter(host.Question, key)?.Model.SimpleValue;

    [AvaloniaTest]
    public async Task DemoPackage_AllQuestions_AreShown()
    {
        using var host = await EditorHost.StartAsync(TestEnvironment.CopyPackage(TestEnvironment.DemoPackage), 1300, 1700);
        var themes = host.Document.Package.Rounds[0].Themes;

        foreach (var question in themes[0].Questions)
        {
            await host.ShowQuestionAsync(question);
        }

        await host.ScreenshotThemesAsync("editors-types");
        host.Clear();

        foreach (var question in themes[1].Questions)
        {
            await host.ShowQuestionAsync(question);
        }

        await host.LayoutAsync(500);
        await host.ScreenshotAsync("editors-questions");
        host.Clear();

        foreach (var question in themes[2].Questions.Concat(themes[3].Questions))
        {
            await host.ShowQuestionAsync(question);
        }

        await host.LayoutAsync(500);
        await host.ScreenshotThemesAsync("editors-answers");

        Assert.That(host.Document.Changed, Is.False, "Showing of questions must not change them");
        Assert.That(host.App.Messages, Is.Empty);
    }

    #region Type

    [AvaloniaTest]
    public async Task Type_AddsAndRemoves_SpecialParameters()
    {
        var (host, view) = await StartAsync();
        using var _ = host;
        var before = host.GetXml();
        Assert.That(GetKeys(view), Is.EqualTo(new[] { QuestionParameterNames.Question }));
        Assert.That(view.TypeEditor!.ClearButton, Is.Null);

        await host.SelectAsync(view.TypeEditor.Picker, "С секретом");
        Assert.That(host.Question.TypeName, Is.EqualTo(QuestionTypes.Secret));
        Assert.That(GetKeys(view), Is.EqualTo(new[] { QuestionParameterNames.SelectionMode, QuestionParameterNames.Theme, QuestionParameterNames.Price, QuestionParameterNames.Question }));
        Assert.That(view.TypeEditor.Hint, Does.StartWith("Секретный вопрос"));
        Assert.That(GetRow(view, QuestionParameterNames.Theme).RemoveButton, Is.Null, "The parameter is required by the type");
        await host.ScreenshotThemesAsync("editors-secret");

        await host.SelectAsync((OptionPicker)GetRow(view, QuestionParameterNames.SelectionMode).Editor, "Кому угодно");
        Assert.That(GetValue(host, QuestionParameterNames.SelectionMode), Is.EqualTo(StepParameterValues.SetAnswererSelect_Any));

        var theme = (CommitTextBox)GetRow(view, QuestionParameterNames.Theme).Editor;
        EditorHost.Click(theme);
        host.Type("Кот в мешке");
        host.Press(Key.Enter);
        Assert.That(GetValue(host, QuestionParameterNames.Theme), Is.EqualTo("Кот в мешке"));

        // Common parameters are kept, unnecessary ones are removed
        await host.SelectAsync(view.TypeEditor.Picker, "С секретом без вопроса");
        Assert.That(GetKeys(view), Is.EqualTo(new[] { QuestionParameterNames.SelectionMode, QuestionParameterNames.Price, QuestionParameterNames.Question }));
        Assert.That(GetValue(host, QuestionParameterNames.SelectionMode), Is.EqualTo(StepParameterValues.SetAnswererSelect_Any));

        EditorHost.Click(view.TypeEditor.ClearButton!);
        await host.LayoutAsync();
        Assert.That(host.Question.TypeName, Is.Empty);
        Assert.That(GetKeys(view), Is.EqualTo(new[] { QuestionParameterNames.Question }));
        Assert.That(view.TypeEditor.Picker.Value, Is.Empty);

        host.Undo();
        host.Undo();
        await host.LayoutAsync();
        Assert.That(((CommitTextBox)GetRow(view, QuestionParameterNames.Theme).Editor).Text, Is.EqualTo("Кот в мешке"));
        host.Undo();
        host.Undo();
        host.Undo();
        await host.LayoutAsync();
        Assert.That(host.GetXml(), Is.EqualTo(before));
        Assert.That(host.Document.OperationsManager.Undo.CanExecute(null), Is.False);
        Assert.That(GetKeys(view), Is.EqualTo(new[] { QuestionParameterNames.Question }));

        host.Redo();
        await host.LayoutAsync();
        Assert.That(view.TypeEditor.Picker.Value, Is.EqualTo(QuestionTypes.Secret));
    }

    [AvaloniaTest]
    public async Task CustomType_IsNamed_ByUser()
    {
        var (host, view) = await StartAsync();
        using var _ = host;

        await host.SelectAsync(view.TypeEditor!.Picker, "Другой");
        Assert.That(view.TypeEditor.NameBox!.IsFocused, Is.True, "The name is typed at once");
        Assert.That(view.TypeEditor.NameBox.Text, Is.Empty);

        host.Type("тройка");
        Assert.That(host.Question.TypeName, Is.EqualTo("?"), "Every letter must not become a type");
        host.Press(Key.Enter);
        Assert.That(host.Question.TypeName, Is.EqualTo("тройка"));
        Assert.That(view.TypeEditor.Hint, Does.StartWith("Особый тип"));
        await host.ScreenshotAsync("editors-custom-type");

        // An empty name is ignored: there is the default type in the list
        view.TypeEditor.NameBox.SelectAll();
        host.Press(Key.Back);
        host.Press(Key.Enter);
        Assert.That(host.Question.TypeName, Is.EqualTo("тройка"));

        using var document = await host.SaveAndReloadAsync();
        Assert.That(document.Package.Rounds[0].Themes[0].Questions[0].TypeName, Is.EqualTo("тройка"));

        await host.SelectAsync(view.TypeEditor.Picker, "Для всех");
        Assert.That(view.TypeEditor.NameBox, Is.Null);
        host.Undo();
        await host.LayoutAsync();
        Assert.That(view.TypeEditor.NameBox!.Text, Is.EqualTo("тройка"));
    }

    [AvaloniaTest]
    public async Task Price_IsSet_InAllModes()
    {
        var (host, view) = await StartAsync();
        using var _ = host;
        await host.SelectAsync(view.TypeEditor!.Picker, "С секретом и стоимостью, объявляемой до передачи");
        var editor = (NumberSetEditor)GetRow(view, QuestionParameterNames.Price).Editor;
        NumberSet getPrice() => EditorHost.GetParameter(host.Question, QuestionParameterNames.Price)!.Model.NumberSetValue!;

        Assert.That(editor.Mode.Value, Is.EqualTo("MinimumOrMaximumInRound"));
        Assert.That(editor.Boxes, Is.Empty);

        // Real prices are offered at once
        await host.SelectAsync(editor.Mode, "Фиксированное значение");
        Assert.That(editor.Boxes.Select(box => box.Value), Is.EqualTo(new[] { 100 }));
        EditorHost.Click(editor.Boxes[0]);
        editor.Boxes[0].SelectAll();
        host.Type("700");
        host.Press(Key.Enter);
        Assert.That((getPrice().Minimum, getPrice().Maximum), Is.EqualTo((700, 700)));

        await host.SelectAsync(editor.Mode, "Выбор с шагом");
        Assert.That(editor.Boxes.Select(box => box.Value), Is.EqualTo(new[] { 700, 2800, 700 }));
        EditorHost.Click(editor.Boxes[2]);
        editor.Boxes[2].SelectAll();
        host.Type("350");
        host.Press(Key.Tab);
        Assert.That(getPrice().Step, Is.EqualTo(350));
        await host.ScreenshotAsync("editors-price");

        await host.SelectAsync(editor.Mode, "Выбор");
        Assert.That(getPrice().Step, Is.Zero);
        Assert.That(editor.Warning, Is.Null);
        EditorHost.Click(editor.Boxes[1]);
        editor.Boxes[1].SelectAll();
        host.Type("100");
        host.Press(Key.Enter);
        Assert.That(editor.Warning, Is.Not.Null, "The first number is greater than the second one");

        // One undo step for every action, although some of them change several numbers
        for (var i = 0; i < 4; i++)
        {
            host.Undo();
        }

        await host.LayoutAsync();
        Assert.That(editor.Mode.Value, Is.EqualTo("FixedValue"));
        Assert.That(editor.Boxes.Select(box => box.Value), Is.EqualTo(new[] { 700 }));
        host.Undo();
        host.Undo();
        Assert.That(getPrice().Maximum, Is.Zero);
        Assert.That(editor.Mode.Value, Is.EqualTo("MinimumOrMaximumInRound"));
        host.Undo();
        Assert.That(host.Document.OperationsManager.Undo.CanExecute(null), Is.False);
    }

    #endregion

    #region Optional parameters

    [AvaloniaTest]
    public async Task Parameters_AreAdded_ByButton()
    {
        var (host, view) = await StartAsync();
        using var _ = host;

        // The text being typed is not lost
        EditorHost.Click(((ContentItemsView)view.Rows[0].Editor).ItemViews[0].TextBox!);
        host.Press(Key.End);
        host.Type("?");

        EditorHost.Click(view.AddButton!);
        await host.LayoutAsync();
        await host.ScreenshotThemesAsync("editors-parameters-menu");
        host.Press(Key.Enter);
        await host.LayoutAsync();
        Assert.That(GetKeys(view), Does.Contain(QuestionParameterNames.Answer), "The first item of the menu is a complex answer");
        Assert.That(EditorHost.GetValues(host.Body), Is.EqualTo(new[] { "Вопрос 1-1-1?" }));
    }

    [AvaloniaTest]
    public async Task ComplexAnswer_IsAdded_AndRemoved()
    {
        var (host, view) = await StartAsync();
        using var _ = host;
        var before = host.GetXml();

        host.ClickMenu(view.CreateAddMenu(), "Добавить сложный ответ");
        await host.LayoutAsync();
        var answer = GetRow(view, QuestionParameterNames.Answer);
        Assert.That(((ContentItemsView)answer.Editor).ItemViews[0].TextBox!.IsFocused, Is.True);
        host.Type("Это Эйфелева башня");
        Assert.That(EditorHost.GetHeaders(view.CreateAddMenu()), Does.Not.Contain("Добавить сложный ответ"));
        host.App.Window.FlushEditing();
        Assert.That(EditorHost.GetValues(EditorHost.GetParameter(host.Question, QuestionParameterNames.Answer)!.ContentValue!), Is.EqualTo(new[] { "Это Эйфелева башня" }));
        await host.ScreenshotAsync("editors-complex-answer");

        EditorHost.Click(answer.RemoveButton!);
        await host.LayoutAsync();
        Assert.That(GetKeys(view), Is.EqualTo(new[] { QuestionParameterNames.Question }));

        host.Undo();
        await host.LayoutAsync();
        Assert.That(((ContentItemsView)GetRow(view, QuestionParameterNames.Answer).Editor).ItemViews[0].TextBox!.Text, Is.EqualTo("Это Эйфелева башня"));
        host.Undo();
        host.Undo();
        Assert.That(host.GetXml(), Is.EqualTo(before));
    }

    [AvaloniaTest]
    public async Task AnswerTime_IsSet_AndRemoved()
    {
        var (host, view) = await StartAsync();
        using var _ = host;
        Assert.That(view.TimeRow, Is.Null);

        host.ClickMenu(view.CreateAddMenu(), "Задать время на ответ");
        await host.LayoutAsync();
        Assert.That(view.TimeRow!.Box.IsFocused, Is.True);
        host.Type("30");
        host.Press(Key.Enter);
        Assert.That(host.Question.AnswerDuration, Is.EqualTo(30));
        Assert.That(EditorHost.GetHeaders(view.CreateAddMenu()), Does.Not.Contain("Задать время на ответ"));

        view.TimeRow.Box.SelectAll();
        host.Type("999");
        host.Press(Key.Enter);
        Assert.That(host.Question.AnswerDuration, Is.EqualTo(120));

        host.Undo();
        Assert.That(view.TimeRow.Box.Value, Is.EqualTo(30));

        EditorHost.Click(view.TimeRow.RemoveButton);
        await host.LayoutAsync();
        Assert.That(view.TimeRow, Is.Null);
        Assert.That(host.Question.AnswerDuration, Is.Null);

        // The parameter can be set again after undo
        host.Undo();
        host.Undo();
        host.Undo();
        await host.LayoutAsync();
        Assert.That(view.TimeRow, Is.Null);
        host.ClickMenu(view.CreateAddMenu(), "Задать время на ответ");
        await host.LayoutAsync();
        Assert.That(view.TimeRow!.Box.Value, Is.EqualTo(5));

        // Zero removes the time
        host.Type("0");
        host.Press(Key.Enter);
        await host.LayoutAsync();
        Assert.That(view.TimeRow, Is.Null);
    }

    [AvaloniaTest]
    public async Task CompletionMode_IsOffered_ForAllPlayers()
    {
        var (host, view) = await StartAsync();
        using var _ = host;
        Assert.That(EditorHost.GetHeaders(view.CreateAddMenu()), Does.Not.Contain("Режим завершения"));

        await host.SelectAsync(view.TypeEditor!.Picker, "Для всех");
        host.ClickMenu(view.CreateAddMenu(), "Режим завершения");
        await host.LayoutAsync();
        Assert.That(GetValue(host, QuestionParameterNames.CompletionMode), Is.EqualTo(StepParameterValues.AskAnswerCompletionMode_FirstCorrect));
        await host.ScreenshotAsync("editors-completion");

        var row = GetRow(view, QuestionParameterNames.CompletionMode);
        await host.SelectAsync((OptionPicker)row.Editor, "Отвечают все");
        Assert.That(GetValue(host, QuestionParameterNames.CompletionMode), Is.Empty);
        host.Undo();
        Assert.That(((OptionPicker)row.Editor).Value, Is.EqualTo(StepParameterValues.AskAnswerCompletionMode_FirstCorrect));

        EditorHost.Click(row.RemoveButton!);
        await host.LayoutAsync();
        Assert.That(GetKeys(view), Is.EqualTo(new[] { QuestionParameterNames.Question }));
    }

    [AvaloniaTest]
    public async Task OtherParts_AreAdded_FromMenu()
    {
        using var host = await EditorHost.StartAsync(TestPackages.CreateSimple());
        var (parameters, answers, info) = await host.ShowQuestionAsync(host.Question);

        host.ClickMenu(parameters.CreateAddMenu(), "Неправильные ответы");
        await host.LayoutAsync();
        host.Type("Рим");
        host.App.Window.FlushEditing();
        Assert.That(host.Question.Wrong, Is.EqualTo(new[] { "Рим" }));
        Assert.That(answers.WrongAnswers, Is.Not.Null);

        host.ClickMenu(parameters.CreateAddMenu(), "Комментарии");
        await host.LayoutAsync();
        host.Type("Пояснение");
        host.ClickMenu(parameters.CreateAddMenu(), "Комментарии ведущему");
        await host.LayoutAsync();
        host.Type("Не подсказывать");
        host.App.Window.FlushEditing();

        Assert.That(host.Question.Info.Comments.Text, Is.EqualTo("Пояснение"));
        Assert.That(host.Question.Info.ShowmanComments.Text, Is.EqualTo("Не подсказывать"));
        Assert.That(info.Rows.Count(), Is.EqualTo(2));
        Assert.That(EditorHost.GetHeaders(parameters.CreateAddMenu()), Is.EqualTo(new[] { "Добавить сложный ответ", "Задать время на ответ" }));
        await host.ScreenshotThemesAsync("editors-all-parts");
    }

    #endregion

    /// <summary>
    /// Packages can be created by other programs and newer versions of the game.
    /// </summary>
    [AvaloniaTest]
    public async Task UnknownParameters_SurviveEditing()
    {
        using var host = await EditorHost.StartAsync(TestPackages.CreateSimple());
        var parameters = host.Question.Model.Parameters;
        parameters["bonus"] = new StepParameter { Type = StepParameterTypes.Simple, SimpleValue = "двойной" };
        parameters["hints"] = new StepParameter { Type = StepParameterTypes.Content, ContentValue = [new ContentItem { Type = ContentTypes.Text, Value = "Подсказка" }] };
        var question = new QuestionViewModel(host.Question.Model.Clone());
        host.Document.Package.Rounds[0].Themes[0].Questions.Add(question);
        var view = await host.ShowAsync(new QuestionParametersView(), question, question);

        Assert.That(GetKeys(view), Is.EqualTo(new[] { "bonus", QuestionParameterNames.Question, "hints" }));
        Assert.That(((TextBox)GetRow(view, "bonus").Editor).Text, Is.EqualTo("двойной"));
        Assert.That(((ContentItemsView)GetRow(view, "hints").Editor).Items, Has.Count.EqualTo(1));
        await host.ScreenshotAsync("editors-unknown");

        // They can be changed too: the editor does not check their values
        GetRow(view, "bonus").Editor.Focus();
        host.App.Window.SelectAll();
        host.Type("тройной");
        host.Press(Key.Enter);
        await host.LayoutAsync();
        Assert.That(question.Model.Parameters["bonus"].SimpleValue, Is.EqualTo("тройной"));
        host.Undo();
        Assert.That(question.Model.Parameters["bonus"].SimpleValue, Is.EqualTo("двойной"));

        EditorHost.GetBody(question)[0].Model.Value = "Другой текст";

        using (var document = await host.SaveAndReloadAsync())
        {
            var saved = document.Package.Rounds[0].Themes[0].Questions[^1].Parameters;
            Assert.That(saved["bonus"].SimpleValue, Is.EqualTo("двойной"));
            Assert.That(saved["hints"].ContentValue![0].Value, Is.EqualTo("Подсказка"));
            Assert.That(saved[QuestionParameterNames.Question].ContentValue![0].Value, Is.EqualTo("Другой текст"));
        }

        // The user can remove them deliberately
        EditorHost.Click(GetRow(view, "bonus").RemoveButton!);
        await host.LayoutAsync();
        Assert.That(GetKeys(view), Is.EqualTo(new[] { QuestionParameterNames.Question, "hints" }));
        host.Undo();
        await host.LayoutAsync();
        Assert.That(GetKeys(view), Does.Contain("bonus"));
    }

    [AvaloniaTest]
    public async Task EmptyQuestion_HasNoEditors()
    {
        using var host = await EditorHost.StartAsync(TestPackages.CreateSimple());
        var before = host.GetXml();
        var (parameters, answers, _) = await host.ShowQuestionAsync(host.Question);

        host.Question.SwitchEmpty.Execute(null);
        await host.LayoutAsync();
        Assert.That(parameters.Rows, Is.Empty);
        Assert.That(parameters.TypeEditor, Is.Null);
        Assert.That(answers.Editor, Is.Null);

        host.Question.SwitchEmpty.Execute(null);
        await host.LayoutAsync();
        Assert.That(GetKeys(parameters), Is.EqualTo(new[] { QuestionParameterNames.Question }));
        Assert.That(parameters.TypeEditor, Is.Not.Null);
        Assert.That(answers.Editor, Is.Not.Null);

        host.Undo();
        host.Undo();
        await host.LayoutAsync();
        Assert.That(host.GetXml(), Is.EqualTo(before));
        Assert.That(((ContentItemsView)parameters.Rows[0].Editor).ItemViews[0].TextBox!.Text, Is.EqualTo("Вопрос 1-1-1"));
        Assert.That(answers.FindDescendant<TextListEditor>()!.Items, Is.EqualTo(new[] { "R1T1Q1" }));
    }
}
