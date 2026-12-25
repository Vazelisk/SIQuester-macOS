using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.VisualTree;
using NUnit.Framework;
using SIQuester.Mac.Controls;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Tools.Frames;
using SIQuester.Mac.Tools.Frames.Views;
using SIQuester.Mac.Views.Editors;
using SIQuester.Mac.Views.Tree;
using SIQuester.Model;
using SIQuester.ViewModel;
using System.Runtime.CompilerServices;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Closed packages must not stay in memory.
/// </summary>
internal sealed class MemoryTests
{
    [AvaloniaTest]
    [TestCase(ViewMode.TreeFull)]
    [TestCase(ViewMode.Flat)]
    public async Task ClosedPackage_IsReleased(ViewMode view)
    {
        using var host = await AppHost.StartAsync();
        AppSettings.Default.View = view;
        var documents = new List<WeakReference>();

        for (var i = 0; i < 3; i++)
        {
            documents.Add(await OpenAndCloseAsync(host));
        }

        for (var i = 0; i < 20 && documents.Any(document => document.IsAlive); i++)
        {
            await host.LayoutAsync(100);
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
        }

        Assert.That(documents.Select(document => document.IsAlive), Is.EqualTo(new[] { false, false, false }));
    }

    /// <summary>
    /// The tree is attached again every time when it is shown. Text fields of authors and sources must not be created again and stay in memory.
    /// </summary>
    [AvaloniaTest]
    public async Task ShownAgainTree_UsesTheSameFields()
    {
        using var host = await AppHost.StartAsync(TestEnvironment.CopyPackage(TestEnvironment.DemoPackage));
        var boxes = GetAuthorBoxes(host);
        Assert.That(boxes, Is.Not.Empty);

        AppSettings.Default.View = ViewMode.Flat;
        await host.LayoutAsync();
        AppSettings.Default.View = ViewMode.TreeFull;
        await host.LayoutAsync();
        Assert.That(GetAuthorBoxes(host), Is.EqualTo(boxes));
    }

    private static TextBox[] GetAuthorBoxes(AppHost host) =>
        [.. host.Window.GetVisualDescendants().OfType<TextListEditor>().SelectMany(editor => editor.GetVisualDescendants().OfType<TextBox>())];

    /// <summary>
    /// Entered answers are kept for the next wizard, but the page and the package which was active are not.
    /// </summary>
    [AvaloniaTest]
    public async Task ClosedWizard_DoesNotKeepPackage()
    {
        using var dialogs = new FakeWizardDialogs();
        using var host = await AppHost.StartAsync();
        var document = await OpenWizardAndCloseAsync(host);
        await WaitForReleaseAsync(host, document);
        Assert.That(document.IsAlive, Is.False);
        Assert.That((await host.OpenMediaWizardAsync()).ViewModel.CanRestoreLast, Is.True);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task<WeakReference> OpenWizardAndCloseAsync(AppHost host)
    {
        host.Main.Open.Execute(TestPackages.CreateSimple());
        await host.WaitAsync(() => host.Main.ActiveDocument != null);
        var document = host.Document;
        var (wizard, _) = await host.OpenMediaWizardAsync();
        wizard.Answers.SetList("Рио\nОлдбой");
        await host.LayoutAsync();
        await wizard.Close.ExecuteAsync(null);
        await document.Close.ExecuteAsync(null);
        await host.WaitAsync(() => host.Main.DocList.Count == 0);
        return new WeakReference(document);
    }

    /// <summary>
    /// A pressed frame is remembered because it can be dragged after that.
    /// </summary>
    [AvaloniaTest]
    public async Task ClickedFrame_DoesNotKeepPackage()
    {
        using var host = await AppHost.StartAsync();
        var document = await ClickFrameAndCloseAsync(host);
        await WaitForReleaseAsync(host, document);
        Assert.That(document.IsAlive, Is.False);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task<WeakReference> ClickFrameAndCloseAsync(AppHost host)
    {
        host.Main.Open.Execute(await TestImages.CreatePackageAsync(("1.png", TestPackages.Picture)));
        await host.WaitAsync(() => host.Main.ActiveDocument != null);
        var document = host.Document;
        NodeCommands.SetExpanded(document.Package, true, true);
        await host.LayoutAsync(500);

        host.Click(host.Window.GetVisualDescendants().OfType<ContentItemView>().First(view => view.IsEffectivelyVisible).Image!);
        await host.LayoutAsync();
        await document.Close.ExecuteAsync(null);
        await host.WaitAsync(() => host.Main.DocList.Count == 0);
        return new WeakReference(document);
    }

    private static async Task WaitForReleaseAsync(AppHost host, WeakReference reference)
    {
        for (var i = 0; i < 20 && reference.IsAlive; i++)
        {
            await host.LayoutAsync(100);
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
        }
    }

    [AvaloniaTest]
    public async Task ClosedFrameWindow_IsReleased()
    {
        using var host = await AppHost.StartAsync(TestPackages.CreateSimple());
        FrameGrabberWindow.EngineFactory = _ => new FakeFilmEngine();

        try
        {
            var window = await OpenAndCloseFramesAsync(host);

            for (var i = 0; i < 20 && window.IsAlive; i++)
            {
                await host.LayoutAsync(100);
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
            }

            Assert.That(window.IsAlive, Is.False);
        }
        finally
        {
            FrameGrabberWindow.EngineFactory = engines => engines;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task<WeakReference> OpenAndCloseFramesAsync(AppHost host)
    {
        FrameGrabber.Open(host.Document);
        await host.LayoutAsync(200);
        var window = host.Window.OwnedWindows.OfType<FrameGrabberWindow>().Single();
        window.Close();
        await host.LayoutAsync();
        return new WeakReference(window);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task<WeakReference> OpenAndCloseAsync(AppHost host)
    {
        host.Main.Open.Execute(TestEnvironment.CopyPackage(TestEnvironment.DemoPackage));
        await host.WaitAsync(() => host.Main.ActiveDocument != null);

        var document = host.Document;
        document.Navigate.Execute(document.Package.Rounds[0].Themes[0].Questions[1]);
        await host.LayoutAsync(700);

        for (var i = 0; i < 6; i++)
        {
            document.SideIndex = i;
            await host.LayoutAsync(100);
        }

        await document.Close.ExecuteAsync(null);
        await host.WaitAsync(() => host.Main.DocList.Count == 0);
        return new WeakReference(document);
    }
}
