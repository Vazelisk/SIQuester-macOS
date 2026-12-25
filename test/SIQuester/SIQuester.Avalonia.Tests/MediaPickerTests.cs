using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using NUnit.Framework;
using SIPackages.Core;
using SIQuester.Mac.Controls;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Views.Editors;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Menus which add media and the window with files of the package.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class MediaPickerTests
{
    private static MenuFlyout CreateMenu(EditorHost host, SIQuester.ViewModel.Contracts.IContentCollection target)
    {
        var menu = new MenuFlyout();
        MediaPicker.FillMenu(menu, target, ContentTypes.Image, host.Document);
        return menu;
    }

    /// <summary>
    /// Opens the window by the menu command.
    /// </summary>
    private static async Task<MediaPickerWindow> OpenAsync(EditorHost host, SIQuester.ViewModel.Contracts.IContentCollection? target = null)
    {
        var menu = CreateMenu(host, target ?? host.Body);
        host.ClickMenu(menu, EditorHost.GetHeaders(menu)[^1]);
        await host.WaitAsync(() => host.HasWindow<MediaPickerWindow>());
        await host.LayoutAsync();
        return host.GetWindow<MediaPickerWindow>();
    }

    private static string[] GetNames(MediaPickerWindow window) => [.. window.List.Items.OfType<MediaPickerItem>().Select(item => item.File.Name)];

    private static string[] GetSelection(MediaPickerWindow window) => [.. window.List.SelectedItems!.OfType<MediaPickerItem>().Select(item => item.File.Name).Order()];

    private static ListBoxItem GetRow(MediaPickerWindow window, int index) =>
        (ListBoxItem)(window.List.ContainerFromIndex(index) ?? throw new InvalidOperationException("The row is not shown"));

    [AvaloniaTest]
    public async Task Menu_DependsOn_NumberOfFiles_AndQualityControl()
    {
        using (var host = await EditorHost.StartAsync(EditorHost.CreateFrames(1, 4)))
        {
            Assert.That(
                EditorHost.GetHeaders(CreateMenu(host, host.Body)),
                Is.EqualTo(new[] { "(файл…)", "(ссылка…)", "film01__1.jpg", "film01__2.jpg", "film01__3.jpg", "film01__4.jpg" }),
                "Underscores are doubled: a single one marks an access key");

            host.Document.Package.HasQualityControl = true;
            Assert.That(EditorHost.GetHeaders(CreateMenu(host, host.Body)), Does.Not.Contain("(ссылка…)"));
        }

        using (var host = await EditorHost.StartAsync(EditorHost.CreateFrames()))
        {
            Assert.That(EditorHost.GetHeaders(CreateMenu(host, host.Body)), Is.EqualTo(new[] { "(файл…)", "(ссылка…)", "Файлы пакета (12)…" }));
        }
    }

    [AvaloniaTest]
    public async Task Files_AreAdded_FromMenu_AfterCurrentItem()
    {
        using var host = await EditorHost.StartAsync(EditorHost.CreateFrames(1, 4));
        var view = await host.ShowAsync(new ContentItemsView(), host.Body);
        EditorHost.Click(view.ItemViews[1]);

        host.ClickMenu(CreateMenu(host, host.Body), "film01__4.jpg");
        await host.LayoutAsync();
        Assert.That(EditorHost.GetValues(host.Body), Is.EqualTo(new[] { "film01_1.jpg", "film01_2.jpg", "film01_4.jpg", "film01_3.jpg", "film01_4.jpg" }));
        Assert.That(host.Body[2].Model.Duration, Is.EqualTo(TimeSpan.FromSeconds(5)));

        // Files selected on disk are sorted by name and added by a single step
        host.Dialogs.OpenedFiles = EditorHost.CreatePictures("кадр 10.jpg", "кадр 9.jpg");
        host.ClickMenu(CreateMenu(host, host.Body), "(файл…)");
        await host.LayoutAsync();
        Assert.That(host.Dialogs.IsMultiselect, Is.True);
        Assert.That(EditorHost.GetValues(host.Body)[2..5], Is.EqualTo(new[] { "film01_4.jpg", "кадр 9.jpg", "кадр 10.jpg" }));

        host.Dialogs.Text = "https://example.com/1.jpg";
        host.ClickMenu(CreateMenu(host, host.Body), "(ссылка…)");
        Assert.That(EditorHost.GetValues(host.Body)[5], Is.EqualTo("https://example.com/1.jpg"));

        host.Undo();
        host.Undo();
        host.Undo();
        Assert.That(host.Body, Has.Count.EqualTo(4));
        Assert.That(host.Document.OperationsManager.Undo.CanExecute(null), Is.False);

        // Nothing is changed when dialogs are cancelled
        host.Dialogs.OpenedFiles = null;
        host.Dialogs.Text = null;
        host.ClickMenu(CreateMenu(host, host.Body), "(файл…)");
        host.ClickMenu(CreateMenu(host, host.Body), "(ссылка…)");
        Assert.That(host.Document.OperationsManager.Undo.CanExecute(null), Is.False);
    }

    [AvaloniaTest]
    public async Task Window_AddsSelectedFiles_InNaturalOrder_AsSingleStep()
    {
        using var host = await EditorHost.StartAsync(EditorHost.CreateFrames(1, 12));
        var view = await host.ShowAsync(new ContentItemsView(), host.Body);
        host.Document.Images.AddFile(EditorHost.CreatePictures("постер.jpg")[0]);
        var before = host.GetXml();
        EditorHost.Click(view.ItemViews[0]);

        var window = await OpenAsync(host);
        Assert.That(window.Title, Does.StartWith("Изображения"));
        Assert.That(GetNames(window), Is.EqualTo(Enumerable.Range(1, 12).Select(i => $"film01_{i}.jpg").Append("постер.jpg")));
        Assert.That(window.Counter, Is.EqualTo("Файлов: 13"));
        Assert.That(window.AddButton.IsEnabled, Is.False);

        // The last file is selected first, but frames go in the order of names
        await host.WaitAsync(() => window.FindDescendant<MediaImage>()?.Source != null);
        EditorHost.Click(GetRow(window, 4));
        EditorHost.Click(GetRow(window, 1), RawInputModifiers.Control);
        EditorHost.Click(GetRow(window, 2), RawInputModifiers.Control);
        Assert.That(window.Counter, Is.EqualTo("Выбрано: 3 из 13"));
        await host.ScreenshotThemesAsync("editors-picker", window);

        EditorHost.Click(window.AddButton);
        await host.WaitAsync(() => !host.HasWindow<MediaPickerWindow>());
        await host.LayoutAsync();
        Assert.That(EditorHost.GetValues(host.Body)[..5], Is.EqualTo(new[] { "film01_1.jpg", "film01_2.jpg", "film01_3.jpg", "film01_5.jpg", "film01_2.jpg" }));
        Assert.That(view.Selection.Items, Has.Count.EqualTo(3));

        host.Undo();
        Assert.That(host.GetXml(), Is.EqualTo(before));
    }

    [AvaloniaTest]
    public async Task Window_IsUsed_FromKeyboard()
    {
        using var host = await EditorHost.StartAsync(EditorHost.CreateFrames(2, 12));
        host.Document.Images.AddFile(EditorHost.CreatePictures("постер.jpg")[0]);

        // The filter has the focus at once, Enter adds the first match
        var window = await OpenAsync(host);
        Assert.That(window.FilterBox.IsFocused, Is.True);
        host.Type("02_1", window);
        Assert.That(GetNames(window), Is.EqualTo(new[] { "film02_1.jpg", "film02_10.jpg", "film02_11.jpg", "film02_12.jpg" }));
        host.Press(Key.Enter, window: window);
        await host.WaitAsync(() => !host.HasWindow<MediaPickerWindow>());
        Assert.That(host.Body[^1].Model.Value, Is.EqualTo("film02_1.jpg"));

        // The list is reached by the arrow key, Shift extends the selection
        window = await OpenAsync(host);
        host.Type("FILM02", window);
        host.Press(Key.Down, window: window);
        await host.LayoutAsync();
        host.Press(Key.Down, window: window);
        host.Press(Key.Down, RawInputModifiers.Shift, window);
        Assert.That(GetSelection(window), Is.EqualTo(new[] { "film02_2.jpg", "film02_3.jpg" }));
        host.Press(Key.Enter, window: window);
        await host.WaitAsync(() => !host.HasWindow<MediaPickerWindow>());
        Assert.That(EditorHost.GetValues(host.Body)[^2..], Is.EqualTo(new[] { "film02_2.jpg", "film02_3.jpg" }));

        // Only files which are not used yet
        window = await OpenAsync(host);
        EditorHost.Click(window.UnusedOnly);
        Assert.That(GetNames(window), Is.EqualTo(new[] { "постер.jpg" }));
        window.FilterBox.Focus();
        host.Type("нет такого", window);
        Assert.That(GetNames(window), Is.Empty);
        Assert.That(window.AddButton.IsEnabled, Is.False);
        await host.ScreenshotAsync("editors-picker-empty", window);
        host.Press(Key.Enter, window: window);
        Assert.That(host.HasWindow<MediaPickerWindow>(), Is.True);

        // Closing adds nothing
        var before = host.GetXml();
        host.Press(Key.Escape, window: window);
        await host.WaitAsync(() => !host.HasWindow<MediaPickerWindow>());
        window = await OpenAsync(host);
        EditorHost.Click(GetRow(window, 0));
        host.Press(Key.W, RawInputModifiers.Control, window);
        await host.WaitAsync(() => !host.HasWindow<MediaPickerWindow>());
        window = await OpenAsync(host);
        EditorHost.Click(GetRow(window, 0));
        EditorHost.Click(window.CancelButton);
        await host.WaitAsync(() => !host.HasWindow<MediaPickerWindow>());
        Assert.That(host.GetXml(), Is.EqualTo(before));

        // A double click adds a single file
        window = await OpenAsync(host);
        EditorHost.DoubleClick(GetRow(window, 1));
        await host.WaitAsync(() => !host.HasWindow<MediaPickerWindow>());
        Assert.That(host.Body[^1].Model.Value, Is.EqualTo("film01_2.jpg"));
    }

    [AvaloniaTest]
    public async Task Window_IsVirtualized()
    {
        using var host = await EditorHost.StartAsync(EditorHost.CreateFrames(100, 6, 64));
        var window = await OpenAsync(host);

        Assert.That(window.List.ItemCount, Is.EqualTo(600));
        Assert.That(window.List.GetRealizedContainers().Count(), Is.LessThan(30), "Rows are created only for visible files");
        host.Press(Key.Escape, window: window);
    }

    [AvaloniaTest]
    public async Task AnswerOption_TakesSingleFile()
    {
        using var host = await EditorHost.StartAsync(EditorHost.CreateFrames());
        host.Question.SetAnswerType.Execute(StepParameterValues.SetAnswerTypeType_Select);
        var option = host.Question.AnswerOptions!.GroupValue![1].Value.ContentValue!;

        var window = await OpenAsync(host, option);
        EditorHost.Click(GetRow(window, 2));
        EditorHost.Click(GetRow(window, 3), RawInputModifiers.Control);
        Assert.That(GetSelection(window), Is.EqualTo(new[] { "film01_4.jpg" }));

        host.Press(Key.Enter, window: window);
        await host.WaitAsync(() => !host.HasWindow<MediaPickerWindow>());
        Assert.That(EditorHost.GetValues(option), Is.EqualTo(new[] { "film01_4.jpg" }));
        Assert.That(option[0].Model.Type, Is.EqualTo(ContentTypes.Image));

        host.Undo();
        Assert.That(EditorHost.GetValues(option), Is.EqualTo(new[] { "" }));
    }

    [AvaloniaTest]
    public async Task RightAnswer_GetsFiles_AsComplexAnswer()
    {
        using var host = await EditorHost.StartAsync(EditorHost.CreateFrames());
        var before = host.GetXml();

        var window = await OpenAsync(host, host.Question.Right);
        EditorHost.Click(GetRow(window, 0));
        EditorHost.Click(GetRow(window, 1), RawInputModifiers.Shift);
        EditorHost.Click(window.AddButton);
        await host.WaitAsync(() => !host.HasWindow<MediaPickerWindow>());

        var answer = EditorHost.GetParameter(host.Question, QuestionParameterNames.Answer)?.ContentValue;
        Assert.That(EditorHost.GetValues(answer!), Is.EqualTo(new[] { "film01_1.jpg", "film01_2.jpg" }));
        Assert.That(host.Question.Right, Has.Count.EqualTo(2), "The text answer is kept");

        host.Undo();
        Assert.That(host.GetXml(), Is.EqualTo(before));
        Assert.That(host.Document.OperationsManager.Undo.CanExecute(null), Is.False);
    }
}
