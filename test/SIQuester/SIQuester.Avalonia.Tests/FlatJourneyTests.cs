using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using NUnit.Framework;
using SIPackages;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views.Flat;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Everyday work of a quiz author in the tiles view with the mouse, the keyboard and files from Finder:
/// a theme about films, where every question consists of several frames.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class FlatJourneyTests
{
    private static string[] Frames(QuestionViewModel question) => [.. question.Model.GetContent().Select(item => item.Value)];

    [AvaloniaTest]
    public async Task Author_FillsTheme_WithFrames()
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(1, 1, 0));
        using var dialogs = new TestDialogs(App.Current!.PlatformManager);
        var user = new TestUser(host.App);
        var theme = host.Package.Rounds[0].Themes[0];

        // 1. The theme is renamed and gets questions. The edit panel is opened by itself
        await user.ClickAsync(host.Cell(theme));
        await user.PressAsync(Key.Enter);
        await user.TypeAsync("Кино");
        await user.PressAsync(Key.Enter);

        for (var i = 0; i < 3; i++)
        {
            await user.ClickAsync(host.View.FindDescendant<AddCellView>(cell => cell.Node == theme)!.FindDescendant<Button>()!);
        }

        await user.PressAsync(Key.Escape);
        Assert.That(theme.Model.Name, Is.EqualTo("Кино"));
        Assert.That(theme.Questions.Select(question => question.Model.Price), Is.EqualTo(new[] { 100, 200, 300 }));

        // 2. Frames are dragged from Finder to tiles
        var folder = TestPictures.CreateFolder(Enumerable.Range(1, 3).SelectMany(film => Enumerable.Range(1, 6).Select(frame => $"film{film}_{frame}.png")));

        for (var film = 1; film <= 3; film++)
        {
            var files = Enumerable.Range(1, 6).Reverse().Select(frame => Path.Combine(folder, $"film{film}_{frame}.png"));
            await user.DropFilesAsync(host.PointOf(host.Cell(theme.Questions[film - 1])), [.. files]);
        }

        Assert.That(Frames(theme.Questions[1]), Is.EqualTo(new[] { "film2_1.png", "film2_2.png", "film2_3.png", "film2_4.png", "film2_5.png", "film2_6.png" }));

        // 3. Answers are typed one after another without the mouse
        await user.ClickAsync(host.Cell(theme.Questions[0]));
        await user.PressAsync(Key.Enter);

        foreach (var answer in new[] { "Олдбой", "Маска", "Рио" })
        {
            await user.TypeAsync(answer);
            await user.PressAsync(Key.Right, command: true, alt: true);
        }

        await user.PressAsync(Key.Escape);
        Assert.That(theme.Questions.Select(question => question.Right[0]), Is.EqualTo(new[] { "Олдбой", "Маска", "Рио" }));
        Assert.That(host.AreTilesFocused);

        // 4. The largest scale shows frames and answers. A question is moved with the mouse, prices stay on their places
        await user.PressAsync(Key.OemPlus, command: true);
        Assert.That(host.Cell(theme.Questions[0]), Is.TypeOf<QuestionCardView>());
        await host.App.ScreenshotAsync("flat-journey");
        await host.DragAsync(host.PointOf(host.Cell(theme.Questions[2]), 0.5, 0.05), host.PointOf(host.Cell(theme.Questions[0]), 0.1));
        Assert.That(theme.Questions.Select(question => (question.Model.Price, question.Right[0])), Is.EqualTo(new[] { (100, "Рио"), (200, "Олдбой"), (300, "Маска") }));

        // 5. A mistake is undone, the package is saved
        await user.PressAsync(Key.Back);
        Assert.That(theme.Questions, Has.Count.EqualTo(2));
        await user.PressAsync(Key.Z, command: true);
        Assert.That(theme.Questions, Has.Count.EqualTo(3));
        await user.PressAsync(Key.S, command: true);
        await host.App.WaitAsync(() => !host.Document.Changed && !host.Document.IsSaving);

        using var saved = SIDocument.Load(new MemoryStream(File.ReadAllBytes(host.Document.Path)));
        Assert.That(saved.Package.Rounds[0].Themes[0].Questions.Select(question => question.Right[0]), Is.EqualTo(new[] { "Рио", "Олдбой", "Маска" }));
        Assert.That(saved.Images.Count(), Is.EqualTo(18));
        Assert.That(host.App.Messages, Is.Empty);
    }
}
