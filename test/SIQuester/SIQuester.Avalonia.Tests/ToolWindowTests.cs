using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.VisualTree;
using NUnit.Framework;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Tools.Bulk;
using SIQuester.Mac.Tools.MediaOptimizer;
using SIQuester.Mac.Tools.Replace;
using SIQuester.Mac.Tools.Validation;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Layout of tool windows with long texts and the minimum size.
/// </summary>
[SetUICulture("ru-RU")]
internal class ToolWindowLayoutTests
{
    /// <summary>
    /// Suffix for names of screenshots.
    /// </summary>
    protected virtual string Suffix => "";

    private static (string Name, Func<Task> Action) Step(string name, Action action) => (name, () =>
    {
        action();
        return Task.CompletedTask;
    });

    /// <summary>
    /// Gets actions which change the appearance of the window. They are executed one after another.
    /// </summary>
    private static (string Name, Func<Task> Action)[] GetSteps(ToolWindow window) => window.DataContext switch
    {
        BulkEditViewModel viewModel =>
        [
            Step("filter", () =>
            {
                viewModel.Table.Round = viewModel.Table.Rounds[1];
                viewModel.Table.Theme = viewModel.Table.Themes[2];
            }),
            Step("error", () =>
            {
                viewModel.Options.IsPriceEnabled = true;
                viewModel.Options.PriceMode = 1;
                viewModel.Options.PriceFactor = "два";
            }),
            Step("preview", () =>
            {
                viewModel.Options.PriceFactor = "20";
                viewModel.Options.IsOptionsEnabled = viewModel.Options.IsThemeNamesEnabled = viewModel.Options.IsDurationEnabled = true;
            }),
            ("result", viewModel.ApplyAsync),
            Step("undo", viewModel.Undo),
            Step("options", () => ShowAllOptions(viewModel.Options, 0)),
            Step("options-1", () => ShowAllOptions(viewModel.Options, 1)),
            Step("options-2", () => ShowAllOptions(viewModel.Options, 2))
        ],
        ValidationViewModel viewModel =>
        [
            Step("severity", () => viewModel.Grouping = 1),
            Step("fixed", viewModel.FixAll),
            Step("file", () => viewModel.ShowFile(viewModel.Document.Path)),
            Step("damaged", () => viewModel.ShowFile(TestImages.Save("package.siq", [1, 2, 3]))),
            Step("document", () => viewModel.ShowDocument(viewModel.Document)),
            Step("nothing", () => viewModel.FilterText = "нет такого текста")
        ],
        ReplaceViewModel viewModel =>
        [
            Step("found", () => (viewModel.Query, viewModel.Replacement) = ("текст, который не помещается", "совсем другой текст, который тоже не помещается ни в одну строку этого окна")),
            ("replaced", viewModel.ReplaceAllAsync),
            Step("error", () => (viewModel.Query, viewModel.IsRegex) = ("регулярное выражение без закрывающей скобки (", true)),
            Step("again", () => (viewModel.Query, viewModel.IsRegex) = ("текст", false))
        ],
        MediaOptimizerViewModel viewModel =>
        [
            Step("duplicates", () => ((MediaOptimizerWindow)window).tabs.SelectedIndex = 1),
            Step("unused", () => ((MediaOptimizerWindow)window).tabs.SelectedIndex = 2),
            Step("applied", viewModel.Apply),
            Step("images", () => ((MediaOptimizerWindow)window).tabs.SelectedIndex = 0),
            Step("options", () => viewModel.MaxSize = 200)
        ],
        _ => []
    };

    /// <summary>
    /// Shows parameters of all operations.
    /// </summary>
    /// <param name="options">Options.</param>
    /// <param name="mode">Index of the variant which is selected for every operation.</param>
    private static void ShowAllOptions(BulkEditOptions options, int mode)
    {
        options.IsOrderEnabled = options.IsPriceEnabled = options.IsQuestionTypeEnabled = options.IsDurationEnabled = options.IsWaitEnabled = true;
        options.IsPlacementEnabled = options.IsAnswerTypeEnabled = options.IsOptionsEnabled = options.IsAnswerTimeEnabled = true;
        options.IsCleanupEnabled = options.IsThemeNamesEnabled = options.IsRoundNamesEnabled = options.IsRoundTypeEnabled = true;

        options.PriceMode = options.DurationMode = options.PlacementMode = mode;
        options.OrderMode = options.WaitMode = options.OptionsMode = options.AnswerTimeMode = Math.Min(mode, 1);

        foreach (var field in options.InfoFields)
        {
            (field.IsEnabled, field.Action, field.Text) = (true, Math.Min(mode, 1), "Текст");
        }
    }

    [AvaloniaTest]
    public async Task Elements_AreNotCut_WhenWindowIsSmall([Values] ToolKind kind)
    {
        using var host = await AppHost.StartAsync(await ToolWindows.CreateLongPackageAsync());
        var window = await ToolWindows.OpenAsync(host, kind);
        (window.Width, window.Height) = (window.MinWidth, window.MinHeight);

        foreach (var (name, action) in GetSteps(window).Prepend(Step("start", () => { })))
        {
            await action();
            await ToolWindows.WaitAsync(host, window);
            await host.ScreenshotAsync($"min-{kind}-{name}{Suffix}", window);

            Assert.Multiple(() =>
            {
                CheckControls(window, name);
                CheckTexts(window, name);
                CheckStability(window, name);
                CheckNames(window, name);
            });
        }

        window.Close();
    }

    private static Rect GetBounds(Visual visual, ToolWindow window) => new(visual.TranslatePoint(default, window)!.Value, visual.Bounds.Size);

    private static string Describe(Control control) => $"{control.GetType().Name} {control.Name} \"{(control as TextBlock)?.Text ?? control.FindDescendant<TextBlock>()?.Text}\"";

    /// <summary>
    /// Finds controls of the window except rows of lists and options which can be scrolled.
    /// </summary>
    private static IEnumerable<T> GetFixed<T>(ToolWindow window) where T : Control => window.GetVisualDescendants()
        .OfType<T>()
        .Where(control => control.IsEffectivelyVisible && control.TemplatedParent == null && !control.GetVisualAncestors().Any(ancestor => ancestor is ScrollViewer or ListBox));

    /// <summary>
    /// Buttons and fields must be completely visible and must not cover each other.
    /// </summary>
    private static void CheckControls(ToolWindow window, string step)
    {
        var controls = GetFixed<Control>(window)
            .Where(control => control is Button or TextBox or ComboBox || control is TextBlock { Text.Length: > 0 } && control.FindAncestor<Button>() == null && control.FindAncestor<ComboBox>() == null)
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

        // Lists and options are scrolled only vertically
        foreach (var control in window.GetVisualDescendants().OfType<Control>().Where(control => control is Button or TextBox or ComboBox or TextBlock && control.IsEffectivelyVisible))
        {
            if (control.TemplatedParent == null && control.FindAncestor<ScrollViewer>() is { TemplatedParent: null or ListBox } viewer)
            {
                var (bounds, area) = (GetBounds(control, window), GetBounds(viewer, window));
                Assert.That((bounds.X >= area.X, bounds.Right <= area.Right), Is.EqualTo((true, true)), $"{step}: {Describe(control)} is outside of the list: {bounds}");
            }
        }
    }

    /// <summary>
    /// Long texts must be wrapped or end with an ellipsis.
    /// </summary>
    private static void CheckTexts(ToolWindow window, string step)
    {
        foreach (var text in window.GetVisualDescendants().OfType<TextBlock>().Where(text => text.IsEffectivelyVisible && text.FindAncestor<TabItem>() == null))
        {
            Assert.That(text.TextLayout.Width, Is.LessThanOrEqualTo(text.Bounds.Width + 1), $"{step}: {Describe(text)} is cut horizontally");
            Assert.That(text.TextLayout.Height, Is.LessThanOrEqualTo(text.Bounds.Height + 1), $"{step}: {Describe(text)} is cut vertically");
        }
    }

    /// <summary>
    /// VoiceOver reads names of controls and rows.
    /// </summary>
    private static void CheckNames(ToolWindow window, string step)
    {
        foreach (var control in window.GetVisualDescendants().OfType<Control>())
        {
            if (control is Button or TextBox or ComboBox or ListBoxItem or TabItem && control.TemplatedParent is null or ItemsControl && control.IsEffectivelyVisible)
            {
                var name = ControlAutomationPeer.CreatePeerForElement(control).GetName();
                Assert.That(name, Is.Not.Null.And.Not.Empty.And.Not.Contain(nameof(SIQuester)), $"{step}: {Describe(control)} has no name");
            }
        }
    }

    /// <summary>
    /// Elements must be in the same places as if the whole window has been laid out again.
    /// </summary>
    private static void CheckStability(ToolWindow window, string step)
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
internal sealed class ToolWindowEnglishLayoutTests : ToolWindowLayoutTests
{
    protected override string Suffix => "-en";
}

/// <summary>
/// Common behaviour of tool windows.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class ToolWindowTests
{
    private const RawInputModifiers Command = RawInputModifiers.Control;

    [AvaloniaTest]
    public async Task Window_IsClosed_ByShortcuts([Values] ToolKind kind)
    {
        using var host = await AppHost.StartAsync(TestPackages.CreateSimple());

        var window = await ToolWindows.OpenAsync(host, kind);
        ToolInput.Press(window, Key.W, Command);
        Assert.That((window.IsVisible, host.Main.DocList.Count), Is.EqualTo((false, 1)), "Cmd+W closes only the tool window");

        window = await ToolWindows.OpenAsync(host, kind);
        ToolInput.Press(window, Key.Escape);
        Assert.That(window.IsVisible, Is.False);
    }

    [AvaloniaTest]
    public async Task Escape_FirstCancelsEditing()
    {
        using var host = await AppHost.StartAsync(TestPackages.CreateSimple());
        var window = (MediaOptimizerWindow)await ToolWindows.OpenAsync(host, ToolKind.MediaOptimizer);

        window.quality.Focus();
        window.quality.SelectAll();
        window.KeyTextInput("50");
        ToolInput.Press(window, Key.Escape);
        Assert.That((window.IsVisible, window.quality.Text), Is.EqualTo((true, "85")), "The typed number is reverted, the window stays open");

        window.sortMode.IsDropDownOpen = true;
        await host.LayoutAsync();
        ToolInput.Press(window, Key.Escape);
        Assert.That((window.IsVisible, window.sortMode.IsDropDownOpen), Is.EqualTo((true, false)));

        ToolInput.Press(window, Key.Escape);
        Assert.That(window.IsVisible, Is.False);
    }

    [AvaloniaTest]
    public async Task WindowsWithNavigation_AreShownBesideDocument([Values(ToolKind.Validation, ToolKind.Replace)] ToolKind kind)
    {
        using var host = await AppHost.StartAsync(TestPackages.CreateSimple());
        var window = await ToolWindows.OpenAsync(host, kind);
        var (owner, area) = (host.Window, window.Screens.ScreenFromWindow(window)!.WorkingArea);
        var bounds = new PixelRect(window.Position, PixelSize.FromSize(window.ClientSize, window.DesktopScaling));

        Assert.That(bounds.X, Is.GreaterThan(owner.Position.X + owner.ClientSize.Width * 0.6), "The left part of the document with its tree must be visible");
        Assert.That(bounds.Y, Is.GreaterThan(owner.Position.Y + 100), "Tabs and the toolbar must be accessible");
        Assert.That((bounds.Right <= area.Right, bounds.Bottom <= area.Bottom), Is.EqualTo((true, true)), $"{bounds} is outside of the screen");
        window.Close();

        // There is enough free space on the screen
        (owner.Width, owner.Position) = (900, new PixelPoint(0, 0));
        await host.LayoutAsync();
        window = await ToolWindows.OpenAsync(host, kind);
        Assert.That(window.Position.X, Is.EqualTo(900));
        window.Close();
    }

    [AvaloniaTest]
    public async Task Window_IsNotLargerThanScreen([Values] ToolKind kind)
    {
        using var host = await AppHost.StartAsync(TestPackages.CreateSimple());
        var area = host.Window.Screens.Primary!.WorkingArea;

        // The main window is in the corner of the screen
        host.Window.Position = new PixelPoint(area.Right - 300, area.Bottom - 200);
        var window = await ToolWindows.OpenAsync(host, kind);

        Assert.That(window.ClientSize.Width, Is.LessThanOrEqualTo(area.Width));
        Assert.That(window.Position.Y + window.ClientSize.Height, Is.LessThanOrEqualTo(area.Bottom));
        window.Close();
    }

    [AvaloniaTest]
    public async Task Shortcuts_AreProcessed_WithoutMenu()
    {
        using var host = await AppHost.StartAsync(await TestImages.CreatePackageAsync(("1.png", TestPackages.Picture), ("unused.png", TestPackages.Picture)));
        var document = host.Document;
        var window = (ValidationWindow)await ToolWindows.OpenAsync(host, ToolKind.Validation);
        var viewModel = (ValidationViewModel)window.DataContext!;

        ToolInput.Click(window, window.fixAllButton);
        Assert.That((document.Images.Files.Count, viewModel.CanUndo), Is.EqualTo((1, true)));
        Assert.That(viewModel.ResultText, Does.StartWith("Исправлено: "));

        ToolInput.Press(window, Key.Z, Command);
        Assert.That((document.Images.Files.Count, viewModel.CanUndo), Is.EqualTo((2, false)));
        ToolInput.Press(window, Key.Z, Command);
        Assert.That(document.Images.Files, Has.Count.EqualTo(2), "Changes made before opening of the window are not reverted by it");
        ToolInput.Press(window, Key.Z, Command | RawInputModifiers.Shift);
        Assert.That((document.Images.Files.Count, viewModel.CanUndo), Is.EqualTo((1, true)));

        ToolInput.Press(window, Key.F, Command);
        Assert.That(window.filter.IsFocused, Is.True);

        Assert.That(document.Changed, Is.True);
        ToolInput.Press(window, Key.S, Command);
        await host.WaitAsync(() => !document.Changed && !document.IsSaving);
        window.Close();
    }

    [AvaloniaTest]
    public async Task Undo_IsNotOffered_AfterOtherChanges()
    {
        using var host = await AppHost.StartAsync(TestPackages.CreateSimple());
        var document = host.Document;
        var window = (ReplaceWindow)await ToolWindows.OpenAsync(host, ToolKind.Replace);
        var viewModel = (ReplaceViewModel)window.DataContext!;
        (viewModel.Query, viewModel.Replacement) = ("R1T1Q1", "Первый");
        await viewModel.ReplaceAllAsync();
        Assert.That((viewModel.CanUndo, viewModel.ResultText), Is.EqualTo((true, "Заменено: 1")));

        document.Package.Model.Name = "Другое имя";
        Assert.That((viewModel.CanUndo, viewModel.ResultText), Is.EqualTo((false, "")));
        viewModel.Undo();
        Assert.That(document.Package.Model.Name, Is.EqualTo("Другое имя"), "The change made in the main window must not be reverted");
        window.Close();
    }
}
