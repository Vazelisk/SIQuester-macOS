using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using NUnit.Framework;
using SIPackages;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.ViewModel;
using SIQuester.ViewModel.Helpers;

namespace SIQuester.Mac.Tests;

/// <summary>
/// The user saves or closes the package right after typing. Text fields write the text when they lose the focus,
/// but shortcuts and small buttons do not take it.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class TypedTextSavingTests
{
    private const string Text = "Напечатано только что";

    public enum Way
    {
        Shortcut,
        Button,
        MiddleButton,
    }

    private static string ReadThemeName(string path)
    {
        using var document = SIDocument.Load(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
        return document.Package.Rounds[0].Themes[0].Name;
    }

    /// <summary>
    /// Opens a package and types a new name of the first theme.
    /// </summary>
    private static async Task<(AppHost Host, TestUser User, string Path)> TypeThemeNameAsync()
    {
        var path = TestEnvironment.CopyPackage(TestEnvironment.DemoPackage);
        var host = await AppHost.StartAsync(path);
        var user = new TestUser(host);
        var tree = await TreeHost.AttachAsync(host);

        await user.ClickAsync(tree.GetView(tree.Package.Rounds[0].Themes[0]).FindDescendant<TextBox>(box => box.IsEffectivelyVisible)!);
        await user.PressAsync(Key.A, command: true);
        await user.TypeAsync(Text);
        return (host, user, path);
    }

    [AvaloniaTest]
    public async Task ClosedTab_AsksAboutTypedText([Values] Way way)
    {
        var (host, user, path) = await TypeThemeNameAsync();
        using var _ = host;

        await (way switch
        {
            Way.Shortcut => user.PressAsync(Key.W, command: true),
            Way.Button => user.ClickAsync(host.Window.FindDescendant<Button>(button => button.Classes.Contains("closeTab"))!),
            _ => user.ClickAsync(host.Window.FindDescendant<ListBoxItem>(item => item.DataContext is QDocument)!, MouseButton.Middle)
        });

        await host.WaitAsync(() => host.Main.DocList.Count == 0);
        Assert.That(host.Messages, Has.Count.EqualTo(1), "The package has been changed");
        Assert.That(ReadThemeName(path), Is.EqualTo(Text), "The user has agreed to save it");
    }

    [AvaloniaTest]
    public async Task SaveAll_WritesTypedText([Values(Way.Shortcut, Way.Button)] Way way)
    {
        var (host, user, path) = await TypeThemeNameAsync();
        using var _ = host;

        await (way == Way.Shortcut
            ? user.PressAsync(Key.S, command: true, alt: true)
            : user.ClickAsync(host.Window.FindDescendant<Button>(button => button.Name == "saveAllButton")!));

        await host.WaitAsync(() => ReadThemeName(path) == Text);
        await host.WaitAsync(() => !host.Document.Changed);
    }

    [AvaloniaTest]
    public async Task AutoSave_ContainsLongText_WhichIsBeingTyped()
    {
        var path = TestEnvironment.CopyPackage(TestEnvironment.DemoPackage);
        using var host = await AppHost.StartAsync(path);
        using var tree = await TreeHost.AttachAsync(host);
        var user = new TestUser(host);
        var question = tree.Package.Rounds[0].Themes[0].Questions[0];

        host.Document.Navigate.Execute(question);
        question.IsExpanded = true;
        await host.LayoutAsync(500);
        var box = tree.GetView(question).GetVisualDescendants().OfType<TextBox>().First(item => item is { AcceptsReturn: true, IsEffectivelyVisible: true });
        await user.ClickAsync(box);
        await user.PressAsync(Key.A, command: true);
        await user.TypeAsync(Text);

        App.Current!.AutoSave(); // The timer does it
        await host.WaitAsync(() => AutoSaveStorage.Find(path) != null);
        Assert.That(File.ReadAllText(Path.Combine(AutoSaveStorage.Find(path)!.FullName, "content.xml")), Does.Contain(Text));

        await user.TypeAsync("!");
        Assert.That(box.IsKeyboardFocusWithin, "Typing is not interrupted");
        Assert.That(box.Text, Is.EqualTo(Text + "!"));
    }
}
