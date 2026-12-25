using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using NUnit.Framework;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services.Spelling;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views.Spelling;
using SIQuester.Model;
using SkiaSharp;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Underlines of unknown words in a text field.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class SpellingFieldTests
{
    private AppHost _host = null!;
    private Window _window = null!;
    private StackPanel _panel = null!;

    [SetUp]
    public void SetUp() => FakeSpellingEngine.Install();

    [TearDown]
    public void TearDown() => FakeSpellingEngine.Uninstall();

    /// <summary>
    /// Shows a window with fields.
    /// </summary>
    private async Task<AppHost> StartAsync(params TextBox[] fields)
    {
        _host = await AppHost.StartAsync();
        await _host.WaitForDictionariesAsync();
        _panel = new StackPanel { Spacing = 20, Margin = new Thickness(20) };
        _panel.Children.AddRange(fields);
        _window = new Window { Width = 420, Height = 400, Content = _panel };
        TextOptions.SetTextRenderingMode(_window, TextRenderingMode.Antialias); // Smoothed letters must not have coloured edges
        _window.Show(_host.Window);
        await _host.LayoutAsync();
        return _host;
    }

    private static TextBox CreateField(string text = "", SpellingKind kind = SpellingKind.Text)
    {
        var box = new TextBox { Text = text, TextWrapping = TextWrapping.Wrap, AcceptsReturn = true, FontSize = 15 };
        SpellCheck.SetKind(box, kind);
        return box;
    }

    private async Task FocusAsync(TextBox box)
    {
        box.Focus();
        await _host.WaitForSpellingAsync();
    }

    private async Task PressAsync(Key key, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        _window.KeyPress(key, modifiers, PhysicalKey.None, null);
        _window.KeyRelease(key, modifiers, PhysicalKey.None, null);
        await _host.WaitForSpellingAsync();
    }

    private async Task TypeAsync(string text)
    {
        foreach (var letter in text)
        {
            _window.KeyTextInput(letter.ToString());
            await _host.LayoutAsync(1);
        }

        await _host.WaitForSpellingAsync();
    }

    private static string[] GetUnderlined(TextBox box) => SpellingHost.GetUnderlined(box);

    #region Geometry

    [AvaloniaTest]
    [TestCase(12, TextAlignment.Left)]
    [TestCase(15, TextAlignment.Center)]
    [TestCase(22, TextAlignment.Right)]
    [TestCase(40, TextAlignment.Left)]
    public async Task Underlines_AreUnderWords(int fontSize, TextAlignment alignment)
    {
        var box = CreateField("Добрый превет от коровы, малчик! И ещё филльм. This is my hoome");
        (box.FontSize, box.TextAlignment) = (fontSize, alignment);

        using var host = await StartAsync(box);
        await FocusAsync(box);
        Assert.That(GetUnderlined(box), Is.EqualTo(new[] { "превет", "малчик", "филльм", "hoome" }));

        var (presenter, layer) = (SpellingHost.GetPresenter(box), SpellingHost.GetLayer(box)!);
        Assert.That(presenter.TextLayout.TextLines, Has.Count.GreaterThan(1), "The text must be wrapped");

        foreach (var (line, word) in layer.GetLines().Zip(GetUnderlined(box)))
        {
            var place = presenter.TextLayout.HitTestTextRange(box.Text!.IndexOf(word, StringComparison.Ordinal), word.Length).Single();

            Assert.Multiple(() =>
            {
                Assert.That((line.Left, line.Right), Is.EqualTo((place.Left, place.Right)).Within(0.01), word);
                Assert.That(line.Y, Is.InRange(place.Top + place.Height * 0.75, place.Bottom), $"{word}: under the letters, but inside the line");
            });
        }
    }

    /// <summary>
    /// A word which is longer than the field is divided between lines.
    /// </summary>
    [AvaloniaTest]
    public async Task DividedWord_IsUnderlinedInBothLines()
    {
        var word = string.Concat(Enumerable.Repeat("длинноеслово", 4));
        FakeSpellingEngine.Install().UnknownWords.Add(word);
        var box = CreateField("А " + word);

        using var host = await StartAsync(box);
        await FocusAsync(box);
        Assert.That(GetUnderlined(box), Has.Length.GreaterThan(1));
        Assert.That(string.Concat(GetUnderlined(box)), Is.EqualTo(word));
    }

    [AvaloniaTest]
    public async Task Underlines_FollowText_WhenItIsScrolledAndResized()
    {
        var box = CreateField(string.Join("\n", Enumerable.Range(1, 200).Select(line => $"Строка {line}: превет")));
        box.Height = 100;

        using var host = await StartAsync(box);
        await FocusAsync(box);
        Assert.That(GetUnderlined(box), Has.Length.InRange(4, 12), "Only visible words are drawn");
        AssertPixels(box);

        box.FindDescendant<ScrollViewer>()!.Offset = new Vector(0, 1500);
        await host.LayoutAsync();
        Assert.That(GetUnderlined(box), Has.Length.InRange(4, 12));
        Assert.That(GetUnderlined(box), Is.All.EqualTo("превет"));
        AssertPixels(box);

        _window.Width = 200;
        await host.LayoutAsync();
        Assert.That(GetUnderlined(box), Is.All.EqualTo("превет"));
        AssertPixels(box);
    }

    /// <summary>
    /// A field with a fixed height can be lower than its text: then the text is moved up.
    /// </summary>
    [AvaloniaTest]
    [TestCase(VerticalAlignment.Top)]
    [TestCase(VerticalAlignment.Center)]
    [TestCase(VerticalAlignment.Bottom)]
    public async Task Underlines_AreRight_InLowField(VerticalAlignment alignment)
    {
        var box = CreateField("Добрый превет");
        (box.Height, box.MinHeight, box.VerticalContentAlignment, box.Padding, box.FontSize) = (30, 0, alignment, new Thickness(4, 0), 26);
        box.Classes.Add("inline");

        using var host = await StartAsync(box);
        await FocusAsync(box);
        Assert.That(GetUnderlined(box), Is.EqualTo(new[] { "превет" }));
        AssertPixels(box, alignment == VerticalAlignment.Top);
    }

    /// <summary>
    /// Checks real pixels of the window: they are red only under unknown words and only inside the field.
    /// </summary>
    /// <param name="box">Field.</param>
    /// <param name="isCut">The bottom of the text is outside of the field.</param>
    private void AssertPixels(TextBox box, bool isCut = false)
    {
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        using var frame = _window.CaptureRenderedFrame()!;
        var layer = SpellingHost.GetLayer(box)!;
        var field = new Rect(box.TranslatePoint(default, _window)!.Value, box.Bounds.Size);

        var places = layer.GetLines()
            .Select(line => new Rect(layer.TranslatePoint(new Point(line.Left, line.Y), _window)!.Value, new Size(line.Right - line.Left, 0)).Inflate(new Thickness(2, 3)))
            .ToArray();

        var red = GetRedPixels(frame);
        Assert.That(red, isCut ? Is.Empty : Is.Not.Empty, "Drawn pixels");
        Assert.That(red.Where(point => !field.Contains(point)), Is.Empty, "Underlines are outside of the field");
        Assert.That(red.Where(point => !places.Any(place => place.Contains(point))), Is.Empty, "Underlines are not under words");

        foreach (var place in places.Where(place => field.Deflate(4).Contains(place)))
        {
            Assert.That(red.Count(point => place.Contains(point)), Is.GreaterThan(place.Width / 2), $"There is no underline at {place}");
        }
    }

    private static List<Point> GetRedPixels(Bitmap frame)
    {
        using var stream = new MemoryStream();
        frame.Save(stream, PngBitmapEncoderOptions.Default);
        using var bitmap = SKBitmap.Decode(stream.ToArray());
        var result = new List<Point>();

        for (var y = 0; y < bitmap.Height; y++)
        {
            for (var x = 0; x < bitmap.Width; x++)
            {
                var color = bitmap.GetPixel(x, y);

                if (color.Red - Math.Max(color.Green, color.Blue) > 40)
                {
                    result.Add(new Point(x, y));
                }
            }
        }

        return result;
    }

    [AvaloniaTest]
    public async Task Underlines_AreVisible_InAllThemes()
    {
        var box = CreateField("Добрый превет, малчик!\nThis is my hoome.\nСтранный филльм про ведмедя и карова.");
        box.FontSize = 18;

        using var host = await StartAsync(box);
        await FocusAsync(box);
        box.CaretIndex = 0;

        foreach (var theme in new[] { ThemeOption.Light, ThemeOption.Dark, ThemeOption.DarkGray })
        {
            AppSettings.Default.Theme = theme;
            _window.SetRenderScaling(theme == ThemeOption.DarkGray ? 1 : 2);
            await host.ScreenshotAsync($"spelling-field-{theme}", _window);
            Assert.That(GetUnderlined(box), Has.Length.EqualTo(5), theme.ToString());
        }

        box.SelectAll();
        AppSettings.Default.Theme = ThemeOption.Light;
        await host.ScreenshotAsync("spelling-field-selected", _window);
    }

    #endregion

    #region Focus

    [AvaloniaTest]
    public async Task OnlyFocusedField_IsChecked()
    {
        var fields = new[] { CreateField("превет"), CreateField("малчик"), CreateField("Всё правильно"), CreateField("филльм", SpellingKind.None) };
        using var host = await StartAsync(fields);
        Assert.That(SpellCheck.Current, Is.Null);
        Assert.That(GetLayers(), Is.Empty);

        await FocusAsync(fields[0]);
        Assert.That(GetUnderlined(fields[0]), Is.EqualTo(new[] { "превет" }));

        await FocusAsync(fields[1]);
        Assert.That(GetUnderlined(fields[1]), Is.EqualTo(new[] { "малчик" }));
        Assert.That(GetLayers(), Has.Length.EqualTo(1), "The first field must be released");

        await FocusAsync(fields[2]);
        Assert.That(GetLayers(), Is.Empty, "Nothing is created for a correct text");

        fields[3].Focus();
        await host.LayoutAsync(400);
        Assert.That(SpellCheck.Current, Is.Null, "The kind of the text is not specified");

        await FocusAsync(fields[0]);
        _panel.Children.Remove(fields[0]);
        Assert.That(SpellCheck.Current, Is.Null, "The removed field must be released");

        UnderlineLayer[] GetLayers() => [.. _window.GetVisualDescendants().OfType<UnderlineLayer>()];
    }

    [AvaloniaTest]
    public async Task ReadOnlyField_IsNotChecked()
    {
        var box = CreateField("превет");
        box.IsReadOnly = true;
        using var host = await StartAsync(box);
        box.Focus();
        await host.LayoutAsync(100);
        Assert.That(SpellCheck.Current, Is.Null);
    }

    [AvaloniaTest]
    public async Task ContainerPassesKind_ToFields()
    {
        var box = new TextBox { Text = "Васья и малчик" };
        FakeSpellingEngine.Install().UnknownWords.Add("Васья");
        using var host = await StartAsync(box);
        SpellCheck.SetKind(_panel, SpellingKind.Title);
        await FocusAsync(box);
        Assert.That(GetUnderlined(box), Is.EqualTo(new[] { "малчик" }));
    }

    #endregion

    #region Typing

    [AvaloniaTest]
    public async Task WordBeingTyped_IsNotUnderlined()
    {
        var box = CreateField();
        using var host = await StartAsync(box);
        await FocusAsync(box);

        await TypeAsync("Это превет");
        Assert.That(SpellCheck.Current!.Mistakes, Has.Count.EqualTo(1));
        Assert.That(GetUnderlined(box), Is.Empty, "The word is not finished");

        await TypeAsync(" ");
        Assert.That(GetUnderlined(box), Is.EqualTo(new[] { "превет" }));

        await PressAsync(Key.Back);
        Assert.That(GetUnderlined(box), Is.Empty, "The user is going to continue the word");

        await PressAsync(Key.Home);
        Assert.That(GetUnderlined(box), Is.EqualTo(new[] { "превет" }), "The caret has left the word");

        await PressAsync(Key.End);
        Assert.That(GetUnderlined(box), Is.EqualTo(new[] { "превет" }), "The caret has come back, but nothing is being typed");

        await TypeAsync("ы");
        Assert.That(box.Text, Is.EqualTo("Это преветы"));
        Assert.That(GetUnderlined(box), Is.Empty, "The changed word is known");
    }

    [AvaloniaTest]
    public async Task Underlines_MoveTogetherWithWords()
    {
        var box = CreateField("превет малчик филльм");
        using var host = await StartAsync(box);
        await FocusAsync(box);
        box.CaretIndex = 7;

        // The new text is not checked yet
        _window.KeyTextInput("наш ");
        await host.LayoutAsync(1);
        Assert.That(SpellCheck.Current!.IsActive, Is.True);
        Assert.That(GetUnderlined(box), Is.EqualTo(new[] { "превет", "малчик", "филльм" }));

        box.CaretIndex = 14;
        _window.KeyTextInput("ь");
        await host.LayoutAsync(1);
        Assert.That(box.Text, Is.EqualTo("превет наш мальчик филльм"));
        Assert.That(GetUnderlined(box), Is.EqualTo(new[] { "превет", "филльм" }), "A changed word loses its underline at once");

        await host.WaitForSpellingAsync();
        Assert.That(GetUnderlined(box), Is.EqualTo(new[] { "превет", "филльм" }));
    }

    [TestCase("аб вг де", "аб Xвг де", "0 4 7")]
    [TestCase("аб вг де", "аб де", "0 3")]
    [TestCase("аб вг де", "", "")]
    [TestCase("аб вг де", "аб вг де и ещё", "0 3 6")]
    [TestCase("аб вг де", "Новый текст", "")]
    [TestCase("аб вг де", "аб в де", "0 5")]
    public void Mistakes_AreMoved(string oldText, string newText, string expected)
    {
        SpellingMistake[] mistakes = [new(0, 2, "аб", "ru"), new(3, 2, "вг", "ru"), new(6, 2, "де", "ru")];
        var result = FieldSpelling.MoveMistakes(mistakes, oldText, newText).ToArray();
        Assert.That(string.Join(" ", result.Select(mistake => mistake.Start)), Is.EqualTo(expected));
        Assert.That(result.All(mistake => newText.Substring(mistake.Start, mistake.Length) == mistake.Word), Is.True);
    }

    [AvaloniaTest]
    public async Task Setting_IsAppliedAtOnce()
    {
        var box = CreateField("превет");
        using var host = await StartAsync(box);
        await FocusAsync(box);
        Assert.That(GetUnderlined(box), Is.EqualTo(new[] { "превет" }));

        AppSettings.Default.SpellChecking = false;
        await host.LayoutAsync();
        Assert.That(GetUnderlined(box), Is.Empty);

        AppSettings.Default.SpellChecking = true;
        await host.LayoutAsync();
        Assert.That(GetUnderlined(box), Is.EqualTo(new[] { "превет" }));

        SpellingHost.Spelling.Ignore("превет");
        await host.LayoutAsync();
        Assert.That(GetUnderlined(box), Is.Empty);
    }

    #endregion
}
