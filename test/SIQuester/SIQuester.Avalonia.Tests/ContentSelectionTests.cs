using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.Media;
using NUnit.Framework;
using SIQuester.Mac.Views.Editors;
using SIQuester.Model;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Content list: selection of several items and commands which act on it.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class ContentSelectionTests
{
    private static int[] GetSelection(ContentItemsView view) => [.. view.Selection.Items.Select(view.Items!.IndexOf)];

    private static async Task<(EditorHost host, ContentItemsView view)> StartAsync()
    {
        var host = await EditorHost.StartAsync(EditorHost.CreateFrames());
        return (host, await host.ShowAsync(new ContentItemsView(), host.Body));
    }

    [AvaloniaTest]
    public async Task Items_AreSelected_ByPointer()
    {
        var (host, view) = await StartAsync();
        using var _ = host;

        EditorHost.Click(view.ItemViews[1]);
        Assert.That(GetSelection(view), Is.EqualTo(new[] { 1 }));

        EditorHost.Click(view.ItemViews[3], RawInputModifiers.Shift);
        Assert.That(GetSelection(view), Is.EqualTo(new[] { 1, 2, 3 }));

        EditorHost.Click(view.ItemViews[2], RawInputModifiers.Control);
        Assert.That(GetSelection(view), Is.EqualTo(new[] { 1, 3 }));

        EditorHost.Click(view.ItemViews[5], RawInputModifiers.Control);
        await host.ScreenshotAsync("editors-selection");
        Assert.That(GetSelection(view), Is.EqualTo(new[] { 1, 3, 5 }));
        Assert.That(view.ItemViews.Select(item => item.IsSelected), Is.EqualTo(new[] { false, true, false, true, false, true }));

        EditorHost.Click(view.ItemViews[3]);
        Assert.That(GetSelection(view), Is.EqualTo(new[] { 3 }), "A click without dragging leaves a single item");
        Assert.That(host.Document.Changed, Is.False);
    }

    [AvaloniaTest]
    public async Task ChangedTheme_DoesNotReturnFrames_OfFormerSelection()
    {
        var (host, view) = await StartAsync();
        using var _ = host;
        EditorHost.Click(view.ItemViews[1]);
        EditorHost.Click(view.ItemViews[3]);

        foreach (var theme in new[] { ThemeOption.Dark, ThemeOption.Light })
        {
            AppSettings.Default.Theme = theme;
            await host.LayoutAsync();
            Assert.That(view.ItemViews.Select(item => ((ISolidColorBrush)item.BorderBrush!).Color.A > 0), Is.EqualTo(new[] { false, false, false, true, false, false }));
        }
    }

    [AvaloniaTest]
    public async Task Selection_IsReset_WhenAnotherListIsActivated()
    {
        var (host, view) = await StartAsync();
        using var _ = host;
        var other = await host.ShowAsync(new ContentItemsView(), EditorHost.GetBody(host.GetQuestion(1)), host.GetQuestion(1));

        EditorHost.Click(view.ItemViews[1]);
        EditorHost.Click(other.ItemViews[2]);
        await host.LayoutAsync();

        Assert.That(GetSelection(view), Is.Empty);
        Assert.That(GetSelection(other), Is.EqualTo(new[] { 2 }));
        Assert.That(host.Document.ActiveItem, Is.EqualTo(other.Items));
        Assert.That(host.Document.ActiveNode, Is.EqualTo(host.GetQuestion(1)));
    }

    [AvaloniaTest]
    public async Task Keyboard_MovesFocus_AndExtendsSelection()
    {
        using var host = await EditorHost.StartAsync(EditorHost.CreateFrames(), 640);
        var view = await host.ShowAsync(new ContentItemsView(), host.Body);

        EditorHost.Click(view.ItemViews[0]);
        host.Press(Key.Right);
        Assert.That(view.ItemViews[1].IsFocused, Is.True);

        host.Press(Key.Right, RawInputModifiers.Shift);
        host.Press(Key.Right, RawInputModifiers.Shift);
        Assert.That(GetSelection(view), Is.EqualTo(new[] { 1, 2, 3 }));

        host.Press(Key.Left, RawInputModifiers.Shift);
        Assert.That(GetSelection(view), Is.EqualTo(new[] { 1, 2 }));

        host.Press(Key.End);
        Assert.That(GetSelection(view), Is.EqualTo(new[] { 5 }));

        // There are three pictures in every row
        host.Press(Key.Up);
        Assert.That(GetSelection(view), Is.EqualTo(new[] { 2 }));

        host.Press(Key.Down, RawInputModifiers.Shift);
        Assert.That(GetSelection(view), Is.EqualTo(new[] { 2, 3, 4, 5 }));

        host.Press(Key.A, RawInputModifiers.Control);
        Assert.That(GetSelection(view), Has.Length.EqualTo(6));

        host.Press(Key.Escape);
        Assert.That(GetSelection(view), Is.EqualTo(new[] { 5 }));

        // There is nothing below, so the key is left to other controls
        host.Press(Key.Home);
        Assert.That(view.ItemViews[0].IsFocused, Is.True);
    }

    [AvaloniaTest]
    public async Task SelectedItems_AreRemoved_AndNotTheQuestion()
    {
        var (host, view) = await StartAsync();
        using var _ = host;
        var before = host.GetXml();

        EditorHost.Click(view.ItemViews[1]);
        EditorHost.Click(view.ItemViews[2], RawInputModifiers.Shift);
        host.Press(Key.Delete);
        await host.LayoutAsync();

        Assert.That(host.Document.QuestionCount, Is.EqualTo(2), "The key must not delete the active question");
        Assert.That(EditorHost.GetValues(host.Body), Is.EqualTo(new[] { "film01_1.jpg", "film01_4.jpg", "film01_5.jpg", "film01_6.jpg" }));
        Assert.That(host.Document.Images.Files.Any(file => file.Name == "film01_2.jpg"), Is.False, "Unused files are removed from the package");
        Assert.That(view.ItemViews[1].IsFocused, Is.True, "The next picture takes the focus");

        host.Undo();
        await host.LayoutAsync();
        Assert.That(host.GetXml(), Is.EqualTo(before), "One undo must return all the pictures");
        Assert.That(host.Document.Images.Files, Has.Count.EqualTo(12));
        Assert.That(view.ItemViews.All(item => !item.IsMissing), Is.True);

        // Backspace is the main deleting key of Mac keyboards
        EditorHost.Click(view.ItemViews[0]);
        host.Press(Key.Back);
        Assert.That(host.Body, Has.Count.EqualTo(5));
    }

    [AvaloniaTest]
    public async Task AllItems_AreRemoved_AndTextStays()
    {
        var (host, view) = await StartAsync();
        using var _ = host;

        EditorHost.Click(view.ItemViews[0]);
        host.Press(Key.A, RawInputModifiers.Control);
        host.Press(Key.Delete);
        await host.LayoutAsync();

        Assert.That(EditorHost.GetValues(host.Body), Is.EqualTo(new[] { "" }));
        Assert.That(view.ItemViews[0].TextBox!.IsFocused, Is.True, "A text can be typed at once");

        host.Undo();
        Assert.That(host.Body, Has.Count.EqualTo(6));
    }

    [AvaloniaTest]
    public async Task Order_IsChanged_FromKeyboard()
    {
        var (host, view) = await StartAsync();
        using var _ = host;
        var before = host.GetXml();

        EditorHost.Click(view.ItemViews[0]);
        EditorHost.Click(view.ItemViews[1], RawInputModifiers.Shift);
        var focused = view.ItemViews[1];

        host.Press(Key.Right, RawInputModifiers.Alt);
        await host.LayoutAsync();
        Assert.That(EditorHost.GetValues(host.Body), Is.EqualTo(new[] { "film01_3.jpg", "film01_1.jpg", "film01_2.jpg", "film01_4.jpg", "film01_5.jpg", "film01_6.jpg" }));
        Assert.That(GetSelection(view), Is.EqualTo(new[] { 1, 2 }));
        Assert.That(view.ItemViews[2], Is.SameAs(focused), "The editor is moved, not created again");
        Assert.That(focused.IsFocused, Is.True);
        Assert.That(host.Body.CurrentPosition, Is.EqualTo(2));

        host.Press(Key.Left, RawInputModifiers.Alt);
        host.Press(Key.Left, RawInputModifiers.Alt);
        Assert.That(EditorHost.GetValues(host.Body)[0], Is.EqualTo("film01_1.jpg"));

        host.Undo();
        host.Undo();
        Assert.That(host.GetXml(), Is.EqualTo(before));
    }

    [AvaloniaTest]
    public async Task Duration_IsApplied_ToSelection()
    {
        var (host, view) = await StartAsync();
        using var _ = host;

        EditorHost.Click(view.ItemViews[0]);
        EditorHost.Click(view.ItemViews[2], RawInputModifiers.Shift);
        host.Press(Key.D3);
        await host.LayoutAsync();
        host.Press(Key.Enter);
        await host.LayoutAsync();

        Assert.That(host.Body.Select(item => (int)item.Model.Duration.TotalSeconds), Is.EqualTo(new[] { 3, 3, 3, 5, 5, 5 }));
        Assert.That(view.Summary!.Duration.Value, Is.Null, "Durations are different");

        // The same duration for all pictures of the question
        EditorHost.Click(view.Summary.Duration);
        await host.LayoutAsync();
        host.Type("8");
        host.Press(Key.Enter);
        await host.LayoutAsync();
        Assert.That(host.Body.Select(item => (int)item.Model.Duration.TotalSeconds), Is.All.EqualTo(8));
        Assert.That(view.Summary.Text, Is.EqualTo("6 изображений, всего 48 с"));

        host.Undo();
        host.Undo();
        Assert.That(host.Body.Select(item => (int)item.Model.Duration.TotalSeconds), Is.All.EqualTo(5));
    }

    [AvaloniaTest]
    public async Task Items_AreCopied_ThroughClipboard()
    {
        var (host, view) = await StartAsync();
        using var _ = host;
        var second = EditorHost.GetBody(host.GetQuestion(1));
        var other = await host.ShowAsync(new ContentItemsView(), second, host.GetQuestion(1));

        EditorHost.Click(view.ItemViews[4]);
        EditorHost.Click(view.ItemViews[5], RawInputModifiers.Shift);
        host.Press(Key.X, RawInputModifiers.Control);
        await host.LayoutAsync();
        Assert.That(host.Body, Has.Count.EqualTo(4));
        Assert.That(host.Document.Images.Files, Has.Count.EqualTo(10));

        EditorHost.Click(other.ItemViews[0]);
        host.App.Window.Paste();
        await host.WaitAsync(() => other.ItemViews.Count == 8);
        await host.LayoutAsync();

        Assert.That(EditorHost.GetValues(second), Is.EqualTo(new[] { "film02_1.jpg", "film01_5.jpg", "film01_6.jpg", "film02_2.jpg", "film02_3.jpg", "film02_4.jpg", "film02_5.jpg", "film02_6.jpg" }));
        Assert.That(second[1].Model.Duration, Is.EqualTo(TimeSpan.FromSeconds(5)));
        Assert.That(host.Document.Images.Files, Has.Count.EqualTo(12), "Files return to the package together with the items");
        Assert.That(GetSelection(other), Is.EqualTo(new[] { 1, 2 }), "Pasted items are selected");
        Assert.That(host.Document.QuestionCount, Is.EqualTo(2));

        host.Undo();
        Assert.That(second, Has.Count.EqualTo(6));
        host.Undo();
        Assert.That(host.Body, Has.Count.EqualTo(6));
        Assert.That(host.Document.Images.Files, Has.Count.EqualTo(12));
    }

    [AvaloniaTest]
    public async Task Items_AreDuplicated()
    {
        var (host, view) = await StartAsync();
        using var _ = host;

        EditorHost.Click(view.ItemViews[5]);
        host.Press(Key.D, RawInputModifiers.Control);
        await host.LayoutAsync();

        Assert.That(EditorHost.GetValues(host.Body)[5..], Is.EqualTo(new[] { "film01_6.jpg", "film01_6.jpg" }));
        Assert.That(GetSelection(view), Is.EqualTo(new[] { 6 }));
        Assert.That(host.Document.Images.Files, Has.Count.EqualTo(12), "The copy uses the same file");

        host.Undo();
        Assert.That(host.Body, Has.Count.EqualTo(6));
    }
}
