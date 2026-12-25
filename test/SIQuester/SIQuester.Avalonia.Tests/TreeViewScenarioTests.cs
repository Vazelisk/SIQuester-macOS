using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using NUnit.Framework;
using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views;
using SIQuester.Mac.Views.Editors;
using SIQuester.Mac.Views.Tree;
using SIQuester.ViewModel;
using SIQuester.ViewModel.Workspaces.Dialogs;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Everyday work of a quiz author with the tree: only real clicks, keys and dropped files are used.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class TreeViewScenarioTests
{
    private const RawInputModifiers Command = RawInputModifiers.Control;

    /// <summary>
    /// Saves the package with the toolbar button and reads the file.
    /// </summary>
    private static async Task<SIDocument> SaveAsync(TreeHost host)
    {
        await host.ClickAsync(host.App.Window.FindDescendant<DocumentToolbar>()!.saveButton);
        await host.App.WaitAsync(() => !host.Document.IsSaving && !host.Document.Changed);
        return SIDocument.Load(new MemoryStream(await File.ReadAllBytesAsync(host.Document.Path)));
    }

    private static string[] Describe(Theme theme) => [.. theme.Questions.Select(question =>
        $"{question.Price}: {string.Join(" + ", question.GetContent().Select(item => item.Value))} = {string.Join(", ", question.Right)}")];

    /// <summary>
    /// Waits until the new question is ready for typing.
    /// </summary>
    private static async Task<QuestionViewModel> WaitForQuestionAsync(TreeHost host, ThemeViewModel theme, int count)
    {
        await host.App.WaitAsync(() => theme.Questions.Count == count
            && host.Document.ActiveNode == theme.Questions[^1]
            && host.TryGetView(theme.Questions[^1])?.IsKeyboardFocusWithin == true);

        await host.LayoutAsync();
        return theme.Questions[^1];
    }

    [AvaloniaTest]
    public async Task Theme_IsTypedWithoutMouse()
    {
        using var host = await TreeHost.StartAsync(TestPackages.CreateSimple(1, 1, 1));
        var round = host.Package.Rounds[0];
        await host.SelectAsync(round);

        // A new theme waits for its name
        await host.PressAsync(Key.Enter, Command);
        await host.App.WaitAsync(() => round.Themes.Count == 2 && host.Focused is TextBox);
        host.Type("Столицы");
        await host.PressAsync(Key.Enter);
        var theme = round.Themes[1];

        // Text, Tab, answer, the next question
        await host.PressAsync(Key.Enter, Command);
        await WaitForQuestionAsync(host, theme, 1);
        host.Type("Столица Франции");
        await host.PressAsync(Key.Tab);
        host.Type("Париж");

        await host.PressAsync(Key.Enter, Command | RawInputModifiers.Shift);
        await WaitForQuestionAsync(host, theme, 2);
        host.Type("Столица Нидерландов");
        await host.PressAsync(Key.Tab);
        host.Type("Амстердам");
        await host.PressAsync(Key.Enter);
        host.Type("Amsterdam");

        // The last answer is still being typed
        using (var saved = await SaveAsync(host))
        {
            Assert.That(saved.Package.Rounds[0].Themes[1].Name, Is.EqualTo("Столицы"));
            Assert.That(Describe(saved.Package.Rounds[0].Themes[1]), Is.EqualTo(new[] { "100: Столица Франции = Париж", "200: Столица Нидерландов = Амстердам, Amsterdam" }));
        }

        // The price is corrected on the way back
        await host.PressAsync(Key.Escape);
        await host.PressAsync(Key.Up);
        Assert.That(host.Document.ActiveNode, Is.EqualTo(theme.Questions[0]));
        await host.ClickAsync(host.Find<TextBox>(theme.Questions[0], "priceBox"));
        host.App.Window.SelectAll();
        host.Type("150");
        await host.PressAsync(Key.Enter);
        Assert.That(host.Focused, Is.EqualTo(host.GetView(theme.Questions[0])), "Arrows must not change the price any more");
        await host.PressAsync(Key.Down);
        Assert.That(theme.Questions.Select(question => question.Model.Price), Is.EqualTo(new[] { 150, 200 }));
        Assert.That(host.Document.ActiveNode, Is.EqualTo(theme.Questions[1]));
    }

    [AvaloniaTest]
    public async Task QuestionOfFrames_IsCreatedFromFiles()
    {
        using var host = await TreeHost.StartAsync(TestPackages.CreateSimple(1, 1, 2));
        var theme = host.Package.Rounds[0].Themes[0];
        var folder = TestPictures.CreateFolder(Enumerable.Range(1, 6).Select(number => $"кадр {number}.jpg"));

        await host.ClickAsync(host.GetEmptyPoint(theme), MouseButton.Right);
        await host.ClickAsync(host.App.Window.GetMenuItem("Добавить вопрос")!);
        var question = await WaitForQuestionAsync(host, theme, 3);

        await host.DropFilesAsync(host.GetPoint(host.GetView(question).FindDescendant<ContentItemsView>()!), [.. Directory.GetFiles(folder).Reverse()]);
        Assert.That(question.Model.GetContent().Select(item => item.Value), Is.EqualTo(Enumerable.Range(1, 6).Select(number => $"кадр {number}.jpg")));

        // New pictures are selected, the right button does not change it. A digit sets the duration of all of them
        await host.App.WaitAsync(() => host.Focused is ContentItemView);
        await host.ClickAsync(host.GetPoint(host.GetView(question).FindDescendant<ContentItemView>()!), MouseButton.Right);
        await host.PressAsync(Key.Escape);
        await host.PressAsync(Key.D5);
        await host.PressAsync(Key.Enter);
        Assert.That(question.Model.GetContent().Select(item => item.Duration.TotalSeconds), Is.All.EqualTo(5));

        await host.ClickAsync(host.GetView(question).FindDescendant<AnswersView>()!.FindDescendant<TextBox>()!);
        host.Type("Фильм");
        await host.PressAsync(Key.Escape);
        await host.PressAsync(Key.Left);
        await host.App.WaitAsync(() => host.GetView(question).FindDescendant<SummaryFrame>() != null);
        await host.ScreenshotAsync("scenario-frames");

        // Space shows how the question is played, Escape returns to the tree
        await host.PressAsync(Key.Space);
        await host.App.WaitAsync(() => host.Document.Dialog is QuestionPlayViewModel);
        await host.PressAsync(Key.Escape);
        await host.App.WaitAsync(() => host.Document.Dialog == null);
        await host.LayoutAsync();
        Assert.That(host.Focused, Is.EqualTo(host.GetView(question)));

        using var saved = await SaveAsync(host);
        Assert.That(Describe(saved.Package.Rounds[0].Themes[0])[2], Is.EqualTo("300: кадр 1.jpg + кадр 2.jpg + кадр 3.jpg + кадр 4.jpg + кадр 5.jpg + кадр 6.jpg = Фильм"));
        Assert.That(saved.Images, Has.Count.EqualTo(6));
    }

    [AvaloniaTest]
    public async Task Package_IsRearranged_AndRestoredByUndo()
    {
        using var host = await TreeHost.StartAsync(TestPackages.CreateSimple(2, 2, 3));
        var round = host.Package.Rounds[0];
        var before = host.GetXml();

        await host.ClickAsync(host.Find<TreeExpander>(round.Themes[0]));
        await host.ClickAsync(host.Find<TreeExpander>(round.Themes[1]));

        // A question goes to another theme, its place gets a copy of the next one
        await host.DragAsync(host.GetPoint(host.Find<TreeGrip>(round.Themes[0].Questions[0])), host.GetEmptyPoint(round.Themes[1].Questions[1], 0.8));
        await host.SelectAsync(round.Themes[0].Questions[0]);
        await host.PressAsync(Key.D, Command);

        // The theme gets a new name and goes down
        await host.ClickAsync(host.Find<TextBox>(round.Themes[0], "nameBox"));
        host.App.Window.SelectAll();
        host.Type("Новое имя");
        await host.PressAsync(Key.Enter);
        await host.PressAsync(Key.Down, RawInputModifiers.Alt);

        // An unnecessary question is removed
        await host.SelectAsync(round.Themes[0].Questions[0]);
        await host.PressAsync(Key.Back);

        var themes = round.Themes.Select(theme => $"{theme.Model.Name}: {string.Join(", ", theme.Questions.Select(question => $"{question.Model.Price} {question.Right[0]}"))}");
        Assert.That(themes, Is.EqualTo(new[] { "R1T2: 200 R1T2Q2, 300 R1T1Q1, 400 R1T2Q3", "Новое имя: 100 R1T1Q2, 200 R1T1Q2, 300 R1T1Q3" }));
        var after = host.GetXml();

        for (var i = 0; i < 5; i++)
        {
            await host.PressAsync(Key.Z, Command);
        }

        Assert.That(host.GetXml(), Is.EqualTo(before));
        Assert.That(host.Document.OperationsManager.Undo.CanExecute(null), Is.False, "Every action of the user is a single step");

        for (var i = 0; i < 5; i++)
        {
            await host.PressAsync(Key.Z, Command | RawInputModifiers.Shift);
        }

        Assert.That(host.GetXml(), Is.EqualTo(after));
    }
}
