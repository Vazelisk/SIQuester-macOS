using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Media.Imaging;
using NUnit.Framework;
using SIQuester.Mac.Controls;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views.Tree;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Logo of the package in the tree.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class TreeViewLogoTests
{
    private static async Task<TreeHost> StartAsync() => await TreeHost.StartAsync(TestPackages.CreateSimple());

    private static string CreatePicture(string name, int width, int height) => TestPictures.Create(Path.Combine(TestEnvironment.CreateFolder(), name), width, height);

    private static LogoEditor GetEditor(TreeHost host) => host.Find<LogoEditor>(host.Package);

    private static Task WaitForPictureAsync(TreeHost host, int width) =>
        host.App.WaitAsync(() => GetEditor(host).logoImage.Source is Bitmap bitmap && bitmap.PixelSize.Width == width);

    [AvaloniaTest]
    public async Task Logo_IsShown_AndFollowsUndo()
    {
        using var host = await StartAsync();
        var editor = GetEditor(host);
        Assert.That((editor.defaultLogo.IsVisible, ToolTip.GetTip(editor.logo)), Is.EqualTo((true, (object)"Задать логотип")));

        host.Package.SelectLogo.Execute(host.Document.Images.AddFile(CreatePicture("logo.png", 60, 40)));
        await WaitForPictureAsync(host, 60);
        Assert.That(editor.defaultLogo.IsVisible, Is.False);
        await host.ScreenshotAsync("logo");

        host.Undo();
        await host.LayoutAsync();
        Assert.That(host.Package.Model.Logo, Is.Empty);
        Assert.That((editor.logoImage.Media, editor.defaultLogo.IsVisible), Is.EqualTo(((object?)null, true)));
    }

    [AvaloniaTest]
    public async Task ReplacedAndRemovedFile_IsShownAtOnce()
    {
        using var host = await StartAsync();
        var editor = GetEditor(host);
        var image = host.Document.Images.AddFile(CreatePicture("logo.png", 60, 40));
        host.Package.SelectLogo.Execute(image);
        await WaitForPictureAsync(host, 60);

        image = host.Document.Images.ReplaceFile(image, CreatePicture("smaller.png", 30, 20));
        await WaitForPictureAsync(host, 30);

        host.Document.Images.DeleteItem.Execute(image);
        await host.App.WaitAsync(() => editor.logoError.IsVisible);
        await host.ScreenshotAsync("logo-missing");
        Assert.That(editor.logoImage.Source, Is.Null);

        host.Undo();
        await WaitForPictureAsync(host, 30);
        Assert.That(editor.logoError.IsVisible, Is.False);
    }

    [AvaloniaTest]
    public async Task Menu_SelectsAndRemovesLogo()
    {
        using var host = await StartAsync();
        using var dialogs = new TestDialogs(App.Current!.PlatformManager) { OpenedFiles = [CreatePicture("логотип.png", 60, 40)] };
        var package = host.Package;

        async Task chooseAsync(string header)
        {
            await host.ClickAsync(GetEditor(host).logo);
            var item = host.App.Window.GetMenuItem(header) ?? throw new InvalidOperationException($"No menu item: {header}");
            await host.ClickAsync(item);
        }

        // The file and the logo are a single step for the user
        await chooseAsync("(файл…)");
        Assert.That(package.Model.Logo, Is.EqualTo("@логотип.png"));
        Assert.That(dialogs.IsMultiselect, Is.False);
        host.Undo();
        Assert.That((package.Model.Logo, host.Document.Images.Files.Count), Is.EqualTo(("", 0)));
        Assert.That(host.Document.OperationsManager.Undo.CanExecute(null), Is.False);

        host.App.Window.Redo();
        await host.LayoutAsync();

        dialogs.SavedFile = Path.Combine(TestEnvironment.CreateFolder(), "saved.png");
        await chooseAsync("Выгрузить медиа…");
        Assert.That(File.ReadAllBytes(dialogs.SavedFile), Is.EqualTo(File.ReadAllBytes(dialogs.OpenedFiles[0])));

        await chooseAsync("Удалить логотип");
        Assert.That(package.Model.Logo, Is.Empty);
        Assert.That(host.Document.Images.Files, Has.Count.EqualTo(1), "The picture stays in the package");

        await host.ClickAsync(GetEditor(host).logo);
        Assert.That(host.App.Window.GetMenuItem("Изображения пакета (1)…"), Is.Not.Null);
        Assert.That(host.App.Window.GetMenuItem("Удалить логотип"), Is.Null);
    }

    [AvaloniaTest]
    public async Task DroppedPicture_BecomesLogo()
    {
        using var host = await StartAsync();
        var point = host.GetPoint(GetEditor(host).logo);

        await host.DropFilesAsync(point, CreatePicture("logo.png", 60, 40));
        Assert.That(host.Package.Model.Logo, Is.EqualTo("@logo.png"));

        host.Undo();
        Assert.That(host.Package.Model.Logo, Is.Empty);
        Assert.That(host.Document.Images.Files, Is.Empty);

        await host.DropFilesAsync(point, CreatePicture("a.png", 60, 40), CreatePicture("b.png", 60, 40));
        Assert.That(host.Package.Model.Logo, Is.Empty, "There can be only one logo");
    }

    [AvaloniaTest]
    public async Task PictureOfAnotherPackage_IsCopied()
    {
        using var host = await StartAsync();
        var picture = host.Document.Images.AddFile(CreatePicture("logo.png", 60, 40));

        host.App.Main.Open.Execute(TestPackages.CreateSimple());
        await host.App.WaitAsync(() => host.App.Main.DocList.Count == 2 && host.App.Main.ActiveDocument != host.Document);
        await host.LayoutAsync();
        using var target = await TreeHost.AttachAsync(host.App);

        ContentCommands.UseFile(target.Document, picture, target.Package.SelectLogo.Execute);
        Assert.That(target.Package.Model.Logo, Is.EqualTo("@logo.png"));
        Assert.That(target.Document.Images.Files.Single(), Is.Not.EqualTo(picture));
        await WaitForPictureAsync(target, 60);

        target.Undo();
        Assert.That(target.Document.Images.Files, Is.Empty, "The file and the logo are added in a single step");
    }
}
