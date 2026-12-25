using Avalonia.Controls;

namespace SIQuester.Mac.Tools.Frames.Views;

/// <summary>
/// Options which are rarely changed.
/// </summary>
internal sealed partial class FrameOptionsView : UserControl
{
    /// <summary>
    /// Raised when the user wants to select ffmpeg.
    /// </summary>
    public event Action? FfmpegRequested;

    public FrameOptionsView()
    {
        InitializeComponent();
        ffmpegButton.Click += (_, _) => FfmpegRequested?.Invoke();
    }
}
