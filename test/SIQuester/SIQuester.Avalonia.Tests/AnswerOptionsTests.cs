using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Media;
using NUnit.Framework;
using SIPackages.Core;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views.Editors;
using SIQuester.Model;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Options of a question where players select one of them.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class AnswerOptionsTests
{
    /// <summary>
    /// Opens a question with four options, "Б" is right.
    /// </summary>
    private static async Task<(EditorHost host, AnswerOptionsEditor options, AnswersView answers)> StartAsync()
    {
        var host = await EditorHost.StartAsync(TestPackages.CreateSimple());
        host.Question.SetAnswerType.Execute(StepParameterValues.SetAnswerTypeType_Select);

        foreach (var (option, text) in host.Question.AnswerOptions!.GroupValue!.Zip(["А", "Б", "В", "Г"]))
        {
            option.Value.ContentValue![0].Model.Value = text;
        }

        host.Question.Right[0] = "B";
        var (parameters, answers, _) = await host.ShowQuestionAsync(host.Question);
        return (host, (AnswerOptionsEditor)parameters.Rows.Single(row => row.Key == QuestionParameterNames.AnswerOptions).Editor, answers);
    }

    /// <summary>
    /// Options as they are written to the package. The right one is marked by an asterisk.
    /// </summary>
    private static string GetOptions(EditorHost host) => string.Join(' ', host.Question.Model.Parameters[QuestionParameterNames.AnswerOptions].GroupValue!
        .Select(option => $"{option.Key}:{option.Value.ContentValue!.Single().Value}{(host.Question.Model.Right[0] == option.Key ? "*" : "")}"));

    /// <summary>
    /// Options as they are shown.
    /// </summary>
    private static string GetRows(AnswerOptionsEditor editor) =>
        string.Join(' ', editor.Rows.Select(row => $"{row.Label}:{row.Content.ItemViews[0].Item.Model.Value}{(row.IsRight ? "*" : "")}"));

    [AvaloniaTest]
    public async Task ChangedTheme_DoesNotMark_FormerRightOption()
    {
        var (host, options, _) = await StartAsync();
        using var _ = host;
        host.Question.Right[0] = "C";
        await host.LayoutAsync();
        AppSettings.Default.Theme = ThemeOption.Dark;
        await host.LayoutAsync();
        AppSettings.Default.Theme = ThemeOption.Light;
        await host.LayoutAsync();
        Assert.That(options.Rows.Select(row => ((ISolidColorBrush)row.Background!).Color.A > 0), Is.EqualTo(new[] { false, false, true, false }));
    }

    [AvaloniaTest]
    public async Task Options_AreAdded_AndRemoved()
    {
        var (host, options, answers) = await StartAsync();
        using var _ = host;
        var before = host.GetXml();
        Assert.That(GetRows(options), Is.EqualTo("A:А B:Б* C:В D:Г"));

        EditorHost.Click(options.AddButton);
        await host.LayoutAsync();
        Assert.That(options.Rows[4].Content.ItemViews[0].TextBox!.IsFocused, Is.True, "A new option is typed at once");
        host.Type("Д");
        host.App.Window.FlushEditing();
        Assert.That(GetOptions(host), Is.EqualTo("A:А B:Б* C:В D:Г E:Д"));
        await host.ScreenshotThemesAsync("editors-options");

        // Labels are changed, but the right option stays right
        EditorHost.Click(options.Rows[0].RemoveButton);
        await host.LayoutAsync();
        Assert.That(GetOptions(host), Is.EqualTo("A:Б* B:В C:Г D:Д"));
        Assert.That(GetRows(options), Is.EqualTo("A:Б* B:В C:Г D:Д"));
        Assert.That(((SelectionAnswerEditor)answers.Editor!).RightText, Is.EqualTo("Б"));

        // Two options are the minimum
        EditorHost.Click(options.Rows[3].RemoveButton);
        await host.LayoutAsync();
        EditorHost.Click(options.Rows[2].RemoveButton);
        await host.LayoutAsync();
        Assert.That(options.Rows.Select(row => row.RemoveButton.IsHitTestVisible), Is.All.False);
        EditorHost.Click(options.Rows[1].RemoveButton);
        await host.LayoutAsync();
        Assert.That(GetOptions(host), Is.EqualTo("A:Б* B:В"));

        for (var i = 0; i < 5; i++)
        {
            host.Undo();
        }

        await host.LayoutAsync();
        Assert.That(host.GetXml(), Is.EqualTo(before));
        Assert.That(GetRows(options), Is.EqualTo("A:А B:Б* C:В D:Г"));
    }

    [AvaloniaTest]
    public async Task RightOption_IsSelected_InBothPlaces()
    {
        var (host, options, answers) = await StartAsync();
        using var _ = host;

        EditorHost.Click(options.Rows[3].RightButton);
        await host.LayoutAsync();
        var editor = (SelectionAnswerEditor)answers.Editor!;
        Assert.That(GetOptions(host), Is.EqualTo("A:А B:Б C:В D:Г*"));
        Assert.That(editor.Buttons.Select(button => button.IsChecked), Is.EqualTo(new[] { false, false, false, true }));
        Assert.That(editor.RightText, Is.EqualTo("Г"));

        EditorHost.Click(editor.Buttons[0]);
        await host.LayoutAsync();
        Assert.That(GetRows(options), Is.EqualTo("A:А* B:Б C:В D:Г"));

        // The second click must not leave the question without an answer
        EditorHost.Click(editor.Buttons[0]);
        await host.LayoutAsync();
        Assert.That(editor.Buttons[0].IsChecked, Is.True);
        Assert.That(host.Question.Right, Is.EqualTo(new[] { "A" }));

        // The text of the right option is shown near the buttons
        options.Rows[0].Content.ItemViews[0].Item.Model.Value = "Другой";
        await host.LayoutAsync();
        Assert.That(editor.RightText, Is.EqualTo("Другой"));

        host.Undo();
        host.Undo();
        host.Undo();
        await host.LayoutAsync();
        Assert.That(GetRows(options), Is.EqualTo("A:А B:Б* C:В D:Г"));
        Assert.That(editor.RightText, Is.EqualTo("Б"));
    }

    [AvaloniaTest]
    public async Task Options_AreReordered()
    {
        var (host, options, _) = await StartAsync();
        using var __ = host;
        var before = host.GetXml();

        // The label is a handle
        host.Drag(EditorHost.GetPoint(options.Rows[1], 35, 10), EditorHost.GetPoint(options.Rows[3], 60, options.Rows[3].Bounds.Height - 3));
        await host.LayoutAsync();
        Assert.That(GetOptions(host), Is.EqualTo("A:А B:В C:Г D:Б*"));
        Assert.That(GetRows(options), Is.EqualTo("A:А B:В C:Г D:Б*"));

        host.Drag(EditorHost.GetPoint(options.Rows[2], 35, 10), EditorHost.GetPoint(options.Rows[0], 60, 2));
        await host.LayoutAsync();
        Assert.That(GetOptions(host), Is.EqualTo("A:Г B:А C:В D:Б*"));

        // The keyboard does the same, the focus stays in the moved option
        EditorHost.Click(options.Rows[3].Content.ItemViews[0].TextBox!);
        host.Press(Key.Up, RawInputModifiers.Alt);
        await host.LayoutAsync();
        Assert.That(GetOptions(host), Is.EqualTo("A:Г B:А C:Б* D:В"));
        Assert.That(options.Rows[2].Content.ItemViews[0].TextBox!.IsFocused, Is.True);
        host.Press(Key.Down, RawInputModifiers.Alt);
        host.Press(Key.Down, RawInputModifiers.Alt);
        await host.LayoutAsync();
        Assert.That(GetOptions(host), Is.EqualTo("A:Г B:А C:В D:Б*"));

        for (var i = 0; i < 4; i++)
        {
            host.Undo();
        }

        Assert.That(host.GetXml(), Is.EqualTo(before));
        Assert.That(host.Document.OperationsManager.Undo.CanExecute(null), Is.True, "Only moving has been undone");
    }

    [AvaloniaTest]
    public async Task Options_AreTyped_WithoutMouse()
    {
        var (host, options, _) = await StartAsync();
        using var __ = host;

        // Enter goes to the next option and adds a new one after the last
        EditorHost.Click(options.Rows[2].Content.ItemViews[0].TextBox!);
        host.Press(Key.Enter);
        await host.LayoutAsync();
        Assert.That(options.Rows[3].Content.ItemViews[0].TextBox!.IsFocused, Is.True);
        host.Press(Key.Enter);
        await host.LayoutAsync();
        host.Type("Пятый");
        host.Press(Key.Enter);
        await host.LayoutAsync();
        Assert.That(options.Rows, Has.Count.EqualTo(6));

        // There is no sense in several empty options
        host.Press(Key.Enter);
        await host.LayoutAsync();
        Assert.That(GetOptions(host), Is.EqualTo("A:А B:Б* C:В D:Г E:Пятый F:"));

        // Copied lines become options
        await host.Window.Clipboard!.SetTextAsync("Шестой\r\n\r\n  Седьмой  \nВосьмой");
        host.Press(Key.V, RawInputModifiers.Control);
        await host.WaitAsync(() => host.Question.AnswerOptions!.GroupValue!.Count == 8);
        await host.LayoutAsync();
        Assert.That(GetOptions(host), Is.EqualTo("A:А B:Б* C:В D:Г E:Пятый F:Шестой G:Седьмой H:Восьмой"));

        host.Undo();
        Assert.That(GetOptions(host), Is.EqualTo("A:А B:Б* C:В D:Г E:Пятый F:"), "Pasting is a single undo step");

        // A single line is pasted as a usual text
        await host.Window.Clipboard!.SetTextAsync("и ещё");
        EditorHost.Click(options.Rows[0].Content.ItemViews[0].TextBox!);
        host.Press(Key.End);
        host.Press(Key.V, RawInputModifiers.Control);
        await host.WaitAsync(() => options.Rows[0].Content.ItemViews[0].TextBox!.Text == "Аи ещё");
        Assert.That(host.Question.AnswerOptions!.GroupValue!, Has.Count.EqualTo(6));
    }

    [AvaloniaTest]
    public async Task Pictures_AreOptions_Too()
    {
        var (host, options, answers) = await StartAsync();
        using var _ = host;

        ContentOperations.AddFiles(options.Rows[1].Content.Items!, 0, EditorHost.CreatePictures("флаг.jpg", "герб.jpg"));
        await host.WaitAsync(() => options.Rows[1].Content.ItemViews is [{ Image.Source: not null }]);
        Assert.That(GetOptions(host), Is.EqualTo("A:А B:герб.jpg* C:В D:Г"), "An option consists of a single item: the first file in the order of names");
        Assert.That(((SelectionAnswerEditor)answers.Editor!).RightText, Is.EqualTo("Изображение: герб.jpg"));
        await host.ScreenshotThemesAsync("editors-options-pictures");

        // Only texts and pictures are possible in options
        Assert.That(
            EditorHost.GetHeaders(ContentMenus.CreateItemMenu(options.Rows[1].Content, options.Rows[1].Content.ItemViews[0])),
            Does.Not.Contain("Длительность").And.Not.Contain("Порядок").And.Not.Contain("Переместить левее"));

        Assert.That(EditorHost.GetHeaders(ContentMenus.CreateAddMenu(options.Rows[1].Content)), Is.EqualTo(new[] { "Добавить текст", "Добавить изображение", "Вставить" }));

        using var document = await host.SaveAndReloadAsync();
        var saved = document.Package.Rounds[0].Themes[0].Questions[0].Parameters[QuestionParameterNames.AnswerOptions].GroupValue!;
        Assert.That(saved.Select(option => option.Value.ContentValue!.Single().Value), Is.EqualTo(new[] { "А", "герб.jpg", "В", "Г" }));
        Assert.That(document.Images, Is.EqualTo(new[] { "герб.jpg" }));

        host.Undo();
        await host.LayoutAsync();
        Assert.That(GetRows(options), Is.EqualTo("A:А B:Б* C:В D:Г"));
    }
}
