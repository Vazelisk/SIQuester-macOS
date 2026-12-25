using SIQuester.Mac.Tools.Frames.Sources;

namespace SIQuester.Mac.Tools.Frames;

/// <summary>
/// Engines available on this computer: the browser engine of the system and ffmpeg if it is installed.
/// </summary>
internal sealed class FrameEngines : IFrameEngine, IDisposable
{
    private readonly WebFramePage _page;
    private readonly FrameEngineSelector _selector;

    /// <param name="host">Shows the page of the browser engine.</param>
    /// <param name="getSettings">Gets current settings.</param>
    public FrameEngines(IWebFrameHost host, Func<FrameSettings> getSettings)
    {
        _page = new WebFramePage(host);
        var runner = new ProcessRunner();

        _selector = new FrameEngineSelector(
            new WebFrameEngine(_page),
            () => FfmpegLocator.Find(getSettings().FfmpegPath) is { } program ? new FfmpegFrameEngine(program, runner) : null);
    }

    public Task<IFrameSource> OpenAsync(string path, CancellationToken cancellationToken) => _selector.OpenAsync(path, cancellationToken);

    /// <summary>
    /// Shows the page again: the user has selected another browser.
    /// </summary>
    public void Restart() => _page.Disconnect();

    public void Dispose() => _page.Dispose();
}
