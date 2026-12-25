using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Media;
using NUnit.Framework;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views.Editors;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Tests;

/// <summary>
/// A file dragged from the side panel of one package to editors of another one must be copied: a reference alone would be broken.
/// </summary>
internal sealed class CrossPackageDragTests
{
    [AvaloniaTest]
    [TestCase(false)]
    [TestCase(true)]
    public async Task FileOfOtherPackage_IsCopied(bool toAnswer)
    {
        using var host = await EditorHost.StartAsync(EditorHost.CreateFrames());
        var target = host.Document;
        var question = host.Question;

        host.App.Main.Open.Execute(TestEnvironment.CopyPackage(TestEnvironment.DemoPackage));
        await host.App.WaitAsync(() => host.App.Main.ActiveDocument is { } document && document != target);
        var file = host.App.Document.Images.Files[0];
        host.App.Window.Activate(target);
        await host.LayoutAsync();

        // Imitates an item of the side panel
        var source = await host.ShowAsync(new Border { Width = 200, Height = 40, Background = Brushes.LightGray }, question);
        source.PointerPressed += (_, e) => ItemDrag.Prepare(source, file, file.Name, e);
        Control view = toAnswer ? await host.ShowAsync(new AnswersView(), question) : await host.ShowAsync(new ContentItemsView(), host.Body);
        var fileCount = target.Images.Files.Count;
        var before = host.GetXml();

        host.Drag(EditorHost.GetCenter(source), EditorHost.GetPoint(view, 20, 15));
        await host.LayoutAsync();

        Assert.That(host.GetXml(), Is.Not.EqualTo(before));
        Assert.That(target.Images.Files, Has.Count.EqualTo(fileCount + 1), "The file must be in this package");
        Assert.That(target.Images.Files.Select(item => item.Model.Name), Does.Contain(file.Model.Name));

        host.Undo();
        Assert.That(host.GetXml(), Is.EqualTo(before), "One undo step");
        Assert.That(target.Images.Files, Has.Count.EqualTo(fileCount));
    }
}
