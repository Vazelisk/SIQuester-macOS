using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using NUnit.Framework;
using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views.Sidebar;
using SIQuester.Model;
using SIQuester.ViewModel;
using SkiaSharp;
using System.Diagnostics;
using System.IO.Compression;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Operations with media files: renaming, compression, export. Results are checked in the saved package.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class MediaFileTests
{
    /// <summary>
    /// Creates a package with a question which shows "old.png".
    /// </summary>
    private static async Task<(DocumentTestPage Page, MediaItemViewModel File, ContentItemViewModel Item)> OpenAsync(byte[]? picture = null)
    {
        var path = TestPackages.CreateSimple();

        using (var document = SIDocument.Load(File.Open(path, FileMode.Open, FileAccess.ReadWrite), false))
        {
            await document.Images.AddFileAsync("old.png", new MemoryStream(picture ?? TestPackages.Picture));

            document.Package.Rounds[0].Themes[0].Questions[0].Parameters[QuestionParameterNames.Question].ContentValue!.Add(
                new ContentItem { Type = ContentTypes.Image, IsRef = true, Value = "old.png" });

            document.Package.Logo = "@old.png";
            document.Save();
        }

        var page = await DocumentTestPage.OpenAsync(path);
        var file = page.Document.Images.Files.Single();
        await file.LoadMediaAsync();
        return (page, file, page.Document.Package.Rounds[0].Themes[0].Questions[0].Parameters.First(item => item.Key == QuestionParameterNames.Question).Value.ContentValue![1]);
    }

    private static async Task<(string[] Entries, Package Package)> SaveAsync(DocumentTestPage page)
    {
        await page.Document.Save.ExecuteAsync(null);
        Assert.That(page.Host.Messages, Is.Empty);
        Assert.That(page.Document.Changed, Is.False);

        using var archive = ZipFile.OpenRead(CopyFile(page.Document.Path));
        using var saved = SIDocument.Load(File.OpenRead(CopyFile(page.Document.Path)));
        return ([.. archive.Entries.Select(entry => entry.FullName).Where(name => name.StartsWith("Images/", StringComparison.Ordinal))], saved.Package);
    }

    // The original is locked by the opened document
    private static string CopyFile(string path)
    {
        var copy = Path.Combine(TestEnvironment.CreateFolder(), "saved.siq");
        using var source = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var target = File.Create(copy);
        source.CopyTo(target);
        return copy;
    }

    private static byte[] CreateImage(int width, int height)
    {
        using var bitmap = new SKBitmap(width, height);
        bitmap.Erase(SKColors.CornflowerBlue);
        using var data = SKImage.FromBitmap(bitmap).Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    [AvaloniaTest]
    public async Task RenamedFile_IsUpdatedEverywhere()
    {
        var (page, file, item) = await OpenAsync();
        using var _ = page;
        var before = page.GetXml();

        MediaFileOperations.Rename(page.Document, file, "новое имя.png");
        Assert.That(page.Document.Images.Files.Single().Name, Is.EqualTo("новое имя.png"));
        Assert.That((item.Model.Value, page.Document.Package.Model.Logo), Is.EqualTo(("новое имя.png", "@новое имя.png")));

        page.Undo();
        Assert.That((page.GetXml(), page.Document.Images.Files.Single().Name), Is.EqualTo((before, "old.png")), "Renaming is a single undo step");
        page.Redo();

        var (entries, package) = await SaveAsync(page);
        Assert.That(entries.Select(Uri.UnescapeDataString), Is.EqualTo(new[] { "Images/новое имя.png" }));
        Assert.That(package.Logo, Is.EqualTo("@новое имя.png"));
    }

    [AvaloniaTest]
    public async Task RenamedFile_CanBeDeletedBeforeSaving()
    {
        var (page, file, _) = await OpenAsync();
        using var __ = page;

        MediaFileOperations.Rename(page.Document, file, "new.png");
        MediaFileOperations.Delete(page.Document, page.Document.Images, [file]);
        page.Host.Messages.Clear(); // Question about the used file

        Assert.That((await SaveAsync(page)).Entries, Is.Empty, "The deleted file must not stay in the package");
    }

    [AvaloniaTest]
    public async Task RenamedFile_CanBeCompressedBeforeSaving()
    {
        var (page, file, _) = await OpenAsync(CreateImage(1600, 1000));
        using var __ = page;

        MediaFileOperations.Rename(page.Document, file, "new.png");
        var result = await MediaFileOperations.CompressAsync(page.Document, page.Document.Images, [file]);
        Assert.That(result, Does.StartWith("Сжато: ").And.Contain(" → "));

        var (entries, _) = await SaveAsync(page);
        Assert.That(entries, Is.EqualTo(new[] { "Images/new.png" }), "There must be only one version of the file");

        using var archive = ZipFile.OpenRead(CopyFile(page.Document.Path));
        using var stream = archive.GetEntry("Images/new.png")!.Open();
        using var bitmap = SKBitmap.Decode(stream);
        Assert.That((bitmap.Width, bitmap.Height), Is.EqualTo((800, 500)));
    }

    /// <summary>
    /// Packages contain hundreds of frames: the interface must not wait for all of them.
    /// </summary>
    [AvaloniaTest]
    public async Task ManyPictures_AreCompressedInBackground()
    {
        var picture = TestImages.Create(1600, 1000, SKEncodedImageFormat.Jpeg, 95);
        using var host = await AppHost.StartAsync(await TestImages.CreatePackageAsync([.. Enumerable.Range(1, 30).Select(index => ($"{index}.jpg", picture))]));
        var (document, storage) = (host.Document, host.Document.Images);
        var progress = new List<int>();

        var watch = Stopwatch.StartNew();
        var task = MediaFileOperations.CompressAsync(document, storage, storage.Files.ToArray(), new Progress<int>(progress.Add));
        Assert.That(watch.ElapsedMilliseconds, Is.LessThan(200 * TestEnvironment.TimeFactor), "The method returns at once");
        Assert.That(document.Changed, Is.False);

        await host.WaitAsync(() => task.IsCompleted);
        Assert.That(await task, Does.StartWith("Сжато файлов: 30 ("));
        Assert.That(progress, Has.Count.EqualTo(30));
        Assert.That(storage.Files.Sum(file => storage.GetLength(file.Name)), Is.LessThan(30L * picture.Length / 2));

        // A single undo step returns everything
        document.OperationsManager.Undo.Execute(null);
        Assert.That(storage.Files.Sum(file => storage.GetLength(file.Name)), Is.EqualTo(30L * picture.Length));
    }

    [AvaloniaTest]
    public async Task ClosedPackage_IsNotCompressed()
    {
        var picture = TestImages.Create(1600, 1000, SKEncodedImageFormat.Jpeg, 95);
        using var host = await AppHost.StartAsync(await TestImages.CreatePackageAsync([.. Enumerable.Range(1, 20).Select(index => ($"{index}.jpg", picture))]));
        var document = host.Document;
        var task = MediaFileOperations.CompressAsync(document, document.Images, document.Images.Files.ToArray());

        await document.Close.ExecuteAsync(null);
        await host.WaitAsync(() => task.IsCompleted);
        Assert.That(await task, Is.Empty);
        Assert.That(host.Messages, Is.Empty);
    }

    /// <summary>
    /// The data of the picture is damaged. The user must know which picture it is, and its parts must not stay on the disk.
    /// </summary>
    [AvaloniaTest]
    public async Task DamagedPicture_IsNamed_WhenItIsExported()
    {
        var path = await TestImages.CreatePackageAsync(("good.png", CreateImage(64, 36)));

        using (var archive = ZipFile.Open(path, ZipArchiveMode.Update))
        {
            using var stream = archive.CreateEntry("Images/bad.png", CompressionLevel.Optimal).Open();
            stream.Write([.. Enumerable.Range(0, 20000).Select(i => (byte)(i * 7 % 251))]);
        }

        var data = File.ReadAllBytes(path);
        var name = "Images/bad.png"u8;
        data.AsSpan(data.AsSpan().IndexOf(name) + name.Length, 20).Fill(0xFF);
        File.WriteAllBytes(path, data);

        using var host = await AppHost.StartAsync(path);
        using var dialogs = new TestDialogs(App.Current!.PlatformManager) { SavedFile = Path.Combine(TestEnvironment.CreateFolder(), "copy.png") };
        await host.LayoutAsync(500);
        var folder = new DirectoryInfo(Path.Combine(Path.GetTempPath(), AppSettings.ProductName, AppSettings.MediaFolderName));
        var files = folder.Exists ? folder.GetFiles("*.png").Select(file => file.Name).ToHashSet() : [];

        await MediaFileOperations.ExportAsync(host.Document.Images, host.Document.Images.Files.Single(file => file.Name == "bad.png"));
        Assert.That(host.Messages, Is.EqualTo(new[] { "Ошибка экспорта медиа: Файл «bad.png» внутри пакета повреждён. Замените или удалите его" }));
        Assert.That(File.Exists(dialogs.SavedFile), Is.False);
        Assert.That(folder.GetFiles("*.png").Select(file => file.Name).Where(file => !files.Contains(file)), Is.Empty);
    }

    [AvaloniaTest]
    public async Task SmallPicture_IsNotCompressed()
    {
        var (page, file, _) = await OpenAsync();
        using var __ = page;
        Assert.That(await MediaFileOperations.CompressAsync(page.Document, page.Document.Images, [file]), Is.EqualTo("Сжатие не требуется"));
        Assert.That(page.Document.Changed, Is.False);
    }

    [AvaloniaTest]
    public async Task Files_AreExported()
    {
        var (page, file, _) = await OpenAsync();
        using var __ = page;
        var pending = page.Document.Images.AddFile(TestPackages.CreatePicture("новая.png"));
        var folder = TestEnvironment.CreateFolder();
        File.WriteAllText(Path.Combine(folder, "old.png"), "другой файл");

        Assert.That(await MediaFileOperations.ExportAsync(page.Document.Images, [file, pending], folder), Is.EqualTo(2));
        Assert.That(Directory.GetFiles(folder).Select(Path.GetFileName), Is.EquivalentTo(new[] { "old.png", "old_0.png", "новая.png" }));
        Assert.That(File.ReadAllText(Path.Combine(folder, "old.png")), Is.EqualTo("другой файл"), "Existing files are not overwritten");
        Assert.That(File.ReadAllBytes(Path.Combine(folder, "новая.png")), Is.EqualTo(TestPackages.Picture));
    }

    [AvaloniaTest]
    public async Task RenamedFile_StaysVisible()
    {
        var (page, file, _) = await OpenAsync();
        using var __ = page;
        page.Document.Images.AddFile(TestPackages.CreatePicture("a.png"));
        page.Document.Images.AddFile(TestPackages.CreatePicture("old2.png"));
        page.Document.SideIndex = 2;
        page.Document.IsSideOpened = true;
        await page.Host.LayoutAsync();

        var view = page.View.FindDescendant<MediaStorageView>()!;
        string[] names() => [.. view.list.Items.OfType<MediaFileItem>().Select(item => item.Name)];

        view.filterBox.Text = "old";
        await page.Host.LayoutAsync();
        page.Document.Images.CurrentFile = file;

        MediaFileOperations.Rename(page.Document, file, "very old.png");
        await page.Host.LayoutAsync();
        Assert.That((view.filterBox.Text, names()), Is.EqualTo(("old", new[] { "old2.png", "very old.png" })));
        Assert.That((view.list.SelectedItem as MediaFileItem)?.File, Is.EqualTo(file), "The file has moved, but it is still selected");

        page.Undo();
        await page.Host.LayoutAsync();
        Assert.That(names(), Is.EqualTo(new[] { "old.png", "old2.png" }));
    }

    [TestCase("кадр 1", null, "кадр 1.png")]
    [TestCase("  кадр.PNG ", null, "кадр.PNG")]
    [TestCase("a.b", null, "a.b.png")]
    [TestCase("", "Введите имя файла", "")]
    [TestCase(".png", "Введите имя файла", ".png")]
    [TestCase("a/b", "В имени файла нельзя использовать символы: / \\ : * ? \" < > | %", "a/b.png")]
    [TestCase("50%", "В имени файла нельзя использовать символы: / \\ : * ? \" < > | %", "50%.png")]
    [TestCase("Занято", "Файл «Занято.png» уже есть в пакете", "Занято.png")]
    public void Names_AreChecked(string text, string? message, string name)
    {
        Assert.That(MediaFileName.Create(text, "old.png"), Is.EqualTo(name));
        Assert.That(MediaFileName.Validate(name, ["занято.PNG", "другой.png"]), Is.EqualTo(message));
    }

    [Test]
    public void Name_IsNormalizedAndLimited()
    {
        Assert.That(MediaFileName.Create("и\u0306", "old.png"), Is.EqualTo("й.png"), "macOS gives decomposed letters");
        Assert.That(MediaFileName.Validate(new string('ы', 130) + ".png", []), Is.EqualTo("Слишком длинное имя файла"));
    }

    [AvaloniaTest]
    public async Task NameEditor_RefusesWrongCharacters()
    {
        var (page, _, item) = await OpenAsync();
        using var __ = page;
        page.Document.Images.AddFile(TestPackages.CreatePicture("занято.png"));
        page.Document.SideIndex = 2;
        page.Document.IsSideOpened = true;
        await page.Host.LayoutAsync();
        var view = page.View.FindDescendant<MediaStorageView>()!;

        async Task<MediaNameEditor> openAsync(string name)
        {
            var row = view.list.ContainerFromItem(view.list.Items.OfType<MediaFileItem>().Single(file => file.Name == name))!;
            page.Click(DocumentTestPage.FindButton(row, "Переименовать"));
            await page.Host.LayoutAsync();
            return page.Window.FindDescendant<MediaNameEditor>() ?? throw new InvalidOperationException("The editor is not opened");
        }

        view.filterBox.Text = "old";
        await page.Host.LayoutAsync();

        var editor = await openAsync("old.png");
        Assert.That((view.list.SelectedItem as MediaFileItem)?.Name, Is.EqualTo("old.png"), "A button selects its row");
        Assert.That(page.Focused, Is.EqualTo(editor.NameBox));
        Assert.That((editor.NameBox.Text, editor.NameBox.SelectedText), Is.EqualTo(("old", "old")));

        page.Type("но");
        page.Type("?");
        Assert.That((editor.NameBox.Text, editor.Message), Is.EqualTo(("но", MediaFileName.ForbiddenCharactersMessage)));
        await page.Host.ScreenshotAsync("media-rename");
        page.Type("вое");
        Assert.That(editor.Message, Is.Null);

        page.Press(Key.Enter);
        await page.Host.WaitAsync(() => item.Model.Value == "новое.png");
        await page.Host.LayoutAsync();
        Assert.That(page.Window.FindDescendant<MediaNameEditor>(), Is.Null);
        Assert.That((view.list.SelectedItem as MediaFileItem)?.Name, Is.EqualTo("новое.png"), "The renamed file stays selected");
        Assert.That((view.filterBox.Text, view.list.ItemCount), Is.EqualTo(("", 2)), "The renamed file must not disappear because of the filter");

        // The name is already used: editing goes on
        editor = await openAsync("новое.png");
        page.Type("ЗАНЯТО");
        page.Press(Key.Enter);
        await page.Host.LayoutAsync();
        Assert.That(editor.Message, Is.EqualTo("Файл «ЗАНЯТО.png» уже есть в пакете"));
        page.Press(Key.Escape);
        await page.Host.LayoutAsync();
        Assert.That(page.Window.FindDescendant<MediaNameEditor>(), Is.Null);
        Assert.That(item.Model.Value, Is.EqualTo("новое.png"));

        // A click outside accepts a valid name
        await openAsync("новое.png");
        page.Type("ещё одно");
        page.Window.MouseDown(new Avalonia.Point(900, 600), MouseButton.Left);
        page.Window.MouseUp(new Avalonia.Point(900, 600), MouseButton.Left);
        await page.Host.WaitAsync(() => item.Model.Value == "ещё одно.png");
    }
}
