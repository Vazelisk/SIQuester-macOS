using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using NUnit.Framework;
using SIPackages.Core;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Complete work of a package author with the mouse and the keyboard only: from the start page to the opened again package.
/// </summary>
internal sealed class UserJourneyTests
{
    private static ContentItemsViewModel GetBody(QuestionViewModel question) =>
        question.Parameters.First(parameter => parameter.Key == QuestionParameterNames.Question).Value.ContentValue!;

    [AvaloniaTest]
    public async Task Author_CreatesChecksAndSavesPackage()
    {
        using var host = await AppHost.StartAsync();
        using var dialogs = new TestDialogs(App.Current!.PlatformManager);
        var user = new TestUser(host);

        // 1. New package
        await user.ClickAsync("Новый пакет");
        await user.ClickAsync("Один раунд");
        await user.PressAsync(Key.Tab);
        await host.ScreenshotAsync("journey-1-new");
        await user.ClickAsync("Создать");
        await host.WaitAsync(() => host.Main.ActiveDocument != null);
        await host.LayoutAsync(300);
        await host.ScreenshotAsync("journey-2-created");

        // 2. Pictures are dragged from Finder to the first question
        using var tree = await TreeHost.AttachAsync(host);
        var theme = tree.Package.Rounds[0].Themes[0];
        var question = theme.Questions[0];
        var folder = TestPictures.CreateFolder(["кадр 1.png", "кадр 2.png", "кадр 10.png"]);

        if (tree.TryGetView(question) == null)
        {
            await user.ClickAsync(tree.GetEmptyPoint(theme));
            await user.PressAsync(Key.Right);
        }

        await user.DropFilesAsync(tree.GetEmptyPoint(question), Path.Combine(folder, "кадр 10.png"), Path.Combine(folder, "кадр 2.png"), Path.Combine(folder, "кадр 1.png"));
        await host.ScreenshotAsync("journey-3-dropped");
        Assert.That(GetBody(question).Where(item => item.Model.IsRef).Select(item => item.Model.Value), Is.EqualTo(new[] { "кадр 1.png", "кадр 2.png", "кадр 10.png" }));

        // 3. Name of the theme and answers are typed
        await user.ClickAsync(tree.GetView(theme).FindDescendant<TextBox>(box => box.IsEffectivelyVisible)!);
        await user.TypeAsync("Кино");
        await user.ClickAsync(tree.GetEmptyPoint(question));
        await user.PressAsync(Key.Right);
        await host.LayoutAsync(300);
        await user.ClickAsync("Правильный ответ");
        await user.TypeAsync("Рио\nRIO");
        await host.ScreenshotAsync("journey-4-answers");

        // 4. The next question is a text
        var second = theme.Questions[1];
        await user.ClickAsync(tree.GetEmptyPoint(second));
        Assert.That(question.Right, Is.EqualTo(new[] { "Рио", "RIO" }));
        await user.PressAsync(Key.Right);
        await host.LayoutAsync(300);
        await user.ClickAsync("Текст вопроса. Сюда можно перетащить картинки, аудио и видео");
        await user.TypeAsync("Столица Франции?");
        await user.ClickAsync("Правильный ответ");
        await user.TypeAsync("Париж");
        await user.ClickAsync(tree.GetEmptyPoint(second));
        Assert.That(GetBody(second).Single().Model.Value, Is.EqualTo("Столица Франции?"));
        Assert.That(second.Right, Is.EqualTo(new[] { "Париж" }));
        await host.ScreenshotAsync("journey-5-second");

        // 5. Preview
        await user.ClickAsync(tree.GetEmptyPoint(question));
        await user.PressAsync(Key.P, command: true);
        await host.LayoutAsync(1500);
        await host.ScreenshotAsync("journey-6-preview", user.Window);
        Assert.That(host.Document.Dialog, Is.Not.Null);
        await user.PressAsync(Key.Escape);
        await host.LayoutAsync(300);
        Assert.That(host.Document.Dialog, Is.Null);

        // 6. Check of the package
        await user.PressAsync(Key.K, command: true);
        await host.LayoutAsync(2500);
        await host.ScreenshotAsync("journey-7-check", user.Window);
        await user.PressAsync(Key.Escape);

        // 7. Bulk edit
        await user.PressAsync(Key.E, command: true);
        await host.LayoutAsync(1500);
        await host.ScreenshotAsync("journey-8-bulk", user.Window);
        await user.PressAsync(Key.Escape);

        // 8. Saving
        dialogs.SavedFile = Path.Combine(TestEnvironment.CreateFolder(), "Кино.siq");
        await user.PressAsync(Key.S, command: true);
        await host.WaitAsync(() => !host.Document.Changed);
        await host.ScreenshotAsync("journey-9-saved");
        var saved = tree.GetXml();
        await user.PressAsync(Key.W, command: true);
        await host.WaitAsync(() => host.Main.DocList.Count == 0);
        await host.ScreenshotAsync("journey-10-start");

        // 9. The package is opened again from the list of recent files
        await user.ClickAsync("Кино.siq");
        await host.WaitAsync(() => host.Main.ActiveDocument != null);
        await host.LayoutAsync(500);
        using var reopened = await TreeHost.AttachAsync(host);
        Assert.That(reopened.GetXml(), Is.EqualTo(saved));
        Assert.That(reopened.Document.Images.Files, Has.Count.EqualTo(3));
        Assert.That(host.Messages, Is.Empty);
        await host.ScreenshotAsync("journey-11-reopened");
        TestEnvironment.Export(dialogs.SavedFile, "journey.siq");
    }
}
