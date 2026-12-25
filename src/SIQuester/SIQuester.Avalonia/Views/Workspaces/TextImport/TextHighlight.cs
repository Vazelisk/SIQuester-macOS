using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.Styling;
using System.Globalization;

namespace SIQuester.Mac.Views.Workspaces.TextImport;

/// <summary>
/// Coloured background of a text range.
/// </summary>
/// <param name="Start">Range start.</param>
/// <param name="Length">Range length.</param>
/// <param name="Color">Colour name or code.</param>
public sealed record TextHighlight(int Start, int Length, string Color)
{
    // The same colours are used in all themes, so in dark ones they must not hide the light text
    private const double LightThemeOpacity = 0.6;
    private const double DarkThemeOpacity = 0.25;

    /// <summary>
    /// Removes the places covered by the next ranges: a text cannot be read on two translucent colours drawn over each other.
    /// </summary>
    internal static IEnumerable<TextHighlight> GetVisibleParts(IReadOnlyList<TextHighlight> highlights)
    {
        for (var i = 0; i < highlights.Count; i++)
        {
            var (start, end) = (highlights[i].Start, highlights[i].Start + highlights[i].Length);

            foreach (var next in highlights.Skip(i + 1).Where(item => item.Length > 0 && item.Start < end).OrderBy(item => item.Start))
            {
                if (next.Start > start)
                {
                    yield return highlights[i] with { Start = start, Length = next.Start - start };
                }

                start = Math.Max(start, next.Start + next.Length);
            }

            if (start < end)
            {
                yield return highlights[i] with { Start = start, Length = end - start };
            }
        }
    }

    /// <summary>
    /// Draws backgrounds of text ranges.
    /// </summary>
    internal static void Draw(DrawingContext context, TextLayout layout, int textLength, IEnumerable<TextHighlight>? highlights, ThemeVariant theme)
    {
        foreach (var highlight in GetVisibleParts([.. highlights ?? []]))
        {
            // The text can be already changed while the ranges are not updated yet
            var start = Math.Clamp(highlight.Start, 0, textLength);
            var length = Math.Min(highlight.Length, textLength - start);

            if (length <= 0)
            {
                continue;
            }

            var brush = new SolidColorBrush(Avalonia.Media.Color.Parse(highlight.Color), theme == ThemeVariant.Light ? LightThemeOpacity : DarkThemeOpacity);

            foreach (var rect in layout.HitTestTextRange(start, length))
            {
                if (rect.Width > 0)
                {
                    context.DrawRectangle(brush, null, rect, 2, 2);
                }
            }
        }
    }
}

/// <summary>
/// Text with coloured ranges.
/// </summary>
public sealed class HighlightedTextBlock : TextBlock
{
    public static readonly StyledProperty<IReadOnlyList<TextHighlight>?> HighlightsProperty =
        AvaloniaProperty.Register<HighlightedTextBlock, IReadOnlyList<TextHighlight>?>(nameof(Highlights));

    static HighlightedTextBlock() => AffectsRender<HighlightedTextBlock>(HighlightsProperty);

    protected override Type StyleKeyOverride => typeof(TextBlock);

    public IReadOnlyList<TextHighlight>? Highlights
    {
        get => GetValue(HighlightsProperty);
        set => SetValue(HighlightsProperty, value);
    }

    protected override void RenderTextLayout(DrawingContext context, Point origin)
    {
        using (context.PushTransform(Matrix.CreateTranslation(origin)))
        {
            TextHighlight.Draw(context, TextLayout, Text?.Length ?? 0, Highlights, ActualThemeVariant);
        }

        base.RenderTextLayout(context, origin);
    }
}

/// <summary>
/// Text field with coloured ranges.
/// </summary>
public sealed class HighlightedTextBox : TextBox
{
    public static readonly StyledProperty<IReadOnlyList<TextHighlight>?> HighlightsProperty =
        AvaloniaProperty.Register<HighlightedTextBox, IReadOnlyList<TextHighlight>?>(nameof(Highlights));

    public static readonly StyledProperty<bool> AreLineBreaksShownProperty =
        AvaloniaProperty.Register<HighlightedTextBox, bool>(nameof(AreLineBreaksShown));

    private HighlightLayer? _layer;

    protected override Type StyleKeyOverride => typeof(TextBox);

    public IReadOnlyList<TextHighlight>? Highlights
    {
        get => GetValue(HighlightsProperty);
        set => SetValue(HighlightsProperty, value);
    }

    /// <summary>
    /// Shows signs of line breaks: empty lines mean something in templates.
    /// </summary>
    public bool AreLineBreaksShown
    {
        get => GetValue(AreLineBreaksShownProperty);
        set => SetValue(AreLineBreaksShownProperty, value);
    }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);

        // The layer is located under the text and scrolled together with it
        if (e.NameScope.Find<TextPresenter>("PART_TextPresenter") is { Parent: Panel panel } presenter)
        {
            _layer = new HighlightLayer(this, presenter);
            panel.Children.Insert(panel.Children.IndexOf(presenter), _layer);
        }
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == HighlightsProperty)
        {
            _layer?.InvalidateVisual();
        }
    }

    private sealed class HighlightLayer : Control
    {
        private const string SignBrushKey = "SecondaryForegroundBrush";

        private readonly HighlightedTextBox _owner;
        private readonly TextPresenter _presenter;

        public HighlightLayer(HighlightedTextBox owner, TextPresenter presenter)
        {
            _owner = owner;
            _presenter = presenter;
            IsHitTestVisible = false;
            ActualThemeVariantChanged += (_, _) => InvalidateVisual();

            presenter.PropertyChanged += (_, e) =>
            {
                if (e.Property == BoundsProperty || e.Property == TextPresenter.TextProperty)
                {
                    InvalidateVisual();
                }
            };
        }

        public override void Render(DrawingContext context)
        {
            TextHighlight.Draw(context, _presenter.TextLayout, _presenter.Text?.Length ?? 0, _owner.Highlights, ActualThemeVariant);

            if (_owner.AreLineBreaksShown)
            {
                DrawLineBreaks(context);
            }
        }

        private void DrawLineBreaks(DrawingContext context)
        {
            var text = _presenter.Text ?? "";
            var brush = this.TryFindResource(SignBrushKey, ActualThemeVariant, out var resource) ? resource as IBrush : _owner.Foreground;
            var sign = new FormattedText(ReadingProblem.LineSign, CultureInfo.InvariantCulture, FlowDirection, new Typeface(_owner.FontFamily), _owner.FontSize, brush);

            for (var i = text.IndexOf('\n'); i > -1; i = text.IndexOf('\n', i + 1))
            {
                var place = _presenter.TextLayout.HitTestTextPosition(i);
                context.DrawText(sign, new Point(place.X + 2, place.Y + (place.Height - sign.Height) / 2));
            }
        }
    }
}
