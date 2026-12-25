using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using NUnit.Framework;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Tools;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Behaviour of the main window which is specific for macOS: logging out, zooming, the Dock.
/// </summary>
internal sealed class MacWindowTests
{
    /// <summary>
    /// The answer to the system must be given at once: otherwise macOS tells that the application has interrupted logging out.
    /// </summary>
    [AvaloniaTest]
    public async Task WindowWithoutChanges_IsClosedAtOnce()
    {
        using var host = await AppHost.StartAsync(TestEnvironment.CopyPackage(TestEnvironment.DemoPackage));
        host.Main.SetSettings.Execute(null);
        await host.LayoutAsync();
        Assert.That(host.Main.DocList, Has.Count.EqualTo(2));

        Assert.That(host.Window.TryClose(), Is.True);
        Assert.That(host.Main.DocList, Is.Empty);
        Assert.That(host.Messages, Is.Empty);
    }

    /// <summary>
    /// Pages with questions which have not been added to a package yet decide themselves if they can be closed.
    /// </summary>
    [AvaloniaTest]
    public async Task Wizard_IsNotClosedAtOnce()
    {
        using var host = await AppHost.StartAsync(TestEnvironment.CopyPackage(TestEnvironment.DemoPackage));
        PackageWizards.OpenMediaFolderWizard();
        await host.LayoutAsync();
        Assert.That(host.Main.DocList, Has.Count.EqualTo(2));

        Assert.That(host.Window.TryClose(), Is.False);
        Assert.That(host.Main.DocList, Has.Count.EqualTo(2));
    }

    [AvaloniaTest]
    public async Task WindowWithChanges_AsksQuestion()
    {
        using var host = await AppHost.StartAsync(TestEnvironment.CopyPackage(TestEnvironment.DemoPackage));
        host.Document.Package.Model.Name = "Другое название";
        Assert.That(host.Document.Changed, Is.True);

        host.Answer = (_, buttons) => buttons.First(button => button.Title == "Отмена").Result;
        Assert.That(host.Window.TryClose(), Is.False);
        await host.WaitAsync(() => host.Messages.Count == 1);
        await host.LayoutAsync();
        Assert.That((host.Main.DocList.Count, host.Window.IsVisible), Is.EqualTo((1, true)));

        host.Answer = (_, buttons) => buttons.First(button => button.Title == "Нет").Result;
        Assert.That(host.Window.TryClose(), Is.False);
        await host.WaitAsync(() => !host.Window.IsVisible);
        Assert.That(host.Messages, Has.Count.EqualTo(2));
    }

    /// <summary>
    /// The field still has the focus when the user presses Cmd+Q, so its text is not in the package yet.
    /// </summary>
    [AvaloniaTest]
    public async Task TextBeingTyped_IsChange_WhenWindowIsClosed()
    {
        using var host = await TreeHost.StartAsync(TestEnvironment.CopyPackage(TestEnvironment.DemoPackage));
        var theme = host.Package.Rounds[0].Themes[0];
        theme.OwnerRound!.IsExpanded = theme.IsExpanded = true;
        await host.LayoutAsync(200);

        var field = host.GetView(theme).FindDescendant<TextBox>(box => box.Text == theme.Model.Name)!;
        await host.ClickAsync(host.GetPoint(field));
        field.SelectAll();
        host.Type("Фильмы");
        Assert.That((host.Focused, host.Document.Changed), Is.EqualTo(((IInputElement?)field, false)));

        host.App.Answer = (_, buttons) => buttons.First(button => button.Title == "Отмена").Result;
        Assert.That(host.App.Window.TryClose(), Is.False);
        await host.App.WaitAsync(() => host.App.Messages.Count == 1);
        Assert.That((host.App.Main.DocList.Count, theme.Model.Name), Is.EqualTo((1, "Фильмы")));
    }

    /// <summary>
    /// macOS animates zooming: the window gets new sizes first and only then learns that it has been zoomed.
    /// </summary>
    [AvaloniaTest]
    public async Task SizeOfZoomedWindow_DoesNotReplaceNormalSize()
    {
        using var host = await AppHost.StartAsync();

        Window Open()
        {
            var window = new Window { Width = 1000, Height = 700 };
            WindowPlacement.Attach(window);
            window.Show();
            return window;
        }

        var window = Open();
        window.Width = 820;
        window.Height = 640;
        window.Position = new PixelPoint(70, 50);
        await host.LayoutAsync();
        window.Close();

        window = Open();
        await host.LayoutAsync();

        foreach (var step in new[] { 1000, 1300, 1700 })
        {
            window.Width = step;
            window.Height = step / 2 + 200;
            window.Position = new PixelPoint((1700 - step) / 25, 25);
            await host.LayoutAsync();
        }

        window.WindowState = WindowState.Maximized;
        await host.LayoutAsync();
        window.Close();

        window = Open();
        Assert.That(window.WindowState, Is.EqualTo(WindowState.Maximized));
        Assert.That((window.Width, window.Height), Is.EqualTo((820d, 640d)));
        Assert.That(window.Position, Is.EqualTo(new PixelPoint(70, 50)));
        window.Close();
    }

    /// <summary>
    /// A click on the Dock icon must return a zoomed window as it was before minimizing.
    /// </summary>
    [AvaloniaTest]
    public async Task ZoomedWindow_StaysZoomed_AfterMinimizing()
    {
        using var host = await AppHost.StartAsync();
        var window = new Window { Width = 800, Height = 600 };
        var placement = WindowPlacement.Attach(window);
        window.Show();
        window.WindowState = WindowState.Normal;
        Assert.That(placement.VisibleState, Is.EqualTo(WindowState.Normal));

        window.WindowState = WindowState.Maximized;
        window.WindowState = WindowState.Minimized;
        await host.LayoutAsync();
        Assert.That(placement.VisibleState, Is.EqualTo(WindowState.Maximized));
        window.Close();

        window = new Window { Width = 800, Height = 600 };
        WindowPlacement.Attach(window);
        window.Show();
        Assert.That(window.WindowState, Is.EqualTo(WindowState.Maximized), "The window has been closed while it was minimized");
        window.Close();
    }
}
