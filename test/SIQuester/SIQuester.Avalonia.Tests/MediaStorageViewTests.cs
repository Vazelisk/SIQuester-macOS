using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Input.Raw;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using NUnit.Framework;
using SIPackages.Core;
using SIQuester.Mac.Controls;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views.Editors;
using SIQuester.Mac.Views.Sidebar;
using SIQuester.Model;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Tests;

/// <summary>
/// List of media files in the side panel.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class MediaStorageViewTests
{
    private const int ImagesTab = 2;
    private const int AudioTab = 3;

    private static async Task<MediaStorageView> OpenTabAsync(DocumentTestPage page, int index = ImagesTab)
    {
        page.Document.SideIndex = index;
        page.Document.IsSideOpened = true;
        await page.Host.LayoutAsync();
        return page.View.FindDescendant<MediaStorageView>()!;
    }

    private static string[] GetNames(MediaStorageView view) => [.. view.list.Items.OfType<MediaFileItem>().Select(item => item.Name)];

    private static MediaFileItem GetItem(MediaStorageView view, string name) => view.list.Items.OfType<MediaFileItem>().Single(item => item.Name == name);

    /// <summary>
    /// Scrolls to the file and returns its row.
    /// </summary>
    private static async Task<Control> ShowRowAsync(DocumentTestPage page, MediaStorageView view, string name)
    {
        var item = GetItem(view, name);
        view.list.ScrollIntoView(item);
        await page.Host.LayoutAsync();
        return view.list.ContainerFromItem(item)!;
    }

    /// <summary>
    /// Selects files from the first one to the last one.
    /// </summary>
    private static async Task SelectAsync(DocumentTestPage page, MediaStorageView view, string first, string last)
    {
        page.Click(await ShowRowAsync(page, view, first));
        page.Click(await ShowRowAsync(page, view, last), modifiers: RawInputModifiers.Shift);
    }

    /// <summary>
    /// Collects files whose content is being read. Reading of a package file unpacks it to the temporary folder.
    /// </summary>
    private static HashSet<object> TrackLoadedFiles(MediaStorageViewModel storage)
    {
        var files = new HashSet<object>();

        foreach (var file in storage.Files)
        {
            file.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(MediaItemViewModel.MediaSource))
                {
                    lock (files)
                    {
                        files.Add(file);
                    }
                }
            };
        }

        return files;
    }

    private static string AddFile(DocumentTestPage page, string name, int size = 100)
    {
        var path = Path.Combine(TestEnvironment.CreateFolder(), name);
        File.WriteAllBytes(path, [.. TestPackages.Picture, .. new byte[size]]);
        return page.Document.Images.AddFile(path).Name;
    }

    [AvaloniaTest]
    public async Task Files_AreShownWithSizeAndUsage()
    {
        using var page = await DocumentTestPage.OpenDemoAsync();
        AddFile(page, "лишняя.png");
        var view = await OpenTabAsync(page);

        Assert.That(GetNames(view), Has.Length.EqualTo(page.Document.Images.Files.Count));
        var logo = page.Document.Package.Model.LogoItem!.Value;
        Assert.That(GetItem(view, logo).UsageText, Is.EqualTo("Логотип пакета"));
        Assert.That((GetItem(view, "answer.png").UsageText, GetItem(view, "answer.png").SizeText), Is.EqualTo(("1, Контент вопросов, 1400", "9 КБ")));
        Assert.That((GetItem(view, "лишняя.png").IsUsed, GetItem(view, "лишняя.png").UsageText), Is.EqualTo((false, "Не используется")));
        Assert.That(view.storageSizeText.Text, Does.StartWith($"{page.Document.Images.Files.Count} файлов, 1,7 МБ"));
        Assert.That(view.packageSizeText.Text, Is.EqualTo("Всё медиа пакета: 2,8 МБ из 150 МБ"), "The limit of packages with quality control");

        // The usage follows the document
        var question = page.Document.Package.Rounds[0].Themes[0].Questions[0];
        await page.NavigateAsync(question);
        page.Click(await ShowRowAsync(page, view, "лишняя.png"), MouseButton.Right);
        await page.Host.LayoutAsync();
        await page.Host.ScreenshotAsync("media-menu");
        Assert.That((view.list.SelectedItem as MediaFileItem)?.Name, Is.EqualTo("лишняя.png"), "The menu is shown for the file under the pointer");

        var menu = ((MenuFlyout)view.list.ContextFlyout!).Items.OfType<MenuItem>().ToArray();
        Assert.That(DocumentTestPage.GetTitles(menu), Is.EqualTo(new[]
        {
            "Открыть", "Перейти к использованию", "Добавить в активный вопрос", "Сделать логотипом пакета", "Копировать", "Переименовать…", "Сжать", "Выгрузить медиа…", "Удалить"
        }));

        await page.ChooseAsync(menu, "Добавить в активный вопрос");
        await page.Host.WaitAsync(() => GetItem(view, "лишняя.png").IsUsed);
        Assert.That(GetItem(view, "лишняя.png").UsageText, Is.EqualTo("1, Вопросы разных типов, 100"));

        page.Undo();
        await page.Host.WaitAsync(() => !GetItem(view, "лишняя.png").IsUsed);
    }

    [AvaloniaTest]
    public async Task List_IsFilteredAndSorted()
    {
        using var page = await DocumentTestPage.OpenAsync(TestPackages.CreateSimple());
        AddFile(page, "film_10.png", 1000);
        AddFile(page, "film_2.png", 3000);
        AddFile(page, "кадр.png", 2000);
        var view = await OpenTabAsync(page);

        Assert.That(GetNames(view), Is.EqualTo(new[] { "film_2.png", "film_10.png", "кадр.png" }), "Numbers are compared as numbers");

        page.Click(view.directionButton);
        Assert.That(GetNames(view), Is.EqualTo(new[] { "кадр.png", "film_10.png", "film_2.png" }));

        view.sortBox.SelectedIndex = 1;
        await page.Host.LayoutAsync();
        Assert.That(GetNames(view), Is.EqualTo(new[] { "film_2.png", "кадр.png", "film_10.png" }));
        page.Click(view.directionButton);
        Assert.That(GetNames(view), Is.EqualTo(new[] { "film_10.png", "кадр.png", "film_2.png" }));
        view.filterBox.Focus();
        page.Type("FILM");
        await page.Host.LayoutAsync();
        Assert.That(GetNames(view), Is.EqualTo(new[] { "film_10.png", "film_2.png" }));
        Assert.That(view.storageSizeText.Text, Does.StartWith("3 файла (показано: 2)"));

        // The file selected by a command is shown even if it is filtered out
        page.Document.NavigateToStorageItem(page.Document.Images, page.Document.Images.Files.First(file => file.Name == "кадр.png"));
        await page.Host.LayoutAsync();
        Assert.That((view.list.SelectedItem as MediaFileItem)?.Name, Is.EqualTo("кадр.png"));
        Assert.That(view.filterBox.Text, Is.Empty);

        page.Document.Package.SelectLogo.Execute(page.Document.Images.Files[0]);
        page.Click(view.unusedButton);
        await page.Host.LayoutAsync();
        Assert.That(GetNames(view), Is.EqualTo(new[] { "кадр.png", "film_2.png" }));

        view.filterBox.Text = "нет такого";
        await page.Host.LayoutAsync();
        Assert.That((view.emptyText.IsVisible, view.emptyText.Text), Is.EqualTo((true, "Нет подходящих файлов")));
    }

    [AvaloniaTest]
    public async Task UsageButton_ShowsAllQuestionsOneByOne([Values(ViewMode.TreeFull, ViewMode.Flat)] ViewMode mode)
    {
        using var page = await DocumentTestPage.OpenDemoAsync();
        await page.ShowViewAsync(mode);
        var view = await OpenTabAsync(page, AudioTab);
        var item = view.list.Items.OfType<MediaFileItem>().Single();
        Assert.That(item.UsageText, Is.EqualTo("Используется в 4 местах"));

        var button = view.FindAll<Button>().Single(button => button.Classes.Contains("usage") && button.IsEffectivelyVisible);
        var questions = item.Places.Select(place => place.Node).ToArray();

        foreach (var place in item.Places.Append(item.Places[0]))
        {
            page.Click(button);
            await page.Host.WaitAsync(() => page.Document.ActiveNode == place.Node && place.Item!.Owner!.CurrentItem == place.Item);
            await page.Host.LayoutAsync(); // The view follows the active question and must not deselect the item
            Assert.That((page.Document.ActiveItem, place.Item!.Owner!.CurrentItem), Is.EqualTo(((object?)place.Item.Owner, place.Item)));
        }

        Assert.That(view.list.SelectedItem, Is.EqualTo(item), "A button selects its row");
    }

    [AvaloniaTest]
    public async Task SelectedFiles_AreAddedToQuestion_InOneStep()
    {
        using var page = await DocumentTestPage.OpenAsync(TestPackages.CreateSimple());
        var question = page.Document.Package.Rounds[0].Themes[0].Questions[1];
        var content = question.Parameters.First(item => item.Key == QuestionParameterNames.Question).Value.ContentValue!;

        foreach (var name in new[] { "кадр1.png", "кадр2.png", "кадр10.png", "кадр11.png" })
        {
            AddFile(page, name);
        }

        await page.NavigateAsync(question);
        var view = await OpenTabAsync(page);
        var before = page.GetXml();

        await SelectAsync(page, view, "кадр2.png", "кадр11.png");
        page.Click(await ShowRowAsync(page, view, "кадр10.png"), MouseButton.Right);
        await page.Host.LayoutAsync();
        var menu = ((MenuFlyout)view.list.ContextFlyout!).Items.OfType<MenuItem>().ToArray();
        Assert.That(DocumentTestPage.GetTitles(menu), Is.EqualTo(new[] { "Добавить в активный вопрос (3)", "Копировать", "Сжать", "Выгрузить медиа…", "Удалить (3)" }));

        await page.ChooseAsync(menu, "Добавить в активный вопрос (3)");
        Assert.That(content.Select(item => item.Model.Value), Is.EqualTo(new[] { "Вопрос 1-1-2", "кадр2.png", "кадр10.png", "кадр11.png" }));

        page.Undo();
        Assert.That(page.GetXml(), Is.EqualTo(before));
    }

    [AvaloniaTest]
    public async Task CopiedFiles_ArePastedToQuestion()
    {
        using var page = await DocumentTestPage.OpenAsync(TestPackages.CreateSimple());
        var question = page.Document.Package.Rounds[0].Themes[0].Questions[0];
        var content = question.Parameters.First(item => item.Key == QuestionParameterNames.Question).Value.ContentValue!;
        AddFile(page, "кадр1.png");
        AddFile(page, "кадр2.png", 200);
        var view = await OpenTabAsync(page);

        await SelectAsync(page, view, "кадр1.png", "кадр2.png");
        page.Press(Key.X, RawInputModifiers.Control);
        Assert.That(page.Document.Images.Files, Has.Count.EqualTo(2), "Files are not cut");

        page.Press(Key.C, RawInputModifiers.Control);
        string[] copies = [];
        await page.Host.WaitAsync(() => (copies = GetClipboardFiles(page)).Length == 2);
        Assert.That(copies.Select(Path.GetFileName), Is.EqualTo(new[] { "кадр1.png", "кадр2.png" }), "Other applications get files with their names");
        Assert.That(copies.All(File.Exists), Is.True);

        await page.NavigateAsync(question);
        page.FindNode(question)!.Focus();
        page.Press(Key.V, RawInputModifiers.Control);
        await page.Host.WaitAsync(() => content.Count == 3);
        Assert.That(content.Skip(1).Select(item => item.Model.Value), Is.EqualTo(new[] { "кадр1.png", "кадр2.png" }));
        Assert.That(page.Document.Images.Files, Has.Count.EqualTo(2), "The package already contains these files");
    }

    private static string[] GetClipboardFiles(DocumentTestPage page) =>
        [.. (SyncRunner.Run(page.Window.Clipboard!.TryGetFilesAsync) ?? []).Select(file => file.TryGetLocalPath()).OfType<string>()];

    [AvaloniaTest]
    public async Task List_IsControlledFromKeyboard()
    {
        using var page = await DocumentTestPage.OpenAsync(TestPackages.CreateSimple());
        AddFile(page, "film1.png");
        AddFile(page, "кадр1.png");
        AddFile(page, "кадр2.png");
        var view = await OpenTabAsync(page);

        page.Click(view.filterBox);
        page.Type("кадр");
        page.Press(Key.Down);
        Assert.That(((view.list.SelectedItem as MediaFileItem)?.Name, view.list.IsKeyboardFocusWithin), Is.EqualTo(("кадр1.png", true)));

        page.Press(Key.Down);
        Assert.That((view.list.SelectedItem as MediaFileItem)?.Name, Is.EqualTo("кадр2.png"));

        var opened = new List<string>();
        var opener = MediaPlayback.ExternalOpener;
        MediaPlayback.ExternalOpener = opened.Add;

        try
        {
            page.Press(Key.Space);
            await page.Host.WaitAsync(() => opened.Count == 1);
        }
        finally
        {
            MediaPlayback.ExternalOpener = opener;
        }

        Assert.That(Path.GetFileName(opened[0]), Is.EqualTo("кадр2.png"));
        Assert.That((view.list.SelectedItem as MediaFileItem)?.Name, Is.EqualTo("кадр2.png"), "The file stays selected");

        page.Press(Key.Enter);
        await page.Host.WaitAsync(() => page.Window.FindDescendant<MediaNameEditor>()?.NameBox.IsFocused == true);
        page.Press(Key.Escape);
        await page.Host.WaitAsync(() => view.list.IsKeyboardFocusWithin);

        page.Click(view.filterBox);
        page.Press(Key.Escape);
        await page.Host.WaitAsync(() => view.list.ItemCount == 3);
        Assert.That(view.filterBox.Text, Is.Empty);
    }

    [AvaloniaTest]
    public async Task DroppedFiles_AreAdded_AndWrongOnesAreReported()
    {
        using var page = await DocumentTestPage.OpenAsync(TestPackages.CreateSimple());
        var view = await OpenTabAsync(page);
        Assert.That(view.emptyText.Text, Does.Contain("перетащите их из Finder"));

        async Task dropAsync(params string[] paths)
        {
            var data = new DataTransfer();

            foreach (var path in paths)
            {
                data.Add(DataTransferItem.CreateFile(Directory.Exists(path)
                    ? (await page.Window.StorageProvider.TryGetFolderFromPathAsync(path))!
                    : (await page.Window.StorageProvider.TryGetFileFromPathAsync(path))!));
            }

            var point = view.TranslatePoint(new Point(100, 300), page.Window)!.Value;
            page.Window.DragDrop(point, RawDragEventType.DragEnter, data, DragDropEffects.Copy);
            page.Window.DragDrop(point, RawDragEventType.DragOver, data, DragDropEffects.Copy);
            Assert.That(view.dropMark.IsVisible, Is.True);
            page.Window.DragDrop(point, RawDragEventType.Drop, data, DragDropEffects.Copy);
            await page.Host.LayoutAsync();
            Assert.That(view.dropMark.IsVisible, Is.False);
        }

        await dropAsync(TestPackages.CreatePicture("a.png"), TestPackages.CreatePicture("b.JPG"));
        Assert.That(GetNames(view), Is.EqualTo(new[] { "a.png", "b.JPG" }));
        Assert.That(page.Host.Messages, Is.Empty);
        Assert.That(view.resultText.Text, Is.EqualTo("Добавлено файлов: 2"));
        page.Undo();
        Assert.That(page.Document.Images.Files, Is.Empty, "All files are added in one undo step");

        var folder = TestEnvironment.CreateFolder();
        File.WriteAllBytes(Path.Combine(folder, "кадр1.png"), TestPackages.Picture);
        File.WriteAllBytes(Path.Combine(folder, "заметки.txt"), [1]);
        await dropAsync(folder, TestPackages.CreatePicture("звук.mp3"));

        Assert.That(GetNames(view), Is.EqualTo(new[] { "кадр1.png" }));
        Assert.That(page.Host.Messages.Single(), Is.EqualTo("Не добавлено: звук.mp3. В раздел «Изображения» можно перетащить файлы .jpg, .jpe, .jpeg, .png, .gif, .webp, .avif"));
    }

    [AvaloniaTest]
    public async Task QualityControl_RefusesFile_WithExplanation()
    {
        using var page = await DocumentTestPage.OpenAsync(TestPackages.CreateSimple());
        page.Document.Package.HasQualityControl = true;

        var big = Path.Combine(TestEnvironment.CreateFolder(), "big.png");
        File.WriteAllBytes(big, new byte[1024 * 1024 + 1]);

        var added = MediaFileOperations.Add(page.Document, page.Document.Images, [big, TestPackages.CreatePicture("a.bmp"), TestPackages.CreatePicture("ok.png")]);
        Assert.That(added.Select(file => file.Name), Is.EqualTo(new[] { "ok.png" }));
        Assert.That(page.Host.Messages.Single(), Does.Contain("превышает допустимое значение 1 МБ").And.Contain("Расширение файла"));
    }

    [AvaloniaTest]
    public async Task DeleteKey_DeletesFiles_AndNotTheActiveQuestion()
    {
        using var page = await DocumentTestPage.OpenDemoAsync();
        AddFile(page, "лишняя1.png");
        AddFile(page, "лишняя2.png");
        var question = page.Document.Package.Rounds[0].Themes[0].Questions[0];
        await page.NavigateAsync(question);
        var view = await OpenTabAsync(page);
        var questionCount = page.Document.QuestionCount;
        var xml = page.GetXml();

        page.Click(await ShowRowAsync(page, view, "лишняя1.png"));
        page.Click(await ShowRowAsync(page, view, "лишняя2.png"), modifiers: RawInputModifiers.Control);
        page.Press(Key.Delete);
        Assert.That(GetNames(view), Has.No.Member("лишняя1.png").And.No.Member("лишняя2.png"));
        Assert.That(page.Document.QuestionCount, Is.EqualTo(questionCount));
        Assert.That(page.Host.Messages, Is.Empty, "Unused files are deleted without questions");

        page.Undo();
        await page.Host.LayoutAsync();
        Assert.That(GetNames(view), Does.Contain("лишняя1.png").And.Contain("лишняя2.png"), "Both files are restored in one step");

        // A used file is deleted only after confirmation
        page.Click(await ShowRowAsync(page, view, "answer.png"));
        page.Host.Answer = (_, buttons) => buttons.First(button => button.Title == "Нет").Result;
        page.Press(Key.Back, RawInputModifiers.Control);
        Assert.That(page.Host.Messages.Single(), Does.StartWith("Файл «answer.png» используется в пакете (1, Контент вопросов, 1400)"));
        Assert.That(GetNames(view), Does.Contain("answer.png"));

        page.Host.Answer = null;
        page.Press(Key.Delete);
        await page.Host.LayoutAsync();
        Assert.That(GetNames(view), Has.No.Member("answer.png"));
        Assert.That(view.list.SelectedItem, Is.Not.Null, "The next file is selected");
        Assert.That(page.GetXml(), Is.EqualTo(xml), "Questions are not changed");
    }

    /// <summary>
    /// The file stays selected after every operation, so the user goes on with it. The active question is selected too, but it must not be touched.
    /// </summary>
    [AvaloniaTest]
    public async Task Focus_StaysInList_AfterEveryOperation()
    {
        using var page = await DocumentTestPage.OpenAsync(TestPackages.CreateSimple());

        foreach (var name in new[] { "а.png", "б.png", "в.png", "г.png" })
        {
            AddFile(page, name);
        }

        await page.NavigateAsync(page.Document.Package.Rounds[0].Themes[0].Questions[1]);
        var view = await OpenTabAsync(page);
        page.Click(await ShowRowAsync(page, view, "б.png"));

        // Renaming moves the file to another place
        page.Press(Key.Enter);
        await page.Host.WaitAsync(() => page.Window.FindDescendant<MediaNameEditor>()?.NameBox.IsFocused == true);
        page.Type("я");
        page.Press(Key.Enter);
        await checkAsync("я.png");

        page.Click(view.directionButton);
        await checkAsync("я.png");
        view.sortBox.SelectedIndex = 1;
        await checkAsync("я.png");
        page.Undo();
        await checkAsync("б.png");

        page.Document.SideIndex = AudioTab; // There are no files
        await page.Host.LayoutAsync();
        page.Document.SideIndex = ImagesTab;
        await checkAsync("б.png");

        // Files are deleted one after another
        for (var count = 3; count >= 0; count--)
        {
            page.Press(Key.Back, RawInputModifiers.Control);
            await page.Host.LayoutAsync();
            Assert.That(page.Document.Images.Files, Has.Count.EqualTo(count));
        }

        page.Press(Key.Back, RawInputModifiers.Control);
        page.Press(Key.Delete);
        await page.Host.LayoutAsync();
        Assert.That(page.Document.QuestionCount, Is.EqualTo(3), "The question is not deleted instead of a file");
        Assert.That(view.IsKeyboardFocusWithin);

        async Task checkAsync(string name)
        {
            await page.Host.LayoutAsync();
            Assert.That(((view.list.SelectedItem as MediaFileItem)?.Name, view.list.IsKeyboardFocusWithin), Is.EqualTo((name, true)));
        }
    }

    [AvaloniaTest]
    public async Task Command_WithoutFocus_DeletesNothing()
    {
        using var page = await DocumentTestPage.OpenAsync(TestPackages.CreateSimple());
        await page.NavigateAsync(page.Document.Package.Rounds[0].Themes[0].Questions[1]);
        page.Window.FocusManager!.Focus(null);
        page.Window.DeleteActive();
        page.Window.Cut();
        Assert.That(page.Document.QuestionCount, Is.EqualTo(3));
    }

    [AvaloniaTest]
    public async Task File_IsDraggedToDocument()
    {
        using var page = await DocumentTestPage.OpenAsync(TestPackages.CreateSimple());
        AddFile(page, "a.png");
        var view = await OpenTabAsync(page);

        object? dropped = null;
        var target = new Border { Background = Brushes.LightGray };
        ItemDrag.SetTarget(target, (item, _, _) => new DropPlace(new Rect(0, 0, 10, 10), () => dropped = item, true));
        await page.ShowEditorAsync(target);

        var row = await ShowRowAsync(page, view, "a.png");
        var start = row.TranslatePoint(new Point(60, 40), page.Window)!.Value;
        var end = target.TranslatePoint(new Point(100, 100), page.Window)!.Value;
        page.Window.MouseDown(start, MouseButton.Left);
        page.Window.MouseMove(start + new Point(10, 10));
        page.Window.MouseMove(end);
        Assert.That(ItemDrag.IsActive, Is.True);
        await page.Host.ScreenshotAsync("media-drag");
        page.Window.MouseUp(end, MouseButton.Left);
        await page.Host.LayoutAsync();
        Assert.That(dropped, Is.EqualTo(page.Document.Images.Files[0]));
    }

    [AvaloniaTest]
    public async Task LongList_IsVirtualized()
    {
        using var page = await DocumentTestPage.OpenAsync(TestPackages.CreateSimple());
        var folder = TestEnvironment.CreateFolder();

        for (var i = 0; i < 528; i++)
        {
            File.WriteAllBytes(Path.Combine(folder, $"film{i / 6 + 1:00}_{i % 6 + 1}.png"), TestPackages.Picture);
        }

        MediaFileOperations.AddDropped(page.Document, page.Document.Images, [folder]);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var view = await OpenTabAsync(page);

        Assert.That(view.list.ItemCount, Is.EqualTo(528));
        Assert.That(view.list.GetRealizedContainers().Count(), Is.LessThan(30));
        Assert.That(watch.ElapsedMilliseconds, Is.LessThan(4000));

        var file = page.Document.Images.Files.Single(file => file.Name == "film70_3.png");
        page.Document.Images.CurrentFile = file;
        await page.Host.LayoutAsync();
        Assert.That(page.IsReachable(view.list.ContainerFromItem(view.list.SelectedItem!)!), Is.True, "The current file is scrolled into view");
        Assert.That(view.list.GetRealizedContainers().Count(), Is.LessThan(30));
    }

    [AvaloniaTest]
    public async Task UserPackage_UnpacksOnlyVisibleFiles()
    {
        // Folder with private packages which are not a part of the repository
        var sample = Path.Combine(Environment.GetEnvironmentVariable("SIQ_SAMPLES") ?? "", "full.siq");

        if (!File.Exists(sample))
        {
            Assert.Ignore("The sample package is not available");
        }

        using var page = await DocumentTestPage.OpenAsync(TestEnvironment.CopyPackage(sample));
        var loadedFiles = TrackLoadedFiles(page.Document.Images);
        var view = await OpenTabAsync(page);
        Assert.That(view.storageSizeText.Text, Does.StartWith("528 файлов, 85,8 МБ"), "Sizes are known without unpacking");

        await page.Host.WaitAsync(() => view.FindAll<MediaImage>().Where(image => image.IsEffectivelyVisible).All(image => image.Media != null));
        await page.Host.ScreenshotAsync("media-user-package");
        Assert.That(loadedFiles, Has.Count.LessThan(30), "Only visible files are unpacked");

        Assert.That(view.list.Items.OfType<MediaFileItem>().Count(item => item.IsUsed), Is.EqualTo(528));
        Assert.That(view.FindAll<MediaImage>().Count(image => image.IsEffectivelyVisible && image.HasError), Is.Zero);
    }
}
