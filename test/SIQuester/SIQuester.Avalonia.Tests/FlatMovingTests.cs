using Avalonia.Headless.NUnit;
using Avalonia.Input;
using NUnit.Framework;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Model;
using SIQuester.ViewModel;
using static SIQuester.Mac.Tests.FlatHost;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Changing of the package with the keyboard: tiles are moved, copied and deleted.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class FlatMovingTests
{
    private const RawInputModifiers Command = RawInputModifiers.Control; // The headless platform uses the Windows configuration

    [AvaloniaTest]
    public async Task Delete_RemovesNode_AndSelectionStays([Values(Key.Back, Key.Delete)] Key key)
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(1, 2, 3));
        await host.ClickAsync(host.Question(0, 0, 1));

        Assert.That(await host.SelectWithAsync(key), Is.EqualTo("R1T1Q3"), "The next question is selected");
        Assert.That(Answers(host.Package.Rounds[0].Themes[0]), Is.EqualTo(new[] { "R1T1Q1", "R1T1Q3" }));
        Assert.That(host.AreTilesFocused);

        host.Undo();
        Assert.That(Answers(host.Package.Rounds[0].Themes[0]), Is.EqualTo(new[] { "R1T1Q1", "R1T1Q2", "R1T1Q3" }));

        await host.ClickAsync(host.Package.Rounds[0].Themes[1]);
        Assert.That(await host.SelectWithAsync(key), Is.EqualTo("R1T1"), "The last theme is removed, the previous one is selected");
        Assert.That(host.Package.Rounds[0].Themes, Has.Count.EqualTo(1));

        await host.ClickAsync(host.Package);
        await host.SelectWithAsync(key);
        Assert.That(host.Package.Rounds, Has.Count.EqualTo(1), "The package itself cannot be removed");
    }

    /// <summary>
    /// The user deletes questions one after another starting from the last one. The theme is selected only when it is empty.
    /// </summary>
    [AvaloniaTest]
    public async Task RepeatedDelete_RemovesQuestions_AndNotTheirTheme()
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(2, 2, 3));
        var themes = host.Package.Rounds[0].Themes;
        await host.ClickAsync(host.Question(0, 1, 2));

        foreach (var expected in new[] { "R1T2Q2", "R1T2Q1", "R1T2" })
        {
            Assert.That(await host.SelectWithAsync(Key.Back), Is.EqualTo(expected));
        }

        Assert.That(themes.Select(theme => theme.Questions.Count), Is.EqualTo(new[] { 3, 0 }));
        Assert.That(await host.SelectWithAsync(Key.Back), Is.EqualTo("R1T1"), "The empty theme is removed");
        Assert.That(host.Package.Rounds.Select(round => round.Themes.Count), Is.EqualTo(new[] { 1, 2 }));
    }

    /// <summary>
    /// At the smallest scale questions have no tiles, so the user does not see which of them is active.
    /// </summary>
    [AvaloniaTest]
    public async Task InvisibleQuestion_IsNotDeleted([Values] DeleteWay way)
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(2, 2, 3));
        var theme = host.Package.Rounds[0].Themes[1];
        await host.ClickAsync(host.Question(0, 1, 2));
        AppSettings.Default.FlatScale = FlatScale.Round;
        await host.LayoutAsync();
        host.View.FocusTiles();

        await PressAsync();
        Assert.That(theme.Questions, Has.Count.EqualTo(3));
        Assert.That(host.Document.ActiveNode, Is.EqualTo(theme), "Now the user sees what will be deleted");

        await PressAsync();
        Assert.That(host.Package.Rounds[0].Themes, Has.Count.EqualTo(1));

        async Task PressAsync()
        {
            switch (way)
            {
                case DeleteWay.Key:
                    await host.PressAsync(Key.Back);
                    break;

                case DeleteWay.Menu:
                    host.Window.DeleteActive();
                    break;

                case DeleteWay.Cut:
                    host.Window.Cut();
                    break;
            }

            await host.LayoutAsync();
        }
    }

    public enum DeleteWay
    {
        Key,
        Menu,
        Cut,
    }

    [AvaloniaTest]
    public async Task OptionArrows_MoveQuestion()
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(2, 2, 3));
        var (first, second) = (host.Package.Rounds[0].Themes[0], host.Package.Rounds[0].Themes[1]);
        var before = host.GetXml();
        await host.ClickAsync(host.Question(0, 0, 1));

        Assert.That(await host.SelectWithAsync(Key.Right, RawInputModifiers.Alt), Is.EqualTo("R1T1Q2"), "The moved question stays selected");
        Assert.That(Answers(first), Is.EqualTo(new[] { "R1T1Q1", "R1T1Q3", "R1T1Q2" }));
        Assert.That(first.Questions.Select(question => question.Model.Price), Is.EqualTo(new[] { 100, 200, 300 }));

        await host.SelectWithAsync(Key.Right, RawInputModifiers.Alt);
        Assert.That(Answers(first), Is.EqualTo(new[] { "R1T1Q1", "R1T1Q3" }));
        Assert.That(Answers(second), Is.EqualTo(new[] { "R1T1Q2", "R1T2Q1", "R1T2Q2", "R1T2Q3" }));

        await host.SelectWithAsync(Key.Left, RawInputModifiers.Alt);
        Assert.That(Answers(first), Is.EqualTo(new[] { "R1T1Q1", "R1T1Q3", "R1T1Q2" }));

        await host.SelectWithAsync(Key.Down, RawInputModifiers.Alt);
        Assert.That(Answers(second), Is.EqualTo(new[] { "R1T2Q1", "R1T2Q2", "R1T1Q2", "R1T2Q3" }));

        await host.SelectWithAsync(Key.Down, RawInputModifiers.Alt);
        Assert.That(Answers(host.Package.Rounds[1].Themes[0]), Is.EqualTo(new[] { "R2T1Q1", "R2T1Q2", "R1T1Q2", "R2T1Q3" }), "The question passes to the next round");

        // Every press is one undo step and the selection follows the question
        for (var i = 0; i < 5; i++)
        {
            host.Undo();
            await host.LayoutAsync();
            Assert.That((host.Document.ActiveNode as QuestionViewModel)?.Right[0], Is.EqualTo("R1T1Q2"));
        }

        Assert.That(host.GetXml(), Is.EqualTo(before));
        Assert.That(host.Document.OperationsManager.Undo.CanBeExecuted, Is.False);
        Assert.That(host.AreTilesFocused);
    }

    [AvaloniaTest]
    public async Task OptionArrows_MoveThemesAndRounds()
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(2, 2, 1));
        string[] themes(int round) => [.. host.Package.Rounds[round].Themes.Select(theme => theme.Model.Name)];

        await host.ClickAsync(host.Package.Rounds[0].Themes[0]);
        await host.SelectWithAsync(Key.Down, RawInputModifiers.Alt);
        Assert.That(themes(0), Is.EqualTo(new[] { "R1T2", "R1T1" }));

        await host.SelectWithAsync(Key.Down, RawInputModifiers.Alt);
        Assert.That(themes(0), Is.EqualTo(new[] { "R1T2" }));
        Assert.That(themes(1), Is.EqualTo(new[] { "R1T1", "R2T1", "R2T2" }));

        await host.ClickAsync(host.Package.Rounds[1]);
        await host.SelectWithAsync(Key.Up, RawInputModifiers.Alt);
        Assert.That(host.Package.Model.Rounds.Select(round => round.Name), Is.EqualTo(new[] { "R2", "R1" }));

        await host.SelectWithAsync(Key.Up, RawInputModifiers.Alt);
        Assert.That(host.Package.Model.Rounds.Select(round => round.Name), Is.EqualTo(new[] { "R2", "R1" }), "The first round cannot be moved up");

        host.Undo();
        host.Undo();
        host.Undo();
        Assert.That(host.Package.Model.Rounds.Select(round => string.Join(",", round.Themes.Select(theme => theme.Name))), Is.EqualTo(new[] { "R1T1,R1T2", "R2T1,R2T2" }));
    }

    [AvaloniaTest]
    public async Task Cut_And_Paste_WorkForTiles()
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(1, 2, 2));
        await host.ClickAsync(host.Question(0, 0, 0));
        await host.SelectWithAsync(Key.X, Command);
        Assert.That(Answers(host.Package.Rounds[0].Themes[0]), Is.EqualTo(new[] { "R1T1Q2" }));

        await host.ClickAsync(host.Package.Rounds[0].Themes[1]);
        host.Window.Paste();
        await host.App.WaitAsync(() => host.Package.Rounds[0].Themes[1].Questions.Count == 3);
        Assert.That(Answers(host.Package.Rounds[0].Themes[1]), Is.EqualTo(new[] { "R1T2Q1", "R1T2Q2", "R1T1Q1" }));
        await host.LayoutAsync();
        Assert.That(host.View.FindCell(host.Question(0, 1, 2)), Is.Not.Null);
    }

    [AvaloniaTest]
    public async Task CommandD_Duplicates()
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(1, 1, 2));
        var theme = host.Package.Rounds[0].Themes[0];
        await host.ClickAsync(theme.Questions[0]);

        Assert.That(await host.SelectWithAsync(Key.D, Command), Is.EqualTo("R1T1Q1"));
        Assert.That(Answers(theme), Is.EqualTo(new[] { "R1T1Q1", "R1T1Q1", "R1T1Q2" }));
        Assert.That(host.Document.ActiveNode, Is.EqualTo(theme.Questions[1]), "The copy is selected");
        Assert.That(host.AreTilesFocused);

        host.Undo();
        Assert.That(Answers(theme), Is.EqualTo(new[] { "R1T1Q1", "R1T1Q2" }));
    }

    [AvaloniaTest]
    public async Task UndoOfAddition_SelectsNeighbour()
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(1, 1, 2));
        var theme = host.Package.Rounds[0].Themes[0];
        await host.ClickAsync(theme);

        await host.PressAsync(Key.Enter, Command);
        Assert.That(host.Document.ActiveNode, Is.EqualTo(theme.Questions[2]));

        host.Undo();
        await host.LayoutAsync();
        Assert.That(host.Document.ActiveNode, Is.EqualTo(theme.Questions[1]), "A removed question must not stay active: everything typed there would be lost");
        Assert.That(theme.Questions[1].IsSelected);
    }
}
