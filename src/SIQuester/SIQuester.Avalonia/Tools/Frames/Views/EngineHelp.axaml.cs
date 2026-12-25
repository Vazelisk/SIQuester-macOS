using Avalonia.Controls;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tools.Frames.Sources;

namespace SIQuester.Mac.Tools.Frames.Views;

/// <summary>
/// Offers to install ffmpeg or to use a browser when the system cannot open a video.
/// </summary>
internal sealed partial class EngineHelp : UserControl
{
    private FrameGrabberWindow? Window => this.FindAncestor<FrameGrabberWindow>();

    public EngineHelp()
    {
        InitializeComponent();
        copyButton.Click += (_, _) => Window?.CopyText(FfmpegLocator.InstallCommand);
        retryButton.Click += (_, _) => (DataContext as FrameGrabberViewModel)?.Retry();
        browserButton.Click += (_, _) => Window?.UseBrowser();
        selectButton.Click += (_, _) => Window?.SelectFfmpeg();
    }
}
