using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tools.Bulk;
using SIQuester.Mac.Tools.Frames.Sources;

namespace SIQuester.Mac.Tools.Frames;

/// <summary>
/// Options of frames and pictures. They are remembered between launches of the application.
/// </summary>
internal sealed class FrameOptionsViewModel(FrameContext context) : ToolViewModel
{
    /// <summary>
    /// Current settings.
    /// </summary>
    public FrameSettings Settings => context.Settings;

    /// <summary>
    /// Number of frames in a question.
    /// </summary>
    public int Count
    {
        get => context.Settings.Count;
        set => Change(context.Settings with { Count = value }, nameof(Count));
    }

    /// <summary>
    /// 0 - at equal distances, 1 - at random places.
    /// </summary>
    public int Distribution
    {
        get => (int)context.Settings.Distribution;
        set
        {
            if (value >= 0) // The drop-down list has no selected item while it is being created
            {
                Change(context.Settings with { Distribution = (FrameDistribution)value }, nameof(Distribution));
            }
        }
    }

    public int SkipStart
    {
        get => context.Settings.SkipStart;
        set => Change(context.Settings with { SkipStart = value }, nameof(SkipStart));
    }

    public int SkipEnd
    {
        get => context.Settings.SkipEnd;
        set => Change(context.Settings with { SkipEnd = value }, nameof(SkipEnd));
    }

    public int MaxSize
    {
        get => context.Settings.MaxSize;
        set => Change(context.Settings with { MaxSize = value }, nameof(MaxSize));
    }

    public int Quality
    {
        get => context.Settings.Quality;
        set => Change(context.Settings with { Quality = value }, nameof(Quality));
    }

    /// <summary>
    /// Time of showing a frame in seconds.
    /// </summary>
    public int Seconds
    {
        get => context.Settings.ActualSeconds;
        set => Change(context.Settings with { Seconds = value }, nameof(Seconds));
    }

    public bool CutBars
    {
        get => context.Settings.CutBars;
        set => Change(context.Settings with { CutBars = value }, nameof(CutBars));
    }

    /// <summary>
    /// Show the title together with the poster.
    /// </summary>
    public bool ShowTitle
    {
        get => context.Settings.ShowTitle;
        set => Change(context.Settings with { ShowTitle = value }, nameof(ShowTitle));
    }

    /// <summary>
    /// Folder from which films were opened last time.
    /// </summary>
    public string? Folder => context.Settings.Folder;

    private void Change(FrameSettings settings, string propertyName)
    {
        if (settings != context.Settings)
        {
            context.Settings = settings;
            OnPropertyChanged(propertyName);
        }
    }

    #region ffmpeg

    /// <summary>
    /// Is ffmpeg installed.
    /// </summary>
    public bool HasFfmpeg => FfmpegLocator.Find(context.Settings.FfmpegPath) != null;

    /// <summary>
    /// Path to ffmpeg.
    /// </summary>
    public string FfmpegText => FfmpegLocator.Find(context.Settings.FfmpegPath) ?? Loc.T("не установлен", "not installed");

    /// <summary>
    /// Selects the program.
    /// </summary>
    /// <returns>Has the program been found.</returns>
    public bool SetFfmpeg(string path)
    {
        if (FfmpegLocator.FindSelected(path) is not { } program)
        {
            return false;
        }

        context.Settings = context.Settings with { FfmpegPath = program };
        UpdateFfmpeg();
        return true;
    }

    /// <summary>
    /// The user could install the program while the window was opened.
    /// </summary>
    public void UpdateFfmpeg()
    {
        OnPropertyChanged(nameof(HasFfmpeg));
        OnPropertyChanged(nameof(FfmpegText));
    }

    #endregion
}
