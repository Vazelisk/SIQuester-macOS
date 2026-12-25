using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using System.Globalization;

namespace SIQuester.Mac.Views.Player;

/// <summary>
/// Shows question steps as a row of segments. A click selects the step.
/// </summary>
internal sealed class StepTrack : Control
{
    private const double Gap = 4;
    private const double SegmentHeight = 8;

    public static readonly StyledProperty<IReadOnlyList<PlayStep>?> StepsProperty = AvaloniaProperty.Register<StepTrack, IReadOnlyList<PlayStep>?>(nameof(Steps));

    public static readonly StyledProperty<int> StepIndexProperty = AvaloniaProperty.Register<StepTrack, int>(nameof(StepIndex), -1);

    public static readonly StyledProperty<double> StepProgressProperty = AvaloniaProperty.Register<StepTrack, double>(nameof(StepProgress));

    public static readonly StyledProperty<IBrush?> TrackBrushProperty = AvaloniaProperty.Register<StepTrack, IBrush?>(nameof(TrackBrush));

    public static readonly StyledProperty<IBrush?> ContentBrushProperty = AvaloniaProperty.Register<StepTrack, IBrush?>(nameof(ContentBrush));

    public static readonly StyledProperty<IBrush?> AnsweringBrushProperty = AvaloniaProperty.Register<StepTrack, IBrush?>(nameof(AnsweringBrush));

    public static readonly StyledProperty<IBrush?> AnswerBrushProperty = AvaloniaProperty.Register<StepTrack, IBrush?>(nameof(AnswerBrush));

    private int _tipIndex = -1;

    static StepTrack() => AffectsRender<StepTrack>(
        StepsProperty,
        StepIndexProperty,
        StepProgressProperty,
        TrackBrushProperty,
        ContentBrushProperty,
        AnsweringBrushProperty,
        AnswerBrushProperty);

    public IReadOnlyList<PlayStep>? Steps
    {
        get => GetValue(StepsProperty);
        set => SetValue(StepsProperty, value);
    }

    public int StepIndex
    {
        get => GetValue(StepIndexProperty);
        set => SetValue(StepIndexProperty, value);
    }

    /// <summary>
    /// Played part of the current step, from 0 to 1.
    /// </summary>
    public double StepProgress
    {
        get => GetValue(StepProgressProperty);
        set => SetValue(StepProgressProperty, value);
    }

    public IBrush? TrackBrush
    {
        get => GetValue(TrackBrushProperty);
        set => SetValue(TrackBrushProperty, value);
    }

    public IBrush? ContentBrush
    {
        get => GetValue(ContentBrushProperty);
        set => SetValue(ContentBrushProperty, value);
    }

    public IBrush? AnsweringBrush
    {
        get => GetValue(AnsweringBrushProperty);
        set => SetValue(AnsweringBrushProperty, value);
    }

    public IBrush? AnswerBrush
    {
        get => GetValue(AnswerBrushProperty);
        set => SetValue(AnswerBrushProperty, value);
    }

    /// <summary>
    /// Raised when the user selects a step.
    /// </summary>
    public event Action<int>? StepSelected;

    protected override Size MeasureOverride(Size availableSize) => new(0, SegmentHeight * 2);

    /// <summary>
    /// Gets the area of a segment.
    /// </summary>
    internal Rect GetSegment(int index)
    {
        var count = Math.Max(1, Steps?.Count ?? 0);
        var width = Math.Max(1, (Bounds.Width - Gap * (count - 1)) / count);
        return new Rect(index * (width + Gap), (Bounds.Height - SegmentHeight) / 2, width, SegmentHeight);
    }

    public override void Render(DrawingContext context)
    {
        // Makes the whole control clickable
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));

        for (var i = 0; i < Steps?.Count; i++)
        {
            var segment = GetSegment(i);
            context.DrawRectangle(TrackBrush, null, segment, 3, 3);

            var played = i < StepIndex ? 1 : i == StepIndex ? StepProgress : 0;

            if (played > 0)
            {
                using (context.PushClip(segment.WithWidth(segment.Width * played)))
                {
                    context.DrawRectangle(GetBrush(Steps[i].Kind), null, segment, 3, 3);
                }
            }

            if (i == StepIndex)
            {
                context.DrawRectangle(null, new Pen(GetBrush(Steps[i].Kind)), segment.Inflate(1.5), 4, 4);
            }
        }
    }

    private IBrush? GetBrush(PlayStepKind kind) => kind switch
    {
        PlayStepKind.Answering => AnsweringBrush,
        PlayStepKind.Answer => AnswerBrush,
        _ => ContentBrush
    };

    private int GetIndex(PointerEventArgs e)
    {
        var x = e.GetPosition(this).X;
        return Enumerable.Range(0, Steps?.Count ?? 0).FirstOrDefault(i => GetSegment(i) is var segment && x >= segment.X && x < segment.Right + Gap, -1);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);

        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed && GetIndex(e) is var index and >= 0)
        {
            StepSelected?.Invoke(index);
            e.Handled = true;
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var index = GetIndex(e);

        if (index != _tipIndex)
        {
            _tipIndex = index;
            ToolTip.SetTip(this, index >= 0 ? GetTip(Steps![index]) : null);
        }
    }

    private static string GetTip(PlayStep step)
    {
        var files = step.Items.Where(item => item.IsRef).Select(item => item.Value).ToArray();
        var time = step.HasOpenMedia ? "" : $" · {step.Duration.TotalSeconds.ToString("0.#", CultureInfo.CurrentUICulture)} {Helpers.Loc.T("с", "s")}";
        return $"{step.Title}{time}{(files.Length > 0 ? "\n" + string.Join('\n', files) : "")}";
    }
}
