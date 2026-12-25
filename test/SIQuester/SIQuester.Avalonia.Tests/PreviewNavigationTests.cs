using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using NUnit.Framework;
using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Controls;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views.Dialogs;
using SIQuester.Mac.Views.Player;
using SIQuester.Model;
using SIQuester.ViewModel;
using System.Runtime.CompilerServices;
using Utils;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Question preview inside the application: checking of questions one after another and closing during the playback.
/// </summary>
internal sealed class PreviewNavigationTests
{
    /// <summary>
    /// Address opened in the browser.
    /// </summary>
    private string? _address;

    /// <summary>
    /// Opens a package of a film quiz: every question consists of several frames.
    /// </summary>
    private static async Task<DialogHost> StartWithFramesAsync(ViewMode mode = ViewMode.TreeFull)
    {
        var host = await DialogHost.StartAsync(TestPackages.CreateSimple(rounds: 2, themes: 1, questions: 2));
        AppSettings.Default.View = mode;

        for (var i = 0; i < host.Questions.Count; i++)
        {
            var body = host.Questions[i].Model.Parameters[QuestionParameterNames.Question].ContentValue!;
            body.Clear();

            for (var frame = 1; frame <= 3; frame++)
            {
                var name = $"film{i + 1}_{frame}.jpg";
                host.Document.Images.AddFile(TestPictures.Create(Path.Combine(TestEnvironment.CreateFolder(), name), 640, 360, i * 3 + frame));
                body.Add(new ContentItem { Type = ContentTypes.Image, IsRef = true, Value = name, Duration = TimeSpan.FromSeconds(5) });
            }
        }

        // The model is changed directly, so the document does not know that it must be saved
        await host.App.LayoutAsync();
        return host;
    }

    /// <summary>
    /// Clicks the question and the "play" button of the document.
    /// </summary>
    private static async Task<QuestionPlayView> OpenAsync(DialogHost host, QuestionViewModel question)
    {
        host.Document.Navigate.Execute(question);
        await host.App.WaitAsync(() => host.Document.ActiveNode == question);
        await host.App.LayoutAsync(100);

        var row = host.Find<Control>(control => EditScope.GetNode(control) == question && control.IsEffectivelyVisible);
        await host.User.ClickAsync(host.User.GetPoint(row, 0, 0) + new Point(20, 8));

        await host.User.ClickAsync(host.Find<Button>(button => button.IsEffectivelyVisible && (ToolTip.GetTip(button) as string)?.StartsWith("Предпросмотр вопроса", StringComparison.Ordinal) == true));
        await host.App.WaitAsync(() => host.TryFind<QuestionPlayView>() is { Player: not null });
        await host.App.LayoutAsync();
        return host.Find<QuestionPlayView>();
    }

    private static string? GetPicture(DialogHost host, QuestionPlayView view) =>
        host.Find<QuestionTable>().FindDescendant<MediaImage>() is { Source: not null, Path: { } path } ? view.Player!.Media.GetName(path) : null;

    [AvaloniaTest]
    public async Task Questions_AreCheckedOneAfterAnother([Values(ViewMode.TreeFull, ViewMode.Flat)] ViewMode mode)
    {
        using var host = await StartWithFramesAsync(mode);

        try
        {
            var changeCount = 0;
            host.Document.OperationsManager.Changed += () => changeCount++;

            var questions = host.Questions;
            var view = await OpenAsync(host, questions[1]);

            Assert.That(view.questionNumber.Text, Is.EqualTo("Вопрос 2 из 4"));
            Assert.That(view.Player!.Description, Is.EqualTo("R1 · R1T1, 200 · С кнопкой"));
            await host.App.WaitAsync(() => GetPicture(host, view) == "film2_1.jpg");

            // Frames are skipped, then the question of the next round is opened
            await host.User.PressAsync(Key.Space);
            await host.App.WaitAsync(() => GetPicture(host, view) == "film2_2.jpg");
            await host.User.PressAsync(Key.Down);
            Assert.That(view.Player.Question, Is.EqualTo(questions[2]));
            Assert.That(view.Player.IsPlaying, Is.True);
            Assert.That(view.questionNumber.Text, Is.EqualTo("Вопрос 3 из 4"));
            await host.App.WaitAsync(() => GetPicture(host, view) == "film3_1.jpg");

            // The next question is offered when this one is over
            Assert.That(host.User.Sees("Следующий вопрос"), Is.True, "Hint of the button");
            Assert.That(view.continueButton.IsVisible, Is.False);
            await host.User.PressAsync(Key.A);
            await host.User.PressAsync(Key.Space);
            await host.ScreenshotAsync($"play-finished-{mode}");
            await host.User.ClickAsync(view.continueButton);
            Assert.That(view.Player.Question, Is.EqualTo(questions[3]));
            Assert.That(view.continueButton.IsVisible, Is.False);
            Assert.That(view.nextQuestionButton.IsEnabled, Is.False);
            await host.User.PressAsync(Key.Down);
            Assert.That(view.Player.Question, Is.EqualTo(questions[3]), "This question is the last");

            await host.User.PressAsync(Key.Up);
            Assert.That(view.Player.Question, Is.EqualTo(questions[2]));
            Assert.That(view.IsFocused, Is.True);

            // The author goes on with the last shown question
            await host.User.PressAsync(Key.Escape);
            Assert.That(host.Document.Dialog, Is.Null);
            await host.App.WaitAsync(() => host.Document.ActiveNode == questions[2]);
            await host.App.LayoutAsync(500);
            Assert.That(host.Document.ActiveNode, Is.EqualTo(questions[2]), "The previous question must not become active again");
            Assert.That(changeCount, Is.Zero, "Viewing changes nothing");
            Assert.That(EditScope.GetNode(GetFocusedNode(host)), Is.EqualTo(questions[2]));
        }
        finally
        {
            AppSettings.Default.View = ViewMode.TreeFull;
        }
    }

    /// <summary>
    /// Gets the closest container of the focused control which represents a package node.
    /// </summary>
    private static Control GetFocusedNode(DialogHost host) =>
        (host.App.Window.FocusManager?.GetFocusedElement() as Control).FindAncestor<Control>(control => EditScope.GetNode(control) != null)
        ?? throw new InvalidOperationException("The focus is not in the document");

    [AvaloniaTest]
    public async Task EmptyCells_AreSkipped()
    {
        using var host = await StartWithFramesAsync();
        var questions = host.Questions;
        questions[2].Model.Price = Question.InvalidPrice;

        var view = await OpenAsync(host, questions[1]);
        Assert.That(view.questionNumber.Text, Is.EqualTo("Вопрос 2 из 3"));
        await host.User.PressAsync(Key.Down);
        Assert.That(view.Player!.Question, Is.EqualTo(questions[3]));
    }

    [AvaloniaTest]
    public async Task Preview_IsClosed_DuringThePlayback([Values] bool isTabClosed)
    {
        using var host = await DialogHost.StartWithDemoAsync();
        var view = await host.OpenPreviewAsync(17, isPlaying: true);
        await host.User.ClickAsync(view.browserButton);

        using var page = await PlayerPageClient.OpenAsync(host.App, host.OpenedAddress!);
        await host.App.WaitAsync(() => view.Player!.CanPlayMedia);
        await page.PostAsync(new { type = "mediaOpened", kind = "video", duration = 10 });
        await host.App.WaitAsync(() => view.Player!.StepProgress > 0);

        if (isTabClosed)
        {
            host.App.Window.ActiveWorkspace!.Close.Execute(null);
            await host.App.WaitAsync(() => host.App.Main.DocList.Count == 0);
        }
        else
        {
            await host.User.ClickAsync(host.Find<Button>(button => button.Name == "closeDialogButton"));
            Assert.That(host.Document.Dialog, Is.Null);
        }

        // The page is stopped and late messages do no harm
        await host.App.WaitAsync(() => page.IsClosed);
        await host.App.LayoutAsync(200);
        Assert.That(view.Player, Is.Null);
        Assert.That(host.TryFind<QuestionPlayView>(), Is.Null);
        Assert.That(host.App.Messages, Is.Empty);
    }

    [AvaloniaTest]
    public async Task ClosedPackage_IsReleased_AfterAllDialogs()
    {
        using var host = await AppHost.StartAsync();
        var opener = Browser.Opener;
        WeakReference document;

        try
        {
            Browser.Opener = value => _address = value;
            document = await UseDialogsAsync(host);
        }
        finally
        {
            Browser.Opener = opener;
        }

        for (var i = 0; i < 20 && document.IsAlive; i++)
        {
            await host.LayoutAsync(100);
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
        }

        Assert.That(document.IsAlive, Is.False);
    }

    /// <summary>
    /// Shows all dialogs and closes the package. Nothing remains on the stack of the caller.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private async Task<WeakReference> UseDialogsAsync(AppHost host)
    {
        host.Main.Open.Execute(TestEnvironment.CopyPackage(TestEnvironment.DemoPackage));
        await host.WaitAsync(() => host.Main.ActiveDocument != null);

        var document = host.Document;
        var user = new TestUser(host);

        document.PlayQuestion.Execute(document.Package.Rounds[0].Themes[1].Questions[2]);
        await host.LayoutAsync(200);
        await user.ClickAsync("Открыть в браузере");

        using (var page = await PlayerPageClient.OpenAsync(host, _address!))
        {
            await page.ReadAsync(8);
            await user.PressAsync(Key.Down);
            await user.PressAsync(Key.Escape);
        }

        foreach (var command in new[] { document.ExportDinabank, document.SelectThemes })
        {
            command.Execute(null);
            await host.LayoutAsync(200);
            await user.PressAsync(Key.Escape);
            Assert.That(document.Dialog, Is.Null);
        }

        await document.Close.ExecuteAsync(null);
        await host.WaitAsync(() => host.Main.DocList.Count == 0);
        return new WeakReference(document);
    }
}
