using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using NUnit.Framework;
using SIPackages;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Tools.Wizards;
using SIQuester.Mac.Tools.Wizards.Views;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Everyday work of a quiz author from the start page to the saved package. Everything is done with the mouse and the keyboard.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class WizardScenarioTests
{
    private static FrameView GetFrame(Control view, string name) => view.GetVisualDescendants().OfType<FrameView>().First(frame => ((FrameItem)frame.DataContext!).Name == name);

    /// <summary>
    /// The user's case: a folder with frames, a list of answers, one picture has a wrong name.
    /// </summary>
    /// <param name="host">Window.</param>
    /// <param name="dialogs">System dialogs.</param>
    /// <param name="folder">Folder with pictures of 88 films.</param>
    /// <param name="frames">Number of pictures of one film.</param>
    /// <param name="answers">List of answers.</param>
    /// <returns>Path to the saved package.</returns>
    internal static async Task<string> CreateFromFolderAsync(AppHost host, FakeWizardDialogs dialogs, string folder, int frames, string answers)
    {
        File.Move(Path.Combine(folder, $"film05_{frames}.jpg"), Path.Combine(folder, "film06_0.jpg"));

        host.Click(host.Window.Get<Button>("framesWizard"));
        var view = await host.GetPageAsync<MediaFolderWizardView>();
        var viewModel = (MediaFolderWizardViewModel)view.DataContext!;

        await host.DropFilesAsync(view, folder);
        await host.WaitAsync(() => viewModel.HasFiles && !viewModel.IsBusy);

        dialogs.ClipboardText = answers;
        host.PressCommand(Key.V);
        await host.WaitAsync(() => viewModel.Answers.IsComplete);

        // The problem leads to the question, the picture from the next question is moved to it
        Assert.That(viewModel.Preview.Problems.Select(problem => problem.Message), Is.EqualTo(new[]
        {
            $"Вопрос 5 («film05»): {WizardText.Files(frames - 1)}, а в остальных {frames}",
            $"Вопрос 6 («film06»): {WizardText.Files(frames + 1)}, а в остальных {frames}",
        }));

        await host.LayoutAsync();
        host.Click(view.FindDescendant<Button>(button => button.Classes.Contains("problem"))!);
        await host.LayoutAsync();
        host.Click(GetFrame(view, "film06_0.jpg"));
        host.Press(Key.Left, RawInputModifiers.Alt);
        Assert.That(viewModel.Preview.Problems, Is.Empty);

        host.Click(view.Get<Button>("create"));
        await host.WaitAsync(() => host.Main.ActiveDocument != null, 30000);
        await host.LayoutAsync();
        Assert.That(host.Main.DocList, Has.Count.EqualTo(1), "The wizard is closed when the package is created");
        Assert.That(host.Messages, Is.Empty);

        await PreviewQuestionAsync(host, $"scenario-play-{frames}");
        return await host.SaveAndCheckAsync();
    }

    /// <summary>
    /// Opens the preview of a question and closes it.
    /// </summary>
    /// <param name="host">Window.</param>
    /// <param name="screenshot">Name of the screenshot. Test classes work in parallel, so it must be unique.</param>
    private static async Task PreviewQuestionAsync(AppHost host, string screenshot)
    {
        EditScope.SelectNode(host.Document, host.Document.Package.Rounds[0].Themes[0].Questions[0]);
        host.Document.PlayQuestion.Execute(host.Document.ActiveNode);
        await host.WaitAsync(() => host.Document.Dialog != null);
        await host.ScreenshotAsync(screenshot);
        host.Press(Key.Escape);
        await host.WaitAsync(() => host.Document.Dialog == null);
    }

    [AvaloniaTest]
    public async Task FolderAndAnswers_BecomePackage()
    {
        using var dialogs = new FakeWizardDialogs();
        using var host = await AppHost.StartAsync();
        var path = await CreateFromFolderAsync(host, dialogs, TestPictures.CreateFolder(WizardActions.GetFilmNames(88, 2), 96, 54), 2, WizardActions.GetAnswers(88));

        using var saved = SIDocument.Load(File.OpenRead(path));
        Assert.That(saved.Package.Rounds.Select(round => round.Themes.Count), Is.EqualTo(new[] { 6, 6, 5, 5 }));
        Assert.That(saved.Package.Rounds[3].Themes[4].Questions[3].Price, Is.EqualTo(1600));
        Assert.That(saved.Package.Rounds[0].Themes[1].Questions[0].GetContent().Select(item => item.Value), Is.EqualTo(new[] { "film05_1.jpg", "film06_0.jpg" }));
        Assert.That(saved.Images.Count(), Is.EqualTo(176));
    }

    [AvaloniaTest]
    public async Task Frames_AreAdded_ToOpenedPackage()
    {
        using var dialogs = new FakeWizardDialogs { ClipboardText = WizardActions.GetAnswers(4) };
        using var host = await AppHost.StartAsync(TestPackages.CreateSimple(2, 2));
        var document = host.Document;
        var before = PackageComparer.Describe(document.Package.Model);
        var (viewModel, view) = await host.OpenMediaWizardAsync();

        await host.DropFilesAsync(view, TestPictures.CreateFolder(WizardActions.GetFilmNames(4, 3)));
        await host.WaitAsync(() => viewModel.HasFiles && !viewModel.IsBusy);
        host.PressCommand(Key.V);
        await host.WaitAsync(() => viewModel.Answers.IsComplete);

        // The place of the result is selected near the button
        var target = view.Get<ComboBox>("target");
        host.Click(target);
        host.Press(Key.Down);
        host.Press(Key.Down);
        host.Press(Key.Enter);
        Assert.That(viewModel.Target.Selected.Title, Is.EqualTo("Добавить темы в «simple», R1"));
        await host.ScreenshotAsync("scenario-add");

        host.Click(view.Get<Button>("create"));
        await host.WaitAsync(() => host.Main.ActiveDocument == document);
        Assert.That(document.Package.Rounds[0].Themes.Select(theme => theme.Model.Name), Is.EqualTo(new[] { "R1T1", "R1T2", "Тема 5" }));
        Assert.That(document.ActiveNode, Is.SameAs(document.Package.Rounds[0].Themes[2]), "New questions are shown to the user");
        Assert.That(document.Images.Files, Has.Count.EqualTo(12));
        await host.SaveAndCheckAsync();

        host.PressCommand(Key.Z);
        Assert.That(PackageComparer.Describe(document.Package.Model), Is.EqualTo(before), "One step of undo");
        Assert.That(document.Images.Files, Is.Empty);
    }
}
