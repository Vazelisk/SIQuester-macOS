using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using NUnit.Framework;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views.Workspaces.TextImport;
using SIQuester.Model;
using SkiaSharp;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Texts and icons can be seen on every background and in all themes.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class ReadabilityTests
{
    [AvaloniaTest]
    public async Task Palette_IsReadable([Values] ThemeOption theme)
    {
        using var host = await AppHost.StartAsync();
        AppSettings.Default.Theme = theme;
        await host.LayoutAsync();

        string[] backgrounds = ["WindowBackgroundBrush", "ActiveNodeBrush", "EditPanelBrush", "SidebarBackgroundBrush", "MediaCardBrush", "ContentItemBrush", "InputBackgroundBrush"];
        var problems = new List<string>();

        void check(double minimum, string[] backgrounds, params string[] keys)
        {
            foreach (var (key, background) in keys.SelectMany(key => backgrounds.Select(background => (key, background))))
            {
                var contrast = Contrast.Get(host.Window.GetThemeColor(key), host.Window.GetThemeColor(background));

                if (contrast < minimum)
                {
                    problems.Add($"{key} on {background}: {contrast:0.0}");
                }
            }
        }

        check(Contrast.Text, backgrounds, "WindowForegroundBrush", "SecondaryForegroundBrush", "LinkBrush", "WarningTextBrush");
        check(Contrast.Text, ["WrongAnswerBrush", "FilledBadgeBrush"], "LinkBrush");
        check(Contrast.Icon, backgrounds, "WarningBrush", "ErrorBrush", "SuccessBrush", "IconBrush", "IconRemoveBrush", "IconMoveBrush");
        Assert.That(problems, Is.Empty);
        Assert.That(Contrast.Get(Colors.White, host.Window.GetThemeColor("AccentFillBrush")), Is.GreaterThanOrEqualTo(Contrast.Text), "White numbers of frames");
    }

    [AvaloniaTest]
    public async Task MainButton_IsReadable_UnderThePointer([Values] ThemeOption theme)
    {
        using var host = await AppHost.StartAsync();
        AppSettings.Default.Theme = theme;
        host.Main.New.Execute(null);
        await host.LayoutAsync(400);
        var button = host.Window.FindDescendant<Button>(item => item.Name == "createButton")!;
        var presenter = button.FindDescendant<ContentPresenter>()!;
        Assert.That(Contrast.Get(presenter.Foreground, presenter.Background), Is.GreaterThanOrEqualTo(Contrast.Text));

        host.Window.MouseMove(new TestUser(host).GetPoint(button));
        await host.LayoutAsync(400);
        await host.ScreenshotAsync($"main-button-{theme}");
        Assert.That(button.IsPointerOver);
        Assert.That(Contrast.Get(presenter.Foreground, presenter.Background), Is.GreaterThanOrEqualTo(Contrast.Text));
    }

    [AvaloniaTest]
    public async Task Fields_LookTheSame_Everywhere([Values] ThemeOption theme)
    {
        using var host = await AppHost.StartAsync(TestEnvironment.CopyPackage(TestEnvironment.DemoPackage));
        AppSettings.Default.Theme = theme;
        await host.LayoutAsync();
        var border = host.Window.FindDescendant<TextBox>(box => box.Name == "searchBox")!.GetVisualDescendants().OfType<Border>().First(item => item.Name == "PART_BorderElement");

        // Fields of pages, of the tree and of the tile panel have this colour
        Assert.That(((ISolidColorBrush)border.BorderBrush!).Color, Is.EqualTo(host.Window.GetThemeColor("InputBorderBrush")));
        Assert.That(host.Window.GetThemeColor("ComboBoxBorderBrush"), Is.EqualTo(host.Window.GetThemeColor("InputBorderBrush")));
    }

    [AvaloniaTest]
    public async Task HintsOfEmptyFields_AreReadable([Values] ThemeOption theme)
    {
        // The language and the publisher are not set
        using var tree = await TreeHost.StartAsync(TestPackages.CreateSimple());
        AppSettings.Default.Theme = theme;
        await tree.LayoutAsync(300);
        await tree.ScreenshotAsync($"hints-{theme}");

        var background = tree.App.Window.GetThemeColor("InputBackgroundBrush");
        var hints = tree.App.Window.GetVisualDescendants().OfType<TextBlock>().Where(text => text is { Text: "не указан", IsEffectivelyVisible: true }).ToArray();
        Assert.That(hints, Has.Length.EqualTo(2));

        foreach (var hint in hints)
        {
            var colour = ((ISolidColorBrush)hint.Foreground!).Color;
            Assert.That(Contrast.Get(Color.FromArgb((byte)(colour.A * hint.Opacity), colour.R, colour.G, colour.B), background), Is.GreaterThanOrEqualTo(Contrast.Text));
        }
    }

    [AvaloniaTest]
    public async Task ColoursOfUnreadText_DoNotCoverEachOther()
    {
        using var page = await ImportTextPage.OpenAsync();
        AppSettings.Default.Theme = ThemeOption.DarkGray;
        await page.StartAsync(ImportTextPage.TextWithProblems);
        await page.ClickAsync("autoButton");
        await page.ClickAsync("goButton");
        await page.Host.ScreenshotAsync("import-colours");

        // The colour of the read text is under the colours of found objects
        var highlights = ((HighlightedTextBox)page.FragmentBox).Highlights!;
        var parts = TextHighlight.GetVisibleParts(highlights).OrderBy(part => part.Start).ToArray();
        Assert.That(parts, Has.Length.GreaterThan(2));
        Assert.That((parts[0].Start, parts[^1].Start + parts[^1].Length), Is.EqualTo((highlights[0].Start, highlights[0].Start + highlights[0].Length)), "The whole read text is coloured");

        for (var i = 1; i < parts.Length; i++)
        {
            Assert.That(parts[i].Start, Is.EqualTo(parts[i - 1].Start + parts[i - 1].Length));
        }
    }

    /// <summary>
    /// The application draws these colours itself, so it must draw them again when the theme is changed.
    /// </summary>
    [AvaloniaTest]
    public async Task ColoursOfUnreadText_FollowTheme()
    {
        using var page = await ImportTextPage.OpenAsync();
        await page.StartAsync(ImportTextPage.TextWithProblems);
        await page.ClickAsync("autoButton");
        await page.ClickAsync("goButton");
        AppSettings.Default.Theme = ThemeOption.Dark;
        await page.Host.LayoutAsync(300);
        var colour = GetColour((HighlightedTextBox)page.FragmentBox);
        page.FragmentBox.GetVisualDescendants().OfType<Control>().ToList().ForEach(control => control.InvalidateVisual());
        await page.Host.LayoutAsync(300);
        Assert.That(colour, Is.EqualTo(GetColour((HighlightedTextBox)page.FragmentBox)));
    }

    /// <summary>
    /// Gets the colour which is really drawn above letters of the first coloured part.
    /// </summary>
    private static SKColor GetColour(HighlightedTextBox box)
    {
        var window = TopLevel.GetTopLevel(box)!;
        var presenter = box.FindDescendant<TextPresenter>()!;
        var place = TextHighlight.GetVisibleParts(box.Highlights!).SelectMany(part => presenter.TextLayout.HitTestTextRange(part.Start, part.Length)).First(rect => rect.Width > 8);
        var point = presenter.TranslatePoint(new Point(place.Center.X, place.Top + 1), window)!.Value;

        using var frame = window.CaptureRenderedFrame()!;
        using var stream = new MemoryStream();
        frame.Save(stream, PngBitmapEncoderOptions.Default);
        using var bitmap = SKBitmap.Decode(stream.ToArray());
        return bitmap.GetPixel((int)point.X, (int)point.Y);
    }

    [AvaloniaTest]
    public async Task ControlsOfSelectedQuestion_CanBeSeen([Values] ThemeOption theme)
    {
        using var tree = await TreeHost.StartAsync(TestEnvironment.CopyPackage(TestEnvironment.DemoPackage));
        AppSettings.Default.Theme = theme;
        var question = tree.Package.Rounds[0].Themes[2].Questions[0];
        question.OwnerTheme!.IsExpanded = true;
        question.IsExpanded = true;
        tree.Document.Navigate.Execute(question);
        await tree.LayoutAsync(500);

        var letter = tree.GetView(question).GetVisualDescendants().OfType<ToggleButton>().Single(button => button.Classes.Contains("letter") && button.IsChecked == true);
        var presenter = letter.FindDescendant<ContentPresenter>()!;
        var background = Contrast.Mix(((ISolidColorBrush)presenter.Background!).Color, letter.GetThemeColor("ActiveNodeBrush"));
        Assert.That(Contrast.Get(((ISolidColorBrush)presenter.Foreground!).Color, background), Is.GreaterThanOrEqualTo(Contrast.Text), "Letter of the right option");

        var add = tree.GetView(question).GetVisualDescendants().OfType<Button>().First(button => ToolTip.GetTip(button) as string == "Добавить в вопрос");
        var colour = letter.GetThemeColor("IconAddBrush");
        Assert.That(Contrast.Get(Color.FromArgb((byte)(255 * add.Opacity), colour.R, colour.G, colour.B), letter.GetThemeColor("ActiveNodeBrush")), Is.GreaterThanOrEqualTo(Contrast.Icon), "Button which adds content");
    }
}
