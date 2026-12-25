using Avalonia.Platform;
using SkiaSharp;
using System.Collections.Concurrent;
using System.Text;

namespace SIQuester.Mac.Services.Export;

/// <summary>
/// Font for exported documents. Characters which it does not contain (emoji, hieroglyphs etc.) are taken from other system fonts.
/// </summary>
/// <remarks>
/// Does not use controls, so documents can be created in any thread.
/// </remarks>
internal sealed class TextFont : IDisposable
{
    /// <summary>
    /// Font of exported documents in the original editor. It is a part of macOS and Windows.
    /// </summary>
    public const string DocumentFamily = "Times New Roman";

    /// <summary>
    /// Embedded font of the application. Used for pictures and when the document font is not installed.
    /// </summary>
    public const string EmbeddedFamily = "Inter";

    private const string EmbeddedFontFolder = "avares://Avalonia.Fonts.Inter/Assets/";

    private static readonly ConcurrentDictionary<(string family, bool isBold), SKTypeface> Typefaces = new();
    private static readonly ConcurrentDictionary<(int codePoint, bool isBold), SKTypeface?> FallbackTypefaces = new();

    private readonly Dictionary<SKTypeface, SKFont> _fonts = [];
    private readonly SKTypeface _typeface;
    private readonly SKFont _font;
    private readonly bool _isBold;

    public TextFont(string family, float size, bool isBold = false)
    {
        _isBold = isBold;
        _typeface = Typefaces.GetOrAdd((family, isBold), static key => GetTypeface(key.family, key.isBold));
        _font = GetFont(_typeface, size);
        Size = size;
    }

    /// <summary>
    /// Font size.
    /// </summary>
    public float Size { get; }

    /// <summary>
    /// Distance between lines.
    /// </summary>
    public float LineHeight => _font.Spacing;

    /// <summary>
    /// Distance from the top of a line to its base line.
    /// </summary>
    public float Ascent => -_font.Metrics.Ascent;

    private static SKTypeface GetTypeface(string family, bool isBold)
    {
        if (family != EmbeddedFamily
            && SKFontManager.Default.MatchFamily(family, isBold ? SKFontStyle.Bold : SKFontStyle.Normal) is { } typeface
            && typeface.FamilyName.Equals(family, StringComparison.OrdinalIgnoreCase))
        {
            return typeface;
        }

        using var stream = AssetLoader.Open(new Uri($"{EmbeddedFontFolder}Inter-{(isBold ? "Bold" : "Regular")}.ttf"));
        return SKTypeface.FromStream(stream) ?? SKTypeface.Default;
    }

    private SKFont GetFont(SKTypeface typeface, float size)
    {
        if (!_fonts.TryGetValue(typeface, out var font))
        {
            // Exact widths are required: the text is measured once and can be scaled later
            _fonts[typeface] = font = new SKFont(typeface, size) { Subpixel = true, LinearMetrics = true, Hinting = SKFontHinting.None };
        }

        return font;
    }

    /// <summary>
    /// Splits the text into parts which can be drawn by one font.
    /// </summary>
    private IEnumerable<(string text, SKFont font)> GetRuns(string text)
    {
        var run = new StringBuilder();
        var runFont = _font;

        foreach (var rune in text.EnumerateRunes())
        {
            var font = GetFontFor(rune, runFont);

            if (font != runFont && run.Length > 0)
            {
                yield return (run.ToString(), runFont);
                run.Clear();
            }

            runFont = font;
            run.Append(rune.ToString());
        }

        if (run.Length > 0)
        {
            yield return (run.ToString(), runFont);
        }
    }

    private SKFont GetFontFor(Rune rune, SKFont previousFont)
    {
        if (_typeface.ContainsGlyph(rune.Value))
        {
            return _font;
        }

        // Invisible characters which change the previous one, e.g. emoji variants
        if (Rune.GetUnicodeCategory(rune) is System.Globalization.UnicodeCategory.NonSpacingMark or System.Globalization.UnicodeCategory.Format)
        {
            return previousFont;
        }

        var typeface = FallbackTypefaces.GetOrAdd(
            (rune.Value, _isBold),
            static key => SKFontManager.Default.MatchCharacter(null, key.isBold ? SKFontStyle.Bold : SKFontStyle.Normal, null, key.codePoint));

        return typeface != null ? GetFont(typeface, Size) : _font;
    }

    public float Measure(string text) => GetRuns(text).Sum(run => run.font.MeasureText(run.text));

    /// <summary>
    /// Draws one line of text.
    /// </summary>
    /// <param name="canvas">Target canvas.</param>
    /// <param name="text">Text without line breaks.</param>
    /// <param name="x">Left side.</param>
    /// <param name="y">Top of the line.</param>
    /// <param name="paint">Text color.</param>
    public void Draw(SKCanvas canvas, string text, float x, float y, SKPaint paint)
    {
        foreach (var (part, font) in GetRuns(text))
        {
            canvas.DrawText(part, x, y + Ascent, font, paint);
            x += font.MeasureText(part);
        }
    }

    /// <summary>
    /// Splits the text into lines of the provided width. Words longer than a line are broken.
    /// </summary>
    public List<string> Wrap(string text, float width)
    {
        var lines = new List<string>();

        foreach (var paragraph in text.ReplaceLineEndings("\n").Replace('\t', ' ').Split('\n'))
        {
            WrapParagraph(paragraph, width, lines);
        }

        return lines;
    }

    private void WrapParagraph(string paragraph, float width, List<string> lines)
    {
        var line = "";

        foreach (var word in SplitWords(paragraph))
        {
            var rest = word;

            if (line.Trim().Length > 0 && Measure((line + rest).TrimEnd()) > width)
            {
                lines.Add(line.TrimEnd());
                line = "";
                rest = rest.TrimStart();
            }

            while (Measure((line + rest).TrimEnd()) > width && rest.Length > 1)
            {
                var length = GetFittingLength(line, rest, width);
                lines.Add(line + rest[..length]);
                line = "";
                rest = rest[length..];
            }

            line += rest;
        }

        lines.Add(line.TrimEnd());
    }

    /// <summary>
    /// Gets the number of characters which fit the rest of the line. At least one character is always taken.
    /// </summary>
    private int GetFittingLength(string line, string word, float width)
    {
        var length = 1;

        while (length < word.Length && Measure(line + word[..(length + 1)]) <= width)
        {
            length++;
        }

        // Surrogate pairs must not be separated
        return length < word.Length && char.IsHighSurrogate(word[length - 1]) ? length + 1 : length;
    }

    /// <summary>
    /// Splits the text into words with following spaces. Words can also be separated after hyphens and slashes.
    /// </summary>
    private static IEnumerable<string> SplitWords(string text)
    {
        var start = 0;

        for (var i = 1; i < text.Length; i++)
        {
            if (text[i] != ' ' && text[i - 1] is ' ' or '-' or '—' or '/' && i - start > 1)
            {
                yield return text[start..i];
                start = i;
            }
        }

        if (start < text.Length)
        {
            yield return text[start..];
        }
    }

    public void Dispose()
    {
        foreach (var font in _fonts.Values)
        {
            font.Dispose();
        }
    }
}
