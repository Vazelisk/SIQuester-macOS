using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Media;
using Avalonia.Threading;
using NUnit.Framework;
using SIPackages.Core;
using SIQuester.Mac.Controls;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views.Editors;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Answers of a question for all answer types.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class AnswersTests
{
    private static async Task<(EditorHost host, AnswersView view)> StartAsync()
    {
        var host = await EditorHost.StartAsync(TestPackages.CreateSimple());
        return (host, await host.ShowAsync(new AnswersView(), host.Question));
    }

    /// <summary>
    /// Fields of a list of texts.
    /// </summary>
    private static TextBox[] GetBoxes(Control? editor) => [.. Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(editor!).OfType<TextBox>()];

    private static string? GetDeviation(EditorHost host) => EditorHost.GetParameter(host.Question, QuestionParameterNames.AnswerDeviation)?.Model.SimpleValue;

    #region Texts

    [AvaloniaTest]
    public async Task Texts_AreTyped_WithUndo()
    {
        var (host, view) = await StartAsync();
        using var _ = host;
        var before = host.GetXml();

        EditorHost.Click(GetBoxes(view.Editor)[0]);
        Assert.That(host.Document.ActiveItem, Is.EqualTo(host.Question.Right), "Commands of the toolbar act on right answers");
        GetBoxes(view.Editor)[0].SelectAll();
        host.Type("Париж");
        host.Press(Key.Enter);
        await host.LayoutAsync();
        host.Type("Paris");
        host.App.Window.FlushEditing();
        Assert.That(host.Question.Right, Is.EqualTo(new[] { "Париж", "Paris" }));

        host.Question.AddWrongAnswers.Execute(null);
        await host.LayoutAsync();
        Assert.That(GetBoxes(view.WrongAnswers)[0].IsFocused, Is.True);
        host.Type("Лион");
        host.App.Window.FlushEditing();
        Assert.That(host.Question.Wrong, Is.EqualTo(new[] { "Лион" }));
        Assert.That(host.Document.ActiveItem, Is.EqualTo(host.Question.Wrong));
        await host.ScreenshotThemesAsync("editors-answer-texts");

        // The list disappears together with its last item, and the caret returns to right answers
        host.Press(Key.A, RawInputModifiers.Control);
        host.Press(Key.Back);
        Assert.That(host.Question.Wrong, Has.Count.EqualTo(1));
        host.Press(Key.Back);
        await host.LayoutAsync();
        Assert.That(host.Question.Wrong, Is.Empty);
        Assert.That(view.WrongAnswers, Is.Null);
        Assert.That(GetBoxes(view.Editor)[1].IsFocused, Is.True);

        host.Undo();
        await host.LayoutAsync();
        Assert.That(GetBoxes(view.WrongAnswers)[0].Text, Is.EqualTo("Лион"));

        // The only right answer cannot be removed
        host.Question.Right.RemoveAt(1);
        await host.LayoutAsync();
        GetBoxes(view.Editor)[0].Focus();
        host.Press(Key.A, RawInputModifiers.Control);
        host.Press(Key.Back);
        host.Press(Key.Back);
        host.App.Window.FlushEditing();
        Assert.That(host.Question.Right, Is.EqualTo(new[] { "" }));

        while (host.Document.OperationsManager.Undo.CanExecute(null))
        {
            host.Undo();
        }

        await host.LayoutAsync();
        Assert.That(host.GetXml(), Is.EqualTo(before));
        Assert.That(GetBoxes(view.Editor).Select(box => box.Text), Is.EqualTo(new[] { "R1T1Q1" }));
    }

    #endregion

    #region Numbers

    [AvaloniaTest]
    public async Task Number_CanBeNegative_OrZero()
    {
        var (host, view) = await StartAsync();
        using var _ = host;
        host.ClickMenu(view.CreateTypeMenu(), "Число");
        await host.LayoutAsync();
        var editor = (NumericAnswerEditor)view.Editor!;
        Assert.That(host.Question.Right, Is.EqualTo(new[] { "0" }), "The previous text is not a number");
        Assert.That(editor.Warning, Is.Null);

        EditorHost.Click(editor.Answer);
        editor.Answer.SelectAll();
        host.Type("-5");
        EditorHost.Click(editor.Deviation);
        Assert.That(host.Question.Right, Is.EqualTo(new[] { "-5" }));
        editor.Deviation.SelectAll();
        host.Type("-");
        host.Type("3");
        host.Press(Key.Enter);
        Assert.That(GetDeviation(host), Is.EqualTo("3"), "The deviation cannot be negative");
        await host.ScreenshotThemesAsync("editors-answer-number");

        // Visiting of the field keeps the negative number
        editor.Answer.Focus();
        editor.Deviation.Focus();
        Assert.That(host.Question.Right, Is.EqualTo(new[] { "-5" }));

        editor.Answer.Focus();
        editor.Answer.SelectAll();
        host.Type("0");
        host.Press(Key.Enter);
        Assert.That(host.Question.Right, Is.EqualTo(new[] { "0" }));

        host.Undo();
        Assert.That(editor.Answer.Value, Is.EqualTo(-5));
        host.Undo();
        Assert.That(editor.Deviation.Value, Is.Zero);
        host.Undo();
        Assert.That(editor.Answer.Value, Is.Zero);
        host.Undo();
        await host.LayoutAsync();
        Assert.That(GetBoxes(view.Editor)[0].Text, Is.EqualTo("R1T1Q1"));
        Assert.That(host.Document.OperationsManager.Undo.CanExecute(null), Is.False);
    }

    /// <summary>
    /// Packages of the original editor can contain a text or an option label instead of a number: such a question cannot be answered.
    /// </summary>
    [AvaloniaTest]
    public async Task WrongNumber_IsShown_AndCorrected()
    {
        using var host = await EditorHost.StartAsync(TestPackages.CreateSimple());
        host.Question.SetAnswerType.Execute(StepParameterValues.SetAnswerTypeType_Number);
        host.Question.Right[0] = "сорок два";
        var before = host.GetXml();
        var view = await host.ShowAsync(new AnswersView { Width = 256, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left }, host.Question);
        var editor = (NumericAnswerEditor)view.Editor!;

        Assert.That(editor.Answer.Value, Is.Zero);
        Assert.That(editor.Warning, Is.Not.Null);
        await host.ScreenshotAsync("editors-answer-wrong-number");
        PageLayout.AssertNothingIsCut(view);
        Assert.That(host.GetXml(), Is.EqualTo(before), "Nothing is corrected without the user");

        // Zero cannot be entered in the usual way because it is already shown
        EditorHost.Click(editor.Warning!.FindDescendant<Button>()!);
        Assert.That(host.Question.Right, Is.EqualTo(new[] { "0" }));
        Assert.That(editor.Warning, Is.Null);

        host.Undo();
        Assert.That(host.GetXml(), Is.EqualTo(before));
        Assert.That(editor.Warning, Is.Not.Null);
    }

    #endregion

    #region Types

    [AvaloniaTest]
    public async Task AnswerType_IsChanged_ThereAndBack()
    {
        var (host, view) = await StartAsync();
        using var _ = host;
        var before = host.GetXml();
        Assert.That(view.TypeCaption, Is.EqualTo("Ответ: текст"));

        // Every step is undone and repeated: the editor always matches the type
        foreach (var (name, caption, editor) in new[]
        {
            ("Число", "Ответ: число", typeof(NumericAnswerEditor)),
            ("Точка (на изображении)", "Ответ: точка (на изображении)", typeof(PointAnswerEditor)),
            ("Число", "Ответ: число", typeof(NumericAnswerEditor)),
            ("Выбор из вариантов", "Ответ: выбор из вариантов", typeof(SelectionAnswerEditor)),
            ("Мини-игра (HTML)", "Ответ: мини-игра (HTML)", typeof(StackPanel)),
            ("Текст", "Ответ: текст", typeof(TextListEditor))
        })
        {
            var (previousXml, previousEditor) = (host.GetXml(), view.Editor!.GetType());
            host.ClickMenu(view.CreateTypeMenu(), name);
            await host.LayoutAsync();
            Assert.That(view.Editor, Is.TypeOf(editor), name);
            Assert.That(view.TypeCaption, Is.EqualTo(caption));
            Assert.That(view.CreateTypeMenu().Items.OfType<MenuItem>().Single(item => item.IsChecked).Header, Is.EqualTo(name));
            var xml = host.GetXml();

            host.Undo();
            await host.LayoutAsync();
            Assert.That(host.GetXml(), Is.EqualTo(previousXml), name);
            Assert.That(view.Editor, Is.TypeOf(previousEditor));

            host.Redo();
            await host.LayoutAsync();
            Assert.That(host.GetXml(), Is.EqualTo(xml), name);
            Assert.That(view.Editor, Is.TypeOf(editor), name);
        }

        while (host.Document.OperationsManager.Undo.CanExecute(null))
        {
            host.Undo();
        }

        await host.LayoutAsync();
        Assert.That(host.GetXml(), Is.EqualTo(before));
        Assert.That(GetBoxes(view.Editor)[0].Text, Is.EqualTo("R1T1Q1"));
        Assert.That(host.App.Messages, Is.Empty);
    }

    [AvaloniaTest]
    public async Task Text_BecomesOption_AndReturns()
    {
        var (host, view) = await StartAsync();
        using var _ = host;

        host.ClickMenu(view.CreateTypeMenu(), "Выбор из вариантов");
        await host.LayoutAsync();
        var editor = (SelectionAnswerEditor)view.Editor!;
        Assert.That(editor.Buttons.Select(button => button.Content), Is.EqualTo(new[] { "A", "B", "C", "D" }));
        Assert.That(editor.RightText, Is.EqualTo("R1T1Q1"), "The answer becomes the first option");

        // The menu item which is already checked does nothing
        host.ClickMenu(view.CreateTypeMenu(), "Выбор из вариантов");
        Assert.That(host.App.Messages, Is.Empty);

        EditorHost.Click(editor.Buttons[1]);
        host.Question.AnswerOptions!.GroupValue![1].Value.ContentValue![0].Model.Value = "Другой ответ";
        host.ClickMenu(view.CreateTypeMenu(), "Текст");
        await host.LayoutAsync();
        Assert.That(host.Question.Right, Is.EqualTo(new[] { "Другой ответ" }));
        Assert.That(EditorHost.GetParameter(host.Question, QuestionParameterNames.AnswerOptions), Is.Null);
    }

    [AvaloniaTest]
    public async Task AnswerTypeMenu_IsOpened_ByButton()
    {
        var (host, view) = await StartAsync();
        using var _ = host;

        EditorHost.Click(view.TypeButton!);
        await host.LayoutAsync();
        await host.ScreenshotAsync("editors-answer-types");
        host.Press(Key.Down);
        host.Press(Key.Down);
        host.Press(Key.Enter);
        await host.WaitAsync(() => host.Question.IsNumericAnswer || host.Question.AnswerOptions != null);
    }

    #endregion

    #region Media

    private static async Task<IDataTransfer> CreateFilesAsync(EditorHost host, params string[] paths)
    {
        var data = new DataTransfer();

        foreach (var path in paths)
        {
            var item = new DataTransferItem();
            item.Set(DataFormat.File, (await host.Window.StorageProvider.TryGetFileFromPathAsync(new Uri(path)))!);
            data.Add(item);
        }

        return data;
    }

    [AvaloniaTest]
    public async Task Files_DroppedOnAnswer_BecomeComplexAnswer()
    {
        using var host = await EditorHost.StartAsync(TestPackages.CreateSimple());
        var (parameters, answers, _) = await host.ShowQuestionAsync(host.Question);
        var before = host.GetXml();
        var data = await CreateFilesAsync(host, EditorHost.CreatePictures("постер 10.jpg", "постер 9.jpg"));
        var point = EditorHost.GetCenter(answers.Editor!);

        host.Window.DragDrop(point, RawDragEventType.DragEnter, data, DragDropEffects.Copy);
        host.Window.DragDrop(point, RawDragEventType.DragOver, data, DragDropEffects.Copy);
        host.Window.DragDrop(point, RawDragEventType.Drop, data, DragDropEffects.Copy);
        Dispatcher.UIThread.RunJobs();
        await host.LayoutAsync();

        var answer = EditorHost.GetParameter(host.Question, QuestionParameterNames.Answer)?.ContentValue;
        Assert.That(EditorHost.GetValues(answer!), Is.EqualTo(new[] { "постер 9.jpg", "постер 10.jpg" }));
        Assert.That(host.Question.Right, Is.EqualTo(new[] { "R1T1Q1" }), "The text is still necessary to check answers of players");
        Assert.That(parameters.Rows.Select(row => row.Key), Does.Contain(QuestionParameterNames.Answer));
        await host.ScreenshotAsync("editors-answer-media");

        host.Undo();
        await host.LayoutAsync();
        Assert.That(host.GetXml(), Is.EqualTo(before));
        Assert.That(host.Document.Images.Files, Is.Empty);
        Assert.That(host.Document.OperationsManager.Undo.CanExecute(null), Is.False);
    }

    [AvaloniaTest]
    public async Task PackageFile_DroppedOnAnswer_BecomesComplexAnswer()
    {
        using var host = await EditorHost.StartAsync(EditorHost.CreateFrames());
        var view = await host.ShowAsync(new AnswersView(), host.Question);
        var file = host.Document.Images.Files[3];
        var source = new Border { Width = 100, Height = 40, Background = Brushes.Gray };
        source.PointerPressed += (_, e) => ItemDrag.Prepare(source, file, file.Name, e);
        await host.ShowAsync(source, new object());

        host.Drag(EditorHost.GetCenter(source), EditorHost.GetCenter(view.Editor!));
        await host.LayoutAsync();
        Assert.That(EditorHost.GetValues(EditorHost.GetParameter(host.Question, QuestionParameterNames.Answer)!.ContentValue!), Is.EqualTo(new[] { "film01_4.jpg" }));
        Assert.That(host.Document.Images.Files, Has.Count.EqualTo(12));

        // There is a complex answer already, it has its own editor
        host.Drag(EditorHost.GetCenter(source), EditorHost.GetCenter(view.Editor!));
        Assert.That(EditorHost.GetParameter(host.Question, QuestionParameterNames.Answer)!.ContentValue, Has.Count.EqualTo(1));

        host.Undo();
        Assert.That(EditorHost.GetParameter(host.Question, QuestionParameterNames.Answer), Is.Null);
        Assert.That(host.Document.OperationsManager.Undo.CanExecute(null), Is.False);
    }

    #endregion

    /// <summary>
    /// Answers of all types are written in the format of the original editor and the game.
    /// </summary>
    [AvaloniaTest]
    public async Task Answers_SurviveSaving()
    {
        using var host = await EditorHost.StartAsync(EditorHost.CreateFrames(4, 1));
        var questions = host.Document.Package.Rounds[0].Themes[0].Questions.ToArray();

        questions[0].SetAnswerType.Execute(StepParameterValues.SetAnswerTypeType_Number);
        QuestionParameters.SetNumber(questions[0], -42);
        QuestionParameters.SetDeviation(questions[0], 2);

        questions[1].SetAnswerType.Execute(StepParameterValues.SetAnswerTypeType_Point);
        QuestionParameters.SetAnswer(questions[1], PointGeometry.Format(new Avalonia.Point(0.25, 0.5), 16.0 / 9));
        QuestionParameters.SetDeviation(questions[1], 0.15);

        questions[2].SetAnswerType.Execute(StepParameterValues.SetAnswerTypeType_Select);
        questions[3].Wrong.Add("Неправильно");

        using var document = await host.SaveAndReloadAsync();
        var saved = document.Package.Rounds[0].Themes[0].Questions;
        string getValue(int question, string key) => saved[question].Parameters[key].SimpleValue;

        Assert.That(saved[0].Right, Is.EqualTo(new[] { "-42" }));
        Assert.That((getValue(0, "answerType"), getValue(0, "answerDeviation")), Is.EqualTo(("number", "2")));
        Assert.That(saved[1].Right, Is.EqualTo(new[] { "0.25,0.5,1.78" }));
        Assert.That((getValue(1, "answerType"), getValue(1, "answerDeviation")), Is.EqualTo(("point", "0.15")));
        Assert.That(saved[2].Right, Is.EqualTo(new[] { "A" }));
        Assert.That(saved[2].Parameters["answerOptions"].GroupValue!["A"].ContentValue![0].Value, Is.EqualTo("Фильм 3"));
        Assert.That(saved[3].Right, Is.EqualTo(new[] { "Фильм 4", "Film 4" }));
        Assert.That(saved[3].Wrong, Is.EqualTo(new[] { "Неправильно" }));
    }
}
