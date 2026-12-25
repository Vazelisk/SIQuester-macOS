using SIQuester.Mac.Helpers;
using SkiaSharp;

namespace SIQuester.Mac.Services.Export;

/// <summary>
/// Text of a table cell.
/// </summary>
/// <param name="Title">First line.</param>
/// <param name="Text">Other lines.</param>
internal sealed record TableCell(string Title, string Text);

/// <summary>
/// Places tables on landscape pages.
/// </summary>
internal sealed class TableLayout : IDisposable
{
    internal const float PageWidth = PdfTextWriter.PageHeight;
    internal const float PageHeight = PdfTextWriter.PageWidth;
    internal const float Margin = 28.35f; // 1 cm

    private const float ContentWidth = PageWidth - 2 * Margin;
    private const float ContentBottom = PageHeight - Margin - 18; // Page number
    private const float Padding = 6;
    private const float TableGap = 14;

    /// <summary>
    /// A smaller part of a row is moved to the next page.
    /// </summary>
    private const int MinimumLineCount = 3;

    private readonly TextFont _titleFont = new(TextFont.DocumentFamily, 21, true);
    private readonly TextFont _tableFont = new(TextFont.DocumentFamily, 16, true);
    private readonly TextFont _cellTitleFont = new(TextFont.DocumentFamily, 10.5f, true);
    private readonly TextFont _cellFont = new(TextFont.DocumentFamily, 10.5f);

    private readonly List<Page> _pages = [new Page()];

    private float _y = Margin;
    private string _tableTitle = "";
    private float _columnWidth = ContentWidth;
    private bool _isTableStarted;

    public int PageCount => _pages.Count;

    private sealed record Text(string Value, TextFont Font, float X, float Y);

    private sealed class Page
    {
        public List<Text> Texts { get; } = [];

        public List<SKRect> Cells { get; } = [];
    }

    private readonly record struct Line(string Text, TextFont Font);

    /// <summary>
    /// Adds the document title.
    /// </summary>
    public void AddTitle(string title) => AddHeader(title, _titleFont);

    /// <summary>
    /// Starts a table. Its title is printed together with the first row.
    /// </summary>
    public void StartTable(string title, int columnCount)
    {
        _tableTitle = title;
        _columnWidth = ContentWidth / columnCount;
        _isTableStarted = false;
    }

    /// <summary>
    /// Adds a table row. A row is moved to the next page as a whole when it is possible, a very long row is split.
    /// </summary>
    public void AddRow(IReadOnlyList<TableCell> cells)
    {
        var lines = cells.Select(GetLines).ToArray();
        var lineCount = lines.Max(cell => cell.Count);
        var titleHeight = _tableFont.Wrap(_tableTitle, ContentWidth).Count * _tableFont.LineHeight + Padding;

        if (!_isTableStarted)
        {
            var neededHeight = titleHeight + TableGap + Math.Min(lineCount, MinimumLineCount) * _cellFont.LineHeight + 2 * Padding;

            if (_y > Margin && _y + neededHeight > ContentBottom)
            {
                AddPage();
            }

            _y += _y > Margin ? TableGap : 0;
            AddHeader(_tableTitle, _tableFont);
            _isTableStarted = true;
        }

        var fullPageLineCount = GetLineCount(Margin + titleHeight);
        var start = 0;

        while (start < lineCount)
        {
            var availableCount = GetLineCount(_y);
            var restCount = lineCount - start;

            if (restCount > availableCount && availableCount < fullPageLineCount && (restCount <= fullPageLineCount || availableCount < MinimumLineCount))
            {
                ContinueTable();
                continue;
            }

            var count = Math.Min(restCount, Math.Max(1, availableCount));
            AddCells(lines, start, count);
            start += count;

            if (start < lineCount)
            {
                ContinueTable();
            }
        }
    }

    /// <summary>
    /// Gets the number of lines which a row can contain when it starts at the provided position.
    /// </summary>
    private int GetLineCount(float y) => (int)((ContentBottom - y - 2 * Padding) / _cellFont.LineHeight);

    private void ContinueTable()
    {
        AddPage();
        AddHeader($"{_tableTitle} ({Loc.T("продолжение", "continued")})", _tableFont);
    }

    private void AddPage()
    {
        _pages.Add(new Page());
        _y = Margin;
    }

    private void AddHeader(string text, TextFont font)
    {
        foreach (var line in font.Wrap(text, ContentWidth))
        {
            _pages[^1].Texts.Add(new Text(line, font, Margin, _y));
            _y += font.LineHeight;
        }

        _y += Padding;
    }

    private List<Line> GetLines(TableCell cell)
    {
        var width = _columnWidth - 2 * Padding;
        var result = _cellTitleFont.Wrap(cell.Title, width).Select(line => new Line(line, _cellTitleFont)).ToList();

        if (cell.Text.Length > 0)
        {
            result.AddRange(_cellFont.Wrap(cell.Text, width).Select(line => new Line(line, _cellFont)));
        }

        return result;
    }

    private void AddCells(List<Line>[] cells, int start, int count)
    {
        var height = count * _cellFont.LineHeight + 2 * Padding;

        for (var i = 0; i < cells.Length; i++)
        {
            var x = Margin + i * _columnWidth;
            _pages[^1].Cells.Add(SKRect.Create(x, _y, _columnWidth, height));

            var y = _y + Padding;

            foreach (var (text, font) in cells[i].Skip(start).Take(count))
            {
                _pages[^1].Texts.Add(new Text(text, font, x + (_columnWidth - font.Measure(text)) / 2, y));
                y += _cellFont.LineHeight;
            }
        }

        _y += height;
    }

    /// <summary>
    /// Draws the page.
    /// </summary>
    public void DrawPage(SKCanvas canvas, int index)
    {
        using var textPaint = PdfTextWriter.CreatePaint(SKColors.Black);
        using var borderPaint = new SKPaint { Color = SKColors.Black, IsStroke = true, StrokeWidth = 0.5f, IsAntialias = true };

        foreach (var cell in _pages[index].Cells)
        {
            canvas.DrawRect(cell, borderPaint);
        }

        foreach (var (value, font, x, y) in _pages[index].Texts)
        {
            font.Draw(canvas, value, x, y, textPaint);
        }
    }

    public void Dispose()
    {
        _titleFont.Dispose();
        _tableFont.Dispose();
        _cellTitleFont.Dispose();
        _cellFont.Dispose();
    }
}
