using SIPackages;
using SIPackages.Core;
using SIQuester.Properties;
using SIQuester.ViewModel;
using SkiaSharp;

namespace SIQuester.Mac.Services.Export;

/// <summary>
/// Creates a picture with the contents of a package: name, numbers of texts and media, tags, rounds and themes.
/// </summary>
/// <remarks>
/// The picture is always light: it is intended for publishing and must not depend on the theme of the editor.
/// </remarks>
internal static class PackagePreviewRenderer
{
    /// <summary>
    /// The picture is suitable for high-density screens.
    /// </summary>
    internal const float Scale = 2;

    private const float MaximumWidth = 1200;
    private const float MinimumWidth = 440;
    private const float Margin = 10;
    private const float ChipMargin = 2;
    private const float RoundGap = 5;
    private const float RoundPaddingX = 10;
    private const float RoundPaddingY = 6;
    private const float RoundWidth = 420;

    private static readonly SKColor ContentColor = new(0xE6, 0xE6, 0xFA);
    private static readonly SKColor TagColor = new(0xD3, 0xD3, 0xD3);
    private static readonly SKColor RoundColor = new(0xAD, 0xD8, 0xE6);

    private sealed record Element(SKRect Area, SKColor? Background, string Text, TextFont? Font);

    public static void Render(SIDocument document, string fileName)
    {
        using var titleFont = new TextFont(TextFont.EmbeddedFamily, 35, true);
        using var chipFont = new TextFont(TextFont.EmbeddedFamily, 12);
        using var roundFont = new TextFont(TextFont.EmbeddedFamily, 25, true);
        using var themeFont = new TextFont(TextFont.EmbeddedFamily, 20);

        var preview = new PreviewViewModel(document);
        var elements = new List<Element>();
        var y = Margin;

        foreach (var line in titleFont.Wrap($"{document.Package.Name} ({Resources.Questions}: {preview.QuestionCount})", MaximumWidth - 2 * Margin))
        {
            elements.Add(new Element(SKRect.Create(Margin, y, titleFont.Measure(line), titleFont.LineHeight), null, line, titleFont));
            y += titleFont.LineHeight;
        }

        var content = preview.Content.Select(item => $"{GetTypeName(item.Key)} ({item.Value})");
        y = AddChips(elements, content, ContentColor, chipFont, y);
        y = AddChips(elements, document.Package.Tags, TagColor, chipFont, y + 4);
        AddRounds(elements, document.Package, roundFont, themeFont, y + 8);

        Save(elements, fileName);
    }

    private static string GetTypeName(string type) => type == ContentTypes.Text ? Resources.Text : OptionLists.GetName(OptionLists.MediaTypes, type);

    /// <summary>
    /// Adds labels in one or several rows. Returns the bottom of the last one.
    /// </summary>
    private static float AddChips(List<Element> elements, IEnumerable<string> texts, SKColor color, TextFont font, float y)
    {
        const float paddingX = 5;
        const float paddingY = 3;

        var height = font.LineHeight + 2 * paddingY;
        var x = Margin;
        var hasChips = false;

        foreach (var text in texts)
        {
            var label = PdfTextWriter.Trim(font, text, MaximumWidth - 2 * Margin - 2 * paddingX);
            var width = font.Measure(label) + 2 * paddingX;

            if (hasChips && x + width > MaximumWidth - Margin)
            {
                x = Margin;
                y += height + 2 * ChipMargin;
            }

            var area = SKRect.Create(x + ChipMargin, y + ChipMargin, width, height);
            elements.Add(new Element(area, color, "", null));
            elements.Add(new Element(SKRect.Create(area.Left + paddingX, area.Top + paddingY, width - 2 * paddingX, font.LineHeight), null, label, font));

            x += width + 2 * ChipMargin;
            hasChips = true;
        }

        return hasChips ? y + height + 2 * ChipMargin : y;
    }

    private static void AddRounds(List<Element> elements, Package package, TextFont nameFont, TextFont themeFont, float y)
    {
        const float textWidth = RoundWidth - 2 * RoundPaddingX;
        var columnCount = Math.Max(1, (int)((MaximumWidth - 2 * Margin + RoundGap) / (RoundWidth + RoundGap)));

        foreach (var row in package.Rounds.Chunk(columnCount))
        {
            var cards = row
                .Select(round => (
                    Name: nameFont.Wrap(round.Name, textWidth),
                    Themes: round.Themes.SelectMany(theme => themeFont.Wrap($"• {theme.Name}", textWidth)).ToList()))
                .ToArray();

            // Cards of one row have the same height
            var height = cards.Max(card => card.Name.Count * nameFont.LineHeight + card.Themes.Count * themeFont.LineHeight) + 4 * RoundPaddingY;

            for (var i = 0; i < cards.Length; i++)
            {
                var x = Margin + i * (RoundWidth + RoundGap);
                var lineY = y + RoundPaddingY;
                elements.Add(new Element(SKRect.Create(x, y, RoundWidth, height), RoundColor, "", null));

                void addLines(List<string> lines, TextFont font)
                {
                    foreach (var line in lines)
                    {
                        elements.Add(new Element(SKRect.Create(x + RoundPaddingX, lineY, font.Measure(line), font.LineHeight), null, line, font));
                        lineY += font.LineHeight;
                    }
                }

                addLines(cards[i].Name, nameFont);
                lineY += 2 * RoundPaddingY;
                addLines(cards[i].Themes, themeFont);
            }

            y += height + RoundGap;
        }
    }

    private static void Save(List<Element> elements, string fileName)
    {
        var width = Math.Clamp(elements.Max(element => element.Area.Right) + Margin, MinimumWidth, MaximumWidth);
        var height = elements.Max(element => element.Area.Bottom) + Margin;

        using var surface = SKSurface.Create(new SKImageInfo((int)MathF.Ceiling(width * Scale), (int)MathF.Ceiling(height * Scale)))
            ?? throw new InvalidOperationException("Cannot create an image");

        var canvas = surface.Canvas;
        canvas.Clear(SKColors.White);
        canvas.Scale(Scale);

        using var textPaint = PdfTextWriter.CreatePaint(SKColors.Black);
        using var backgroundPaint = new SKPaint();

        foreach (var (area, background, text, font) in elements)
        {
            if (background is { } color)
            {
                backgroundPaint.Color = color;
                canvas.DrawRect(area, backgroundPaint);
            }

            font?.Draw(canvas, text, area.Left, area.Top, textPaint);
        }

        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        using var stream = File.Create(fileName);
        data.SaveTo(stream);
    }
}
