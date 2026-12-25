using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using System.Globalization;

namespace SIQuester.Mac.Tools.Frames.Views;

/// <summary>
/// Time line of a film: shows the current moment, moments of taken frames and skipped parts. A click or dragging selects a moment.
/// </summary>
internal sealed class FilmTimeline : Control
{
    private const double TrackHeight = 6;
    private const double Radius = 7;
    private const double MarkSize = 16;

    public static readonly StyledProperty<TimeSpan> DurationProperty = AvaloniaProperty.Register<FilmTimeline, TimeSpan>(nameof(Duration));

    public static readonly StyledProperty<TimeSpan> PositionProperty = AvaloniaProperty.Register<FilmTimeline, TimeSpan>(nameof(Position));

    public static readonly StyledProperty<int> SkipStartProperty = AvaloniaProperty.Register<FilmTimeline, int>(nameof(SkipStart));

    public static readonly StyledProperty<int> SkipEndProperty = AvaloniaProperty.Register<FilmTimeline, int>(nameof(SkipEnd));

    public static readonly StyledProperty<IBrush?> TrackBrushProperty = AvaloniaProperty.Register<FilmTimeline, IBrush?>(nameof(TrackBrush));

    public static readonly StyledProperty<IBrush?> AccentBrushProperty = AvaloniaProperty.Register<FilmTimeline, IBrush?>(nameof(AccentBrush));

    public static readonly StyledProperty<IBrush?> MarkForegroundProperty = AvaloniaProperty.Register<FilmTimeline, IBrush?>(nameof(MarkForeground));

    private IReadOnlyList<(int Number, TimeSpan Time)> _marks = [];

    static FilmTimeline() => AffectsRender<FilmTimeline>(DurationProperty, PositionProperty, SkipStartProperty, SkipEndProperty, TrackBrushProperty, AccentBrushProperty);

    public TimeSpan Duration
    {
        get => GetValue(DurationProperty);
        set => SetValue(DurationProperty, value);
    }

    public TimeSpan Position
    {
        get => GetValue(PositionProperty);
        set => SetValue(PositionProperty, value);
    }

    /// <summary>
    /// Part at the beginning from which frames are not taken, in percents.
    /// </summary>
    public int SkipStart
    {
        get => GetValue(SkipStartProperty);
        set => SetValue(SkipStartProperty, value);
    }

    /// <summary>
    /// Part at the end from which frames are not taken, in percents.
    /// </summary>
    public int SkipEnd
    {
        get => GetValue(SkipEndProperty);
        set => SetValue(SkipEndProperty, value);
    }

    public IBrush? TrackBrush
    {
        get => GetValue(TrackBrushProperty);
        set => SetValue(TrackBrushProperty, value);
    }

    public IBrush? AccentBrush
    {
        get => GetValue(AccentBrushProperty);
        set => SetValue(AccentBrushProperty, value);
    }

    /// <summary>
    /// Colour of numbers of frames.
    /// </summary>
    public IBrush? MarkForeground
    {
        get => GetValue(MarkForegroundProperty);
        set => SetValue(MarkForegroundProperty, value);
    }

    /// <summary>
    /// Raised when the user selects a moment.
    /// </summary>
    public event Action<TimeSpan>? Sought;

    public FilmTimeline()
    {
        Height = 34;
        Cursor = new Cursor(StandardCursorType.Hand);
    }

    /// <summary>
    /// Shows moments of taken frames.
    /// </summary>
    public void SetMarks(IReadOnlyList<(int Number, TimeSpan Time)> marks)
    {
        if (!_marks.SequenceEqual(marks))
        {
            _marks = marks;
            InvalidateVisual();
        }
    }

    private double TrackWidth => Math.Max(1, Bounds.Width - 2 * Radius);

    private double GetX(TimeSpan time) => Radius + (Duration > TimeSpan.Zero ? Math.Clamp(time / Duration, 0, 1) * TrackWidth : 0);

    private void Seek(PointerEventArgs e)
    {
        if (Duration > TimeSpan.Zero)
        {
            Sought?.Invoke(Duration * Math.Clamp((e.GetPosition(this).X - Radius) / TrackWidth, 0, 1));
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);

        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            e.Pointer.Capture(this);
            Seek(e);
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);

        if (e.Pointer.Captured == this)
        {
            Seek(e);
        }

        if (Duration > TimeSpan.Zero)
        {
            ToolTip.SetTip(this, FrameText.Time(Duration * Math.Clamp((e.GetPosition(this).X - Radius) / TrackWidth, 0, 1)));
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        e.Pointer.Capture(null);
    }

    public override void Render(DrawingContext context)
    {
        // The whole area must receive clicks
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));

        var y = Bounds.Height - Radius - 1;
        var track = new Rect(Radius, y - TrackHeight / 2, TrackWidth, TrackHeight);

        using (context.PushOpacity(0.35))
        {
            context.DrawRectangle(TrackBrush, null, track, TrackHeight / 2, TrackHeight / 2);
        }

        if (Duration <= TimeSpan.Zero)
        {
            return;
        }

        // Frames are taken from the brighter part
        var (left, right) = (track.Left + TrackWidth * SkipStart / 100, track.Right - TrackWidth * SkipEnd / 100);

        if (right > left)
        {
            context.DrawRectangle(TrackBrush, null, new Rect(left, track.Y, right - left, TrackHeight));
        }

        foreach (var (number, time) in _marks)
        {
            DrawMark(context, number, GetX(time), track.Top - 3);
        }

        context.DrawEllipse(AccentBrush, new Pen(MarkForeground, 2), new Point(GetX(Position), y), Radius - 1, Radius - 1);
    }

    /// <summary>
    /// Draws a flag with the number of the frame.
    /// </summary>
    private void DrawMark(DrawingContext context, int number, double x, double bottom)
    {
        var text = new FormattedText(
            number.ToString(CultureInfo.InvariantCulture),
            CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            new Typeface(FontFamily.Default, weight: FontWeight.SemiBold),
            10,
            MarkForeground);

        var width = Math.Max(MarkSize, text.Width + 6);
        var place = new Rect(Math.Clamp(x - width / 2, 0, Math.Max(0, Bounds.Width - width)), bottom - MarkSize + 1, width, MarkSize - 2);

        context.DrawRectangle(AccentBrush, null, place, 4, 4);
        context.DrawLine(new Pen(AccentBrush, 1.5), new Point(x, place.Bottom), new Point(x, bottom + TrackHeight + 3));
        context.DrawText(text, new Point(place.Center.X - text.Width / 2, place.Center.Y - text.Height / 2));
    }
}
