using SIQuester.Mac.Helpers;
using SIQuester.Model;
using SkiaSharp;
using System.Globalization;

namespace SIQuester.Mac.Services.Export;

/// <summary>
/// Creates PDF documents. The text can be selected and searched, fonts are embedded.
/// </summary>
internal static class PdfTextWriter
{
    // A4, 1/72 inch
    internal const float PageWidth = 595.28f;
    internal const float PageHeight = 841.89f;

    private const float Margin = 56.7f; // 2 cm
    private const float FontSize = 12;
    private const float FooterFontSize = 9;
    private const float FooterHeight = 24;

    /// <summary>
    /// Saves the text on A4 pages with page numbers.
    /// </summary>
    public static void Save(string fileName, string title, IEnumerable<string> lines)
    {
        using var font = new TextFont(TextFont.DocumentFamily, FontSize);

        var printedLines = lines.SelectMany(line => font.Wrap(line, PageWidth - 2 * Margin)).ToList();

        // Empty lines at the end must not create an empty page
        while (printedLines.Count > 1 && printedLines[^1].Length == 0)
        {
            printedLines.RemoveAt(printedLines.Count - 1);
        }

        var linesPerPage = (int)((PageHeight - 2 * Margin - FooterHeight) / font.LineHeight);
        var pages = printedLines.Chunk(linesPerPage).ToArray();

        Save(fileName, title, PageWidth, PageHeight, Margin, pages.Length, (canvas, pageIndex) =>
        {
            using var paint = CreatePaint(SKColors.Black);
            var y = Margin;

            foreach (var line in pages[pageIndex])
            {
                font.Draw(canvas, line, Margin, y, paint);
                y += font.LineHeight;
            }
        });
    }

    /// <summary>
    /// Creates a document drawing its pages one by one. Adds the title and the page number to every page.
    /// </summary>
    internal static void Save(string fileName, string title, float width, float height, float margin, int pageCount, Action<SKCanvas, int> drawPage)
    {
        using var stream = File.Create(fileName);

        var metadata = new SKDocumentPdfMetadata(SKDocument.DefaultRasterDpi)
        {
            Title = title,
            Creator = AppSettings.ProductName,
            Creation = DateTime.Now,
            Modified = DateTime.Now
        };

        using var document = SKDocument.CreatePdf(stream, metadata);
        using var footerFont = new TextFont(TextFont.DocumentFamily, FooterFontSize);
        using var footerPaint = CreatePaint(new SKColor(0x60, 0x60, 0x60));

        for (var i = 0; i < pageCount; i++)
        {
            var canvas = document.BeginPage(width, height);
            drawPage(canvas, i);

            var number = string.Format(CultureInfo.CurrentUICulture, Loc.T("Стр. {0} из {1}", "Page {0} of {1}"), i + 1, pageCount);
            var numberWidth = footerFont.Measure(number);
            var y = height - margin - footerFont.LineHeight;

            footerFont.Draw(canvas, number, width - margin - numberWidth, y, footerPaint);
            footerFont.Draw(canvas, Trim(footerFont, title, width - 2 * margin - numberWidth - 20), margin, y, footerPaint);
            document.EndPage();
        }

        document.Close();
    }

    internal static SKPaint CreatePaint(SKColor color) => new() { Color = color, IsAntialias = true };

    /// <summary>
    /// Shortens the text to the provided width.
    /// </summary>
    internal static string Trim(TextFont font, string text, float width)
    {
        var line = text.ReplaceLineEndings(" ");

        if (font.Measure(line) <= width)
        {
            return line;
        }

        while (line.Length > 0 && font.Measure(line + "…") > width)
        {
            line = line[..^1];
        }

        return line + "…";
    }
}
