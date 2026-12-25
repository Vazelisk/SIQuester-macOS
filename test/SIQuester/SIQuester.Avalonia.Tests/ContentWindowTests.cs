using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using NUnit.Framework;
using SIPackages.Core;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views;
using SIQuester.Mac.Views.Editors;
using System.Windows.Input;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Content list and commands of the main window: the toolbar above the tree, pasting of files copied in Finder.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class ContentWindowTests
{
    /// <summary>
    /// The toolbar above the tree acts on all selected pictures, not only on the last clicked one.
    /// </summary>
    [AvaloniaTest]
    public async Task SelectedFrames_AreProcessed_FromToolbar()
    {
        using var host = await TreeHost.StartAsync(EditorHost.CreateFrames(), 1280, 800);
        var question = host.Package.Rounds[0].Themes[0].Questions[0];
        var (content, before) = (EditorHost.GetBody(question), host.GetXml());
        host.Document.Navigate.Execute(question);
        await host.App.WaitAsync(() => host.TryGetView(question) != null);
        await host.SelectAsync(question);
        await host.PressAsync(Key.Right);
        await host.App.WaitAsync(() => host.TryGetView(question)?.FindDescendant<ContentItemsView>()?.ItemViews.Count == 6);
        var view = host.Find<ContentItemsView>(question);

        Task clickAsync(ICommand command) => host.ClickAsync(
            host.App.Window.FindDescendant<DocumentToolButton>(button => button.Command == command && button.IsEffectivelyVisible)
                ?? throw new InvalidOperationException("There is no such button"));

        EditorHost.Click(view.ItemViews[1]);
        EditorHost.Click(view.ItemViews[3], RawInputModifiers.Shift);
        await host.LayoutAsync();

        await clickAsync(content.MoveRight);
        Assert.That(EditorHost.GetValues(content), Is.EqualTo(new[] { "film01_1.jpg", "film01_5.jpg", "film01_2.jpg", "film01_3.jpg", "film01_4.jpg", "film01_6.jpg" }));
        Assert.That(view.Selection.Count, Is.EqualTo(3), "The next command acts on the same pictures");

        await clickAsync(content.RemoveItem);
        Assert.That(EditorHost.GetValues(content), Is.EqualTo(new[] { "film01_1.jpg", "film01_5.jpg", "film01_6.jpg" }));

        host.Undo();
        host.Undo();
        Assert.That(host.GetXml(), Is.EqualTo(before));
        Assert.That(host.Document.OperationsManager.Undo.CanExecute(null), Is.False);
    }

    /// <summary>
    /// Finder copies a file together with its name as a text.
    /// </summary>
    private static async Task CopyInFinderAsync(TreeHost host, string path)
    {
        var item = new DataTransferItem();
        item.Set(DataFormat.File, (await host.App.Window.StorageProvider.TryGetFileFromPathAsync(new Uri(path)))!);
        item.SetText(Path.GetFileName(path));

        var data = new DataTransfer();
        data.Add(item);
        await host.App.Window.Clipboard!.SetDataAsync(data);
    }

    [AvaloniaTest]
    public async Task FileCopiedInFinder_IsPasted_InsteadOfItsName()
    {
        using var host = await TreeHost.StartAsync(TestPackages.CreateSimple(), 1280, 800);
        var theme = host.Package.Rounds[0].Themes[0];
        await host.SelectAsync(theme);
        await host.PressAsync(Key.Enter, RawInputModifiers.Control);
        await host.App.WaitAsync(() => host.TryGetView(theme.Questions[^1])?.FindDescendant<ContentItemsView>()?.ItemViews is [{ TextBox.IsFocused: true }]);
        var content = EditorHost.GetBody(theme.Questions[^1]);

        await CopyInFinderAsync(host, EditorHost.CreatePictures("кадр.jpg")[0]);
        await host.PressAsync(Key.V, RawInputModifiers.Control);
        await host.App.WaitAsync(() => content[0].Model.Type == ContentTypes.Image);
        Assert.That(EditorHost.GetValues(content), Is.EqualTo(new[] { "кадр.jpg" }));

        // Only the name of the file is suitable for the search field
        var search = host.App.Window.FindDescendant<TextBox>(box => box.Name == "searchBox")!;
        await host.ClickAsync(search);
        await host.PressAsync(Key.V, RawInputModifiers.Control);
        await host.App.WaitAsync(() => search.Text == "кадр.jpg");
        Assert.That(content, Has.Count.EqualTo(1));
    }
}
