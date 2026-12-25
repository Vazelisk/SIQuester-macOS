using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using NUnit.Framework;
using SIPackages.Core;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views.Editors;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Content list: showing and editing of items.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class ContentItemsTests
{
    [AvaloniaTest]
    public async Task Frames_AreShown_AsTimeline()
    {
        using var host = await EditorHost.StartAsync(EditorHost.CreateFrames());
        var view = await host.ShowAsync(new ContentItemsView(), host.Body);

        await host.WaitAsync(() => view.ItemViews.All(item => item.Image?.Source != null));
        await host.ScreenshotThemesAsync("editors-frames");

        Assert.That(view.ItemViews, Has.Count.EqualTo(6));
        Assert.That(view.ItemViews.Select(item => item.Duration?.Value), Is.All.EqualTo(TimeSpan.FromSeconds(5)));
        Assert.That(view.Summary?.Text, Is.EqualTo("6 изображений, всего 30 с"));
        Assert.That(host.Document.Changed, Is.False);
    }

    [AvaloniaTest]
    public async Task DemoPackage_AllContentTypes_AreShown()
    {
        using var host = await EditorHost.StartAsync(TestEnvironment.CopyPackage(TestEnvironment.DemoPackage), 1100, 1500);

        foreach (var question in host.Document.Package.Rounds[0].Themes[1].Questions.Take(8))
        {
            await host.ShowAsync(new ContentItemsView(), EditorHost.GetBody(question), question);
        }

        await host.LayoutAsync(500);
        await host.ScreenshotThemesAsync("editors-content-types");

        host.Clear();

        foreach (var question in host.Document.Package.Rounds[0].Themes.Skip(1).SelectMany(theme => theme.Questions).Skip(8))
        {
            await host.ShowAsync(new ContentItemsView(), EditorHost.GetBody(question), question);
        }

        await host.LayoutAsync(500);
        await host.ScreenshotAsync("editors-content-types-2");
        Assert.That(host.Document.Changed, Is.False);
        Assert.That(host.App.Messages, Is.Empty);
    }

    [AvaloniaTest]
    public async Task Duration_IsEdited_ByKeyboard_AsSingleStep()
    {
        using var host = await EditorHost.StartAsync(EditorHost.CreateFrames());
        var body = host.Body;
        var view = await host.ShowAsync(new ContentItemsView(), body);
        var before = host.GetXml();

        EditorHost.Click(view.ItemViews[1].Image!);
        await host.LayoutAsync();
        Assert.That(body.CurrentItem, Is.EqualTo(body[1]));
        Assert.That(host.Document.ActiveItem, Is.EqualTo(body), "Commands of the toolbar act on the active list");
        Assert.That(host.Document.ActiveNode, Is.EqualTo(host.Question));

        // A digit opens the field, so no other keys are needed
        host.Press(Key.D7);
        await host.LayoutAsync();
        host.Type(",5");
        await host.ScreenshotAsync("editors-duration");
        Assert.That(body[1].Model.Duration, Is.EqualTo(TimeSpan.FromSeconds(5)), "The value is written when it is entered");

        host.Press(Key.Enter);
        await host.LayoutAsync();
        Assert.That(body.Select(item => item.Model.Duration.TotalSeconds), Is.EqualTo(new[] { 5, 7.5, 5, 5, 5, 5 }));
        Assert.That(view.Summary!.Text, Is.EqualTo("6 изображений, всего 32,5 с"));
        Assert.That(view.ItemViews[1].IsFocused, Is.True, "The focus returns to the picture");

        host.Undo();
        Assert.That(host.GetXml(), Is.EqualTo(before));
        Assert.That(view.ItemViews[1].Duration!.Value, Is.EqualTo(TimeSpan.FromSeconds(5)));
    }

    [AvaloniaTest]
    public async Task Text_IsWritten_WhenFieldLosesFocus()
    {
        using var host = await EditorHost.StartAsync(TestPackages.CreateSimple());
        var view = await host.ShowAsync(new ContentItemsView(), host.Body);
        var other = await host.ShowAsync(new Avalonia.Controls.Button { Content = "x" }, new object());
        var box = view.ItemViews[0].TextBox!;

        EditorHost.Click(box);
        box.SelectAll();
        host.Type("Назовите фильм");
        Assert.That(host.Body[0].Model.Value, Is.EqualTo("Вопрос 1-1-1"), "Typing must not create an undo step for every letter");

        other.Focus();
        Assert.That(host.Body[0].Model.Value, Is.EqualTo("Назовите фильм"));

        host.Undo();
        Assert.That(box.Text, Is.EqualTo("Вопрос 1-1-1"));

        // Visiting of the field changes nothing
        box.Focus();
        other.Focus();
        Assert.That(host.Document.OperationsManager.Undo.CanExecute(null), Is.False);

        // Saving does not move the focus, but the text must be saved
        box.Focus();
        box.SelectAll();
        host.Type("Новый текст");
        host.App.Window.FlushEditing();
        var document = await host.SaveAndReloadAsync();
        Assert.That(document.Package.Rounds[0].Themes[0].Questions[0].GetText(), Is.EqualTo("Новый текст"));
    }

    [AvaloniaTest]
    public async Task Text_IsNotLost_WhenViewDisappears()
    {
        using var host = await EditorHost.StartAsync(TestPackages.CreateSimple());
        var view = await host.ShowAsync(new ContentItemsView(), host.Body);

        // The view is reused for another question while a text is being typed
        view.ItemViews[0].TextBox!.Focus();
        view.ItemViews[0].TextBox!.SelectAll();
        host.Type("Первый");
        view.DataContext = EditorHost.GetBody(host.GetQuestion(1));
        await host.LayoutAsync();
        Assert.That(host.Body[0].Model.Value, Is.EqualTo("Первый"));
        Assert.That(view.ItemViews[0].TextBox!.Text, Is.EqualTo("Вопрос 1-1-2"));

        view.ItemViews[0].TextBox!.Focus();
        view.ItemViews[0].TextBox!.SelectAll();
        host.Type("Второй");
        host.Remove(view);
        await host.LayoutAsync();
        Assert.That(EditorHost.GetValues(EditorHost.GetBody(host.GetQuestion(1))), Is.EqualTo(new[] { "Второй" }));
    }

    [AvaloniaTest]
    public async Task NewItems_TakeFocus()
    {
        using var host = await EditorHost.StartAsync(TestPackages.CreateSimple());
        var view = await host.ShowAsync(new ContentItemsView(), host.Body);
        EditorHost.Click(view.ItemViews[0].TextBox!);

        host.Body.AddText.Execute(null);
        await host.LayoutAsync();
        Assert.That(view.ItemViews, Has.Count.EqualTo(2));
        Assert.That(view.ItemViews[1].TextBox!.IsFocused, Is.True);
        host.Type("Второй текст");

        // The blank or current item is not replaced because it is not empty
        host.App.Window.FlushEditing();
        host.Body.AddVoice.Execute(null);
        await host.LayoutAsync();
        host.Type("Скажет ведущий");
        host.App.Window.FlushEditing();

        Assert.That(EditorHost.GetValues(host.Body), Is.EqualTo(new[] { "Вопрос 1-1-1", "Второй текст", "Скажет ведущий" }));
        Assert.That(host.Body[2].Model.Placement, Is.EqualTo(ContentPlacements.Replic));

        // The command of the toolbar creates a duration and starts its editing
        host.Body.SetTime.Execute(null);
        await host.LayoutAsync();
        Assert.That(view.ItemViews[2].Duration!.IsEditing, Is.True);
        host.Type("12");
        host.Press(Key.Enter);
        Assert.That(host.Body[2].Model.Duration, Is.EqualTo(TimeSpan.FromSeconds(12)));
        await host.ScreenshotAsync("editors-texts");
    }

    [AvaloniaTest]
    public async Task EmptyText_IsRemoved_ByBackspace()
    {
        using var host = await EditorHost.StartAsync(TestPackages.CreateSimple());
        var view = await host.ShowAsync(new ContentItemsView(), host.Body);

        host.Body.AddText.Execute(null);
        await host.LayoutAsync();
        host.Press(Key.Back);
        await host.LayoutAsync();

        Assert.That(host.Body, Has.Count.EqualTo(1));
        Assert.That(view.ItemViews[0].TextBox!.IsFocused, Is.True);
    }

    [AvaloniaTest]
    public async Task Placement_And_Joining_AreChanged_FromMenu()
    {
        using var host = await EditorHost.StartAsync(TestEnvironment.CopyPackage(TestEnvironment.DemoPackage));
        var question = host.Document.Package.Rounds[0].Themes[1].Questions[2];
        var body = EditorHost.GetBody(question);
        var view = await host.ShowAsync(new ContentItemsView(), body, question);

        view.Selection.Select(body[1]);
        host.ClickMenu(ContentMenus.CreateItemMenu(view, view.ItemViews[1]), "Поменять тип (на устный или обратно)");
        Assert.That(body[1].Model.Placement, Is.EqualTo(ContentPlacements.Screen));

        view.Selection.Select(body[0]);
        host.ClickMenu(ContentMenus.CreateItemMenu(view, view.ItemViews[0]), "Играть одновременно со следующим");
        await host.LayoutAsync();
        Assert.That(body[0].Model.WaitForFinish, Is.False);
        Assert.That(view.ItemsPanel.Frames!.Groups, Has.Count.EqualTo(1));
        Assert.That(view.ItemsPanel.Frames.Groups[0], Has.Length.EqualTo(2));

        host.ClickMenu(ContentMenus.CreateItemMenu(view, view.ItemViews[0]), "Отсоединить от следующего");
        await host.LayoutAsync();
        Assert.That(view.ItemsPanel.Frames, Is.Null);

        host.Undo();
        host.Undo();
        host.Undo();
        Assert.That(body[1].Model.Placement, Is.EqualTo(ContentPlacements.Replic));
        Assert.That(host.Document.OperationsManager.Undo.CanExecute(null), Is.False);
    }

    [AvaloniaTest]
    public async Task Media_IsCollapsed_AndExpanded()
    {
        using var host = await EditorHost.StartAsync(EditorHost.CreateFrames());
        var view = await host.ShowAsync(new ContentItemsView(), host.Body);

        host.Document.CollapseAllMedia.Execute(null);
        await host.LayoutAsync();
        await host.ScreenshotAsync("editors-collapsed");
        Assert.That(view.ItemViews.Select(item => item.Image), Is.All.Null);
        Assert.That(view.ItemViews[0].Duration!.Value, Is.EqualTo(TimeSpan.FromSeconds(5)), "Durations stay visible");

        view.Selection.Select(host.Body[2]);
        host.ClickMenu(ContentMenus.CreateItemMenu(view, view.ItemViews[2]), "Развернуть медиа");
        await host.LayoutAsync();
        Assert.That(view.ItemViews.Select(item => item.Image != null), Is.EqualTo(new[] { false, false, true, false, false, false }));
        Assert.That(host.Document.Changed, Is.False, "It is only a view state");
    }

    [AvaloniaTest]
    public async Task MissingFile_IsShown_AndReplaced()
    {
        using var host = await EditorHost.StartAsync(EditorHost.CreateFrames());
        host.Body[1].Model.Value = "lost.jpg";
        var view = await host.ShowAsync(new ContentItemsView(), host.Body);
        await host.ScreenshotAsync("editors-missing");

        Assert.That(view.ItemViews[1].IsMissing, Is.True);
        Assert.That(view.ItemViews[1].Warning, Does.Contain("lost.jpg"));
        Assert.That(host.App.Messages, Is.Empty, "A broken link must not show messages");

        var before = host.GetXml();
        host.Dialogs.OpenedFiles = EditorHost.CreatePictures("found.jpg");
        EditorHost.Click(view.ItemViews[1].FindDescendant<Button>()!);
        await host.LayoutAsync();

        Assert.That(host.Dialogs.IsMultiselect, Is.False);
        Assert.That(EditorHost.GetValues(host.Body)[..3], Is.EqualTo(new[] { "film01_1.jpg", "found.jpg", "film01_3.jpg" }));
        Assert.That(host.Body[1].Model.Duration, Is.EqualTo(TimeSpan.FromSeconds(5)), "Everything except of the file stays the same");
        Assert.That(view.ItemViews[1].IsMissing, Is.False);

        host.Undo();
        await host.LayoutAsync();
        Assert.That(host.GetXml(), Is.EqualTo(before));
        Assert.That(view.ItemViews[1].IsMissing, Is.True);

        // Collapsed media has the same button
        host.Body[1].IsExpanded = false;
        await host.LayoutAsync();
        EditorHost.Click(view.ItemViews[1].FindDescendant<Button>()!);
        await host.LayoutAsync();
        Assert.That(host.Body[1].Model.Value, Is.EqualTo("found.jpg"));
        host.Undo();
        host.Body[1].IsExpanded = true;
        await host.LayoutAsync();

        // The file can be also added to the package in the side panel
        host.Document.Images.AddFile(EditorHost.CreatePictures("lost.jpg")[0]);
        await host.LayoutAsync();
        Assert.That(view.ItemViews[1].IsMissing, Is.False);
    }

    [AvaloniaTest]
    public async Task RenamedFile_IsStillShown()
    {
        using var host = await EditorHost.StartAsync(EditorHost.CreateFrames());
        var view = await host.ShowAsync(new ContentItemsView(), host.Body);

        host.Document.Images.Files.First(file => file.Name == "film01_1.jpg").Model.Name = "начало.jpg";
        await host.LayoutAsync(200);

        Assert.That(host.Body[0].Model.Value, Is.EqualTo("начало.jpg"));
        Assert.That(view.ItemViews[0].IsMissing, Is.False);
        await host.WaitAsync(() => view.ItemViews[0].Image?.Source != null);
    }

    [AvaloniaTest]
    public async Task ExternalLink_And_UnknownItem_AreKept()
    {
        using var host = await EditorHost.StartAsync(TestPackages.CreateSimple());
        host.Dialogs.Text = "http://127.0.0.1:9/picture.jpg?size=1";
        host.Body.LinkUri.Execute(ContentTypes.Image);
        host.Body.Add(new ContentItemViewModel(new SIPackages.ContentItem { Type = "hologram", Value = "data", Placement = "air" }));
        var before = host.GetXml();

        var view = await host.ShowAsync(new ContentItemsView(), host.Body);
        await host.LayoutAsync(200);
        await host.ScreenshotAsync("editors-links");

        Assert.That(host.Body[1].Model.IsRef, Is.False);
        Assert.That(view.ItemViews[1].IsMissing, Is.False);
        Assert.That(view.ItemViews[1].Warning, Is.Null, "Parameters of the address are not an extension");
        Assert.That(view.ItemViews[2].Warning, Does.Contain("hologram"));
        Assert.That(host.GetXml(), Is.EqualTo(before));
    }

    [AvaloniaTest]
    public async Task FractionalDuration_SurvivesVisiting()
    {
        using var host = await EditorHost.StartAsync(EditorHost.CreateFrames());
        host.Body[0].Model.Duration = TimeSpan.FromSeconds(2.5);
        var view = await host.ShowAsync(new ContentItemsView(), host.Body);
        var before = host.GetXml();

        EditorHost.Click(view.ItemViews[0].Duration!);
        await host.LayoutAsync();
        Assert.That(view.ItemViews[0].Duration!.IsEditing, Is.True);
        EditorHost.Click(view.ItemViews[3].Image!);
        await host.LayoutAsync();

        Assert.That(view.ItemViews[0].Duration!.IsEditing, Is.False);
        Assert.That(host.GetXml(), Is.EqualTo(before));

        // Escape cancels typing
        host.Press(Key.Enter);
        await host.LayoutAsync();
        host.Type("99");
        host.Press(Key.Escape);
        Assert.That(host.GetXml(), Is.EqualTo(before));
        await host.LayoutAsync();
        Assert.That(view.ItemViews[3].IsFocused, Is.True);
    }
}
