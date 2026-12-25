using Avalonia.Headless.NUnit;
using Avalonia.Input;
using NUnit.Framework;
using SIQuester.Mac.Views.Editors;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Window which shows pictures of a question in a big size.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class PictureWindowTests
{
    private static async Task<PictureWindow> OpenAsync(EditorHost host, Action open)
    {
        open();
        await host.WaitAsync(() => host.HasWindow<PictureWindow>());
        var window = host.GetWindow<PictureWindow>();
        await host.WaitAsync(() => window.Image.Source != null || window.Message != null);
        return window;
    }

    [AvaloniaTest]
    public async Task Pictures_AreTurnedOver()
    {
        using var host = await EditorHost.StartAsync(EditorHost.CreateFrames());
        var view = await host.ShowAsync(new ContentItemsView(), host.Body);

        var window = await OpenAsync(host, () => EditorHost.DoubleClick(view.ItemViews[1]));
        Assert.That(window.Caption, Is.EqualTo("2 / 6   film01_2.jpg"));
        Assert.That(window.Title, Is.EqualTo("film01_2.jpg"));
        await host.ScreenshotAsync("editors-picture", window);

        host.Press(Key.Right, window: window);
        host.Press(Key.Down, window: window);
        Assert.That(window.Current, Is.EqualTo(host.Body[3]));
        host.Press(Key.Left, window: window);
        Assert.That(window.Current, Is.EqualTo(host.Body[2]));
        host.Press(Key.End, window: window);
        host.Press(Key.Right, window: window);
        Assert.That(window.Current, Is.EqualTo(host.Body[5]));
        host.Press(Key.Home, window: window);
        host.Press(Key.Left, window: window);
        Assert.That(window.Current, Is.EqualTo(host.Body[0]));

        // The right part of the picture shows the next one, the left part shows the previous one
        EditorHost.Click(window, 900, 300);
        EditorHost.Click(window, 900, 300);
        EditorHost.Click(window, 100, 300);
        Assert.That(window.Current, Is.EqualTo(host.Body[1]));
        await host.WaitAsync(() => window.Image.Source != null);

        // The list continues from the last shown picture
        host.Press(Key.Right, window: window);
        host.Press(Key.Space, window: window);
        await host.LayoutAsync();
        Assert.That(host.HasWindow<PictureWindow>(), Is.False);
        Assert.That(view.Selection.Items, Is.EqualTo(new[] { host.Body[2] }));
        Assert.That(view.ItemViews[2].IsFocused, Is.True);
        Assert.That(host.Document.Changed, Is.False);
    }

    [TestCase(Key.Escape, RawInputModifiers.None)]
    [TestCase(Key.Enter, RawInputModifiers.None)]
    [TestCase(Key.W, RawInputModifiers.Control)]
    [AvaloniaTest]
    public async Task Window_IsClosed_FromKeyboard(Key key, RawInputModifiers modifiers)
    {
        using var host = await EditorHost.StartAsync(EditorHost.CreateFrames());
        var view = await host.ShowAsync(new ContentItemsView(), host.Body);
        EditorHost.Click(view.ItemViews[0]);

        var window = await OpenAsync(host, () => host.Press(Key.Space));
        host.Press(key, modifiers, window);
        Assert.That(host.HasWindow<PictureWindow>(), Is.False);
    }

    [AvaloniaTest]
    public async Task CollapsedAndMissingPictures_AreShown()
    {
        using var host = await EditorHost.StartAsync(EditorHost.CreateFrames());
        host.Document.CollapseAllMedia.Execute(null);
        host.Body[1].Model.Value = "lost.jpg";
        var view = await host.ShowAsync(new ContentItemsView(), host.Body);

        // Files of collapsed pictures are not unpacked until they are necessary
        var window = await OpenAsync(host, () => view.Preview(host.Body[0]));
        Assert.That(window.Message, Is.Null);

        host.Press(Key.Right, window: window);
        await host.WaitAsync(() => window.Message != null);
        Assert.That(window.Message, Is.EqualTo("Не удалось открыть изображение"));
        Assert.That(window.Image.Source, Is.Null);
        await host.ScreenshotAsync("editors-picture-missing", window);

        host.Press(Key.Right, window: window);
        await host.WaitAsync(() => window.Image.Source != null);
        Assert.That(window.Message, Is.Null);
    }
}
