using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using NUnit.Framework;
using SIQuester.Mac.Controls;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Views.Player;
using SIQuester.Model;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Question preview: simple board and controls.
/// </summary>
internal sealed class QuestionBoardTests
{
    private static string[] GetTexts(DialogHost host) => [.. host.Find<Grid>(grid => grid.Name == "contentGrid").Children.OfType<FittedText>().Select(text => text.Text ?? "")];

    [AvaloniaTest]
    public async Task Keyboard_ControlsThePlayback()
    {
        using var host = await DialogHost.StartWithDemoAsync();
        var view = await host.OpenPreviewAsync(14, isPlaying: true);
        var player = view.Player!;
        await host.App.LayoutAsync();

        Assert.That(view.IsFocused, Is.True, "Keys must work without a click");
        Assert.That(player.IsPlaying, Is.True);
        Assert.That(host.Find<FittedText>().Text, Does.StartWith("Это устный текст"));
        Assert.That(player.Title, Is.EqualTo("Часть 1 из 2 · Текст"));

        await host.User.PressAsync(Key.P);
        Assert.That(player.IsPlaying, Is.False);
        Assert.That(view.playIcon.IsVisible, Is.True);

        await host.User.PressAsync(Key.Space);
        Assert.That(GetTexts(host).Single(), Does.StartWith("А это второй фрагмент"));

        await host.User.PressAsync(Key.Space);
        Assert.That(player.Step!.Kind, Is.EqualTo(PlayStepKind.Answering));
        Assert.That(GetTexts(host), Has.Length.EqualTo(1), "The question stays on the screen");

        await host.User.PressAsync(Key.Left);
        await host.User.PressAsync(Key.Left);
        Assert.That(player.StepIndex, Is.Zero);

        await host.User.PressAsync(Key.A);
        Assert.That(GetTexts(host), Is.EqualTo(new[] { "Ответ" }));
        Assert.That(host.Find<TextBlock>(text => text.Text == "Правильный ответ" && text.FontSize == 22), Is.Not.Null);

        await host.User.PressAsync(Key.Right);
        Assert.That(player.IsFinished, Is.True);
        Assert.That(view.replayIcon.IsVisible, Is.True);
        Assert.That(view.nextButton.IsEnabled, Is.False);

        await host.User.PressAsync(Key.R);
        Assert.That(player.StepIndex, Is.Zero);
        Assert.That(player.IsPlaying, Is.True);

        await host.User.PressAsync(Key.Escape);
        Assert.That(host.Document.Dialog, Is.Null);
    }

    [AvaloniaTest]
    public async Task Buttons_ControlThePlayback()
    {
        using var host = await DialogHost.StartWithDemoAsync();
        var view = await host.OpenPreviewAsync(14, isPlaying: true);
        var player = view.Player!;

        await host.User.ClickAsync(view.playButton);
        Assert.That(player.IsPlaying, Is.False);

        await host.User.ClickAsync(view.nextButton);
        Assert.That(player.StepIndex, Is.EqualTo(1));
        Assert.That(view.IsFocused, Is.True, "Buttons do not take the focus");

        await host.User.ClickAsync(view.previousButton);
        Assert.That(player.StepIndex, Is.Zero);
        Assert.That(view.previousButton.IsEnabled, Is.False);

        // A click on the track selects a step
        await host.User.ClickAsync(host.User.GetPoint(view.track, view.track.GetSegment(3).Center.X / view.track.Bounds.Width));
        Assert.That(player.StepIndex, Is.EqualTo(3));
        Assert.That(ToolTip.GetTip(view.track)?.ToString(), Does.StartWith("Правильный ответ"));
        Assert.That(view.answerButton.IsEnabled, Is.False);

        await host.User.ClickAsync(view.startButton);
        Assert.That(player.StepIndex, Is.Zero);

        await host.User.ClickAsync(view.answerButton);
        Assert.That(player.Step!.Kind, Is.EqualTo(PlayStepKind.Answer));
    }

    [AvaloniaTest]
    public async Task Playback_GoesOn_ByTimer_AndStopsInHiddenTab()
    {
        using var host = await DialogHost.StartWithDemoAsync();
        var view = await host.OpenPreviewAsync(13, isPlaying: true);
        var player = view.Player!;

        // The text is short: the first step takes one second
        await host.App.WaitAsync(() => player.StepIndex == 1);
        Assert.That(player.Step!.Kind, Is.EqualTo(PlayStepKind.Answering));

        host.App.Main.New.Execute(null);
        await host.App.WaitAsync(() => !player.IsPlaying);
        Assert.That(view.IsEffectivelyVisible, Is.False);

        // The preview waits for the user in its tab
        host.App.Window.Activate(host.Document);
        await host.App.LayoutAsync();
        Assert.That(host.Document.Dialog, Is.Not.Null);
        Assert.That(player.IsPlaying, Is.False);
        Assert.That(player.IsFinished, Is.False);
    }

    [AvaloniaTest]
    public async Task Board_ShowsPictures_Options_AndMediaCards()
    {
        using var host = await DialogHost.StartWithDemoAsync();
        await host.OpenPreviewAsync(23);
        Assert.That(host.Find<MediaGrid>().Children, Has.Count.EqualTo(4));
        await host.App.WaitAsync(() => host.Find<MediaGrid>().Children.All(child => child is Panel { Children: [MediaImage { Source: not null }, ..] }));
        await host.User.PressAsync(Key.Escape);

        await host.OpenPreviewAsync(26);
        var options = host.Find<ItemsControl>(items => items.ItemsSource is IReadOnlyList<TableOption>);
        Assert.That(options.ItemsSource!.Cast<TableOption>().Select(option => $"{option.Label}: {option.Content.Value}"), Is.EqualTo(new[] { "A: Вариант 1", "B: Вариант 2", "C: Вариант 3", "D: Вариант 4" }));

        await host.User.PressAsync(Key.A);
        Assert.That(options.ItemsSource!.Cast<TableOption>().Single(option => option.IsRight).Label, Is.EqualTo("C"));
        await host.User.PressAsync(Key.Escape);

        await host.OpenPreviewAsync(17);
        Assert.That(host.Find<TextBlock>(text => text.Text == "Big_Buck_Bunny_1080_10s_1MB.mp4").IsEffectivelyVisible, Is.True, "The name in the package, not the temporary one");
        Assert.That(host.TryFind<Button>(button => Equals(button.Content, "Воспроизвести") && button.IsEffectivelyVisible), Is.Not.Null);
        await host.User.PressAsync(Key.Escape);

        await host.OpenPreviewAsync(28);
        await host.User.PressAsync(Key.A);
        Assert.That(host.Find<QuestionTable>().FindDescendant<MediaImage>()?.Path, Does.EndWith(".jpg"), "The point is marked on a copy of the picture");
    }

    [Test]
    public void BoardState_FollowsThePage()
    {
        var state = new QuestionTableState();
        state.Apply(PlayerMessages.Screen([("text", "Вопрос"), ("image", "1.png"), ("image", "2.png"), ("text", new string('а', 160))]));

        Assert.That(state.Groups.Select(group => group.Items.Count), Is.EqualTo(new[] { 1, 2, 1 }));
        Assert.That(state.Groups.Select(group => group.Weight), Is.EqualTo(new[] { 1.0, 5.0, 2.0 }));

        // The text of the answer is shown under its only picture
        state.Apply(PlayerMessages.RightAnswerStart("Лодка"));
        Assert.That(state.Groups, Is.Empty);
        state.Apply(PlayerMessages.Screen([("image", "3.png")]));
        Assert.That(state.Groups.Select(group => group.Items[0].Value), Is.EqualTo(new[] { "3.png", "Лодка" }));

        state.Apply(PlayerMessages.Clear);
        state.Apply(PlayerMessages.Screen([("image", "3.png")]));
        Assert.That(state.Groups, Has.Count.EqualTo(1), "The answer must not appear after the restart");

        state.Apply(PlayerMessages.Clear);
        state.Apply(PlayerMessages.Background("1.mp3"));
        Assert.That(state.IsSoundOnly, Is.True);

        Assert.That(Enumerable.Range(1, 9).Select(QuestionTableState.GetRowCount), Is.EqualTo(new[] { 1, 1, 1, 2, 2, 2, 2, 2, 2 }));
    }

    [AvaloniaTest]
    public void Text_IsFitted_WithoutBrokenWords()
    {
        var text = new FittedText { Text = "Вопрос" };
        Assert.That(text.GetFontSize(new Size(1000, 600)), Is.EqualTo(72));

        text.Text = "Достопримечательность";
        var size = text.GetFontSize(new Size(300, 600));
        Assert.That(size, Is.InRange(15, 40));

        text.Text = string.Join(' ', Enumerable.Repeat("слово", 200));
        Assert.That(text.GetFontSize(new Size(300, 200)), Is.LessThan(20));
    }

    [AvaloniaTest]
    public async Task Themes_AreReadable()
    {
        using var host = await DialogHost.StartWithDemoAsync();
        await host.OpenPreviewAsync(23);
        await host.ScreenshotAsync("play-pictures");
        await host.User.PressAsync(Key.Escape);

        try
        {
            AppSettings.Default.Theme = ThemeOption.Dark;
            await host.OpenPreviewAsync(26);
            await host.User.PressAsync(Key.A);
            await host.ScreenshotAsync("play-options-dark");
            await host.User.PressAsync(Key.Escape);

            AppSettings.Default.Theme = ThemeOption.DarkGray;
            await host.OpenPreviewAsync(3);
            await host.ScreenshotAsync("play-announcement-darkgray");
        }
        finally
        {
            AppSettings.Default.Theme = ThemeOption.Light;
        }
    }
}
