using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.VisualTree;
using NUnit.Framework;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Tools.Frames;
using SIQuester.Mac.Tools.Frames.Views;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Requirements which are common for all tool windows, checked with long names and the minimum size.
/// </summary>
[SetUICulture("ru-RU")]
internal class FrameGrabberLayoutTests
{
    private const string LongText = "очень длинное название, которое не помещается ни в одну строку даже самого широкого окна программы";

    /// <summary>
    /// Suffix for names of screenshots.
    /// </summary>
    protected virtual string Suffix => "";

    [AvaloniaTest]
    public async Task Elements_AreNotCut_WhenWindowIsSmall()
    {
        using var host = await FrameGrabberHost.StartAsync(await ToolWindows.CreateLongPackageAsync(), 820, 560);
        host.Engine.KnowsMkv = false;

        async Task checkAsync(string name)
        {
            await host.App.LayoutAsync();
            await host.ScreenshotAsync($"min-{name}{Suffix}");

            Assert.Multiple(() =>
            {
                CheckControls(host.Window, name);
                CheckNames(host.Window, name);
                CheckStability(host.Window, name);
                PageLayout.AssertNothingIsCut(host.Window);
            });
        }

        await checkAsync("empty");

        await host.DropAsync(FrameGrabberHost.CreateFilms([.. Enumerable.Range(1, 3).Select(index => $"Фильм {index}, {LongText}.mp4"), $"Фильм 4, {LongText}.mkv"]));
        await host.WaitAsync();
        await checkAsync("list");

        host.Press(Key.Right);
        host.ViewModel.Target.Selected = host.ViewModel.Target.Options.First(option => option.Kind == FrameTargetKind.Theme);
        await checkAsync("list-theme");

        host.Press(Key.Enter);
        await host.WaitAsync();
        host.Press(Key.D1);
        await host.WaitAsync();
        await checkAsync("film");

        host.ViewModel.SetDocument(host.Document, host.Document.Package.Rounds[0].Themes[0].Questions[0]);
        await checkAsync("film-question");

        host.PressCommand(Key.Enter);
        await host.WaitAsync();
        await checkAsync("film-added");

        host.ViewModel.CurrentFilm = host.ViewModel.Films[3];
        await host.WaitAsync();
        await checkAsync("film-unknown-format");
    }

    private static Rect GetBounds(Visual visual, Window window) => new(visual.TranslatePoint(default, window)!.Value, visual.Bounds.Size);

    private static string Describe(Control control) => $"{control.GetType().Name} {control.Name} \"{(control as TextBlock)?.Text ?? control.FindDescendant<TextBlock>()?.Text}\"";

    /// <summary>
    /// Finds controls except the ones which can be scrolled and the ones which are shown over pictures.
    /// </summary>
    private static IEnumerable<T> GetFixed<T>(Window window) where T : Control => window.GetVisualDescendants()
        .OfType<T>()
        .Where(control => control.IsEffectivelyVisible && control.TemplatedParent == null && !control.GetVisualAncestors().Any(ancestor => ancestor is ScrollViewer or ListBox or PosterView || ancestor is Border { Name: "enlarged" }));

    /// <summary>
    /// Buttons, fields and texts must be completely visible and must not cover each other.
    /// </summary>
    private static void CheckControls(Window window, string step)
    {
        var controls = GetFixed<Control>(window)
            .Where(control => control is Button or TextBox or ComboBox or CheckBox || control is TextBlock { Text.Length: > 0 } && control.FindAncestor<Button>() == null && control.FindAncestor<ComboBox>() == null && control.FindAncestor<CheckBox>() == null)
            .Select(control => (Control: control, Bounds: GetBounds(control, window)))
            .ToArray();

        foreach (var (control, bounds) in controls)
        {
            Assert.That(new Rect(window.ClientSize).Contains(bounds), Is.True, $"{step}: {Describe(control)} is outside of the window: {bounds}");

            foreach (var other in controls.Where(other => other.Control != control && other.Bounds.Deflate(1).Intersects(bounds.Deflate(1))))
            {
                Assert.Fail($"{step}: {Describe(control)} {bounds} covers {Describe(other.Control)} {other.Bounds}");
            }
        }
    }

    /// <summary>
    /// VoiceOver reads names of controls and rows.
    /// </summary>
    private static void CheckNames(Window window, string step)
    {
        foreach (var control in window.GetVisualDescendants().OfType<Control>())
        {
            if (control is Button or TextBox or ComboBox or ListBoxItem or CheckBox && control.TemplatedParent is null or ItemsControl && control.IsEffectivelyVisible)
            {
                var name = ControlAutomationPeer.CreatePeerForElement(control).GetName();
                Assert.That(name, Is.Not.Null.And.Not.Empty.And.Not.Contain(nameof(SIQuester)).And.Not.Contain(nameof(Avalonia)), $"{step}: {Describe(control)} has no name");
            }
        }
    }

    /// <summary>
    /// Elements must be in the same places as if the whole window has been laid out again.
    /// </summary>
    private static void CheckStability(Window window, string step)
    {
        var controls = GetFixed<Control>(window).ToDictionary(control => control, control => GetBounds(control, window));

        foreach (var control in window.GetVisualDescendants().OfType<Layoutable>())
        {
            control.InvalidateMeasure();
        }

        window.UpdateLayout();

        foreach (var (control, bounds) in controls)
        {
            Assert.That(GetBounds(control, window), Is.EqualTo(bounds), $"{step}: {Describe(control)} has been left in a wrong place");
        }
    }
}

/// <summary>
/// The same with the English interface.
/// </summary>
[SetUICulture("en-US")]
internal sealed class FrameGrabberEnglishLayoutTests : FrameGrabberLayoutTests
{
    protected override string Suffix => "-en";
}
