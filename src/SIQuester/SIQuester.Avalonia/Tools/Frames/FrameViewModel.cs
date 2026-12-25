using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tools.Bulk;

namespace SIQuester.Mac.Tools.Frames;

/// <summary>
/// Place for a frame of the question. It is empty until the frame is taken.
/// </summary>
internal sealed class FrameViewModel : ToolViewModel
{
    private readonly TimeSpan? _moment;

    /// <param name="frame">Taken frame.</param>
    /// <param name="moment">Moment of the frame which is being taken.</param>
    public FrameViewModel(TakenFrame? frame = null, TimeSpan? moment = null) => (Frame, _moment) = (frame, moment);

    /// <summary>
    /// Moment of the film. It is unknown while a suitable frame is being looked for.
    /// </summary>
    public TimeSpan? Moment => Frame?.Time ?? _moment;

    /// <summary>
    /// Taken frame.
    /// </summary>
    public TakenFrame? Frame
    {
        get;
        set
        {
            if (Set(ref field, value))
            {
                OnPropertyChanged(nameof(Path));
                OnPropertyChanged(nameof(TimeText));
                OnPropertyChanged(nameof(IsWaiting));
            }
        }
    }

    /// <summary>
    /// Path to the picture.
    /// </summary>
    public string? Path => Frame?.Path;

    public string TimeText => Frame == null ? "" : FrameText.Time(Frame.Time);

    /// <summary>
    /// Position in the question starting from 1.
    /// </summary>
    public int Number { get; set => Set(ref field, value); }

    /// <summary>
    /// The frame has not been taken yet, or another one is being taken instead of it.
    /// </summary>
    public bool IsWaiting => Frame == null || IsReplaced;

    /// <summary>
    /// Another frame is being taken instead of this one.
    /// </summary>
    public bool IsReplaced
    {
        get;
        set
        {
            if (Set(ref field, value))
            {
                OnPropertyChanged(nameof(IsWaiting));
            }
        }
    }

    public bool IsSelected { get; set => Set(ref field, value); }

    /// <remarks>
    /// Is read by VoiceOver.
    /// </remarks>
    public override string ToString() => RowText.Join($"{Loc.T("Кадр", "Frame")} {Number}", TimeText);
}
