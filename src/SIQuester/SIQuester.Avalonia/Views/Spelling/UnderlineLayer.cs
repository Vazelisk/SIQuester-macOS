using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using SIQuester.Mac.Services.Spelling;

namespace SIQuester.Mac.Views.Spelling;

/// <summary>
/// Draws wavy lines under unknown words. The layer is placed over the text inside the field, so it is scrolled and cut together with the text.
/// </summary>
internal sealed class UnderlineLayer : Control
{
    private const string BrushKey = "ErrorBrush";

    /// <summary>
    /// Length and height of a wave.
    /// </summary>
    private const double WaveLength = 5;
    private const double WaveHeight = 2;

    private readonly TextPresenter _presenter;
    private IReadOnlyList<SpellingMistake> _mistakes = [];
    private int _hiddenStart = -1;

    /// <summary>
    /// Visible part of the layer: a text can contain thousands of lines.
    /// </summary>
    private Rect _viewport = new(0, 0, double.PositiveInfinity, double.PositiveInfinity);

    public UnderlineLayer(TextPresenter presenter)
    {
        _presenter = presenter;
        IsHitTestVisible = false;

        EffectiveViewportChanged += OnViewportChanged;
        ActualThemeVariantChanged += (_, _) => InvalidateVisual();
    }

    /// <summary>
    /// Shows mistakes.
    /// </summary>
    /// <param name="mistakes">Mistakes ordered by their positions.</param>
    /// <param name="hiddenStart">Position of the word which must not be underlined.</param>
    public void Show(IReadOnlyList<SpellingMistake> mistakes, int hiddenStart)
    {
        (_mistakes, _hiddenStart) = (mistakes, hiddenStart);
        InvalidateVisual();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _presenter.PropertyChanged += Presenter_PropertyChanged;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _presenter.PropertyChanged -= Presenter_PropertyChanged;
        base.OnDetachedFromVisualTree(e);
    }

    /// <summary>
    /// Size, alignment, font: everything can move words.
    /// </summary>
    private void Presenter_PropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e) => InvalidateVisual();

    private void OnViewportChanged(object? sender, EffectiveViewportChangedEventArgs e)
    {
        _viewport = e.EffectiveViewport;
        InvalidateVisual();
    }

    /// <summary>
    /// Gets the position of the first line: a text which is higher than its field is moved by the presenter.
    /// </summary>
    internal static double GetTextTop(TextPresenter presenter)
    {
        var space = presenter.Bounds.Height - presenter.TextLayout.Height;

        return space >= 0 ? 0 : presenter.VerticalAlignment switch
        {
            VerticalAlignment.Center => space / 2,
            VerticalAlignment.Bottom => space,
            _ => 0
        };
    }

    public override void Render(DrawingContext context)
    {
        // While a composed character is being entered, positions in the shown text are different
        if (_mistakes.Count == 0 || !string.IsNullOrEmpty(_presenter.PreeditText) || !this.TryFindResource(BrushKey, ActualThemeVariant, out var brush))
        {
            return;
        }

        var pen = new Pen(brush as IBrush, 1.2, lineCap: PenLineCap.Round);

        foreach (var (left, right, y) in GetLines())
        {
            context.DrawGeometry(null, pen, CreateWave(left, right, y));
        }
    }

    /// <summary>
    /// Gets places of visible underlines. A word can be divided between two lines of the text.
    /// </summary>
    internal IEnumerable<(double Left, double Right, double Y)> GetLines()
    {
        var origin = _presenter.Bounds.Position - Bounds.Position;
        var top = origin.Y + GetTextTop(_presenter);
        var index = 0;

        foreach (var line in _presenter.TextLayout.TextLines)
        {
            if (top > _viewport.Bottom)
            {
                yield break;
            }

            if (top + line.Height >= _viewport.Top)
            {
                // A line without wrapping can be very long, and the place of every word in it is not found at once
                var start = GetCharacter(line, _viewport.Left - origin.X);
                var end = Math.Min(GetCharacter(line, _viewport.Right - origin.X) + 1, line.FirstTextSourceIndex + line.Length);

                while (index < _mistakes.Count && _mistakes[index].End <= start)
                {
                    index++;
                }

                for (var i = index; i < _mistakes.Count && _mistakes[i].Start < end; i++)
                {
                    if (_mistakes[i].Start == _hiddenStart)
                    {
                        continue;
                    }

                    var (wordStart, wordEnd) = (Math.Max(line.FirstTextSourceIndex, _mistakes[i].Start), Math.Min(line.FirstTextSourceIndex + line.Length, _mistakes[i].End));

                    foreach (var bounds in line.GetTextBounds(wordStart, wordEnd - wordStart).Where(bounds => bounds.Rectangle.Width > 0))
                    {
                        yield return (origin.X + bounds.Rectangle.Left, origin.X + bounds.Rectangle.Right, top + GetWavePosition(line));
                    }
                }
            }

            top += line.Height;
        }
    }

    private static int GetCharacter(TextLine line, double x) =>
        double.IsPositiveInfinity(x) ? line.FirstTextSourceIndex + line.Length : line.GetCharacterHitFromDistance(Math.Max(0, x)).FirstCharacterIndex;

    /// <summary>
    /// The wave is located between the baseline and the bottom of the line.
    /// </summary>
    private static double GetWavePosition(TextLine line) => Math.Min(line.Baseline + Math.Max(3, line.Height * 0.15), line.Height - 1);

    private static StreamGeometry CreateWave(double left, double right, double y)
    {
        var geometry = new StreamGeometry();
        using var context = geometry.Open();
        context.BeginFigure(new Point(left, y), false);

        for (var (x, isUp) = (left, true); x < right; x += WaveLength / 2, isUp = !isUp)
        {
            var next = Math.Min(x + WaveLength / 2, right);
            context.QuadraticBezierTo(new Point((x + next) / 2, isUp ? y - WaveHeight : y + WaveHeight), new Point(next, y));
        }

        context.EndFigure(false);
        return geometry;
    }
}
