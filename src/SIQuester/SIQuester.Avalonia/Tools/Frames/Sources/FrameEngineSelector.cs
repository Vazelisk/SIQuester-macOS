using SIQuester.Mac.Services;

namespace SIQuester.Mac.Tools.Frames.Sources;

/// <summary>
/// Opens a video by the most suitable engine and tries the other one if the first one has failed.
/// </summary>
/// <param name="web">Engine of the system.</param>
/// <param name="getFfmpeg">Gets the engine of ffmpeg. Returns null if it is not installed.</param>
internal sealed class FrameEngineSelector(IFrameEngine web, Func<IFrameEngine?> getFfmpeg) : IFrameEngine
{
    public async Task<IFrameSource> OpenAsync(string path, CancellationToken cancellationToken)
    {
        if (!File.Exists(path))
        {
            throw new FrameSourceException(FrameSourceProblem.NotFound, path);
        }

        var ffmpeg = getFfmpeg();
        IFrameEngine[] engines = ffmpeg == null ? [web] : VideoFormats.IsSystemFormat(path) ? [web, ffmpeg] : [ffmpeg, web];
        FrameSourceException? problem = null;

        foreach (var engine in engines)
        {
            try
            {
                return await engine.OpenAsync(path, cancellationToken);
            }
            catch (FrameSourceException exc)
            {
                FileLog.Write("Warning", nameof(FrameEngineSelector), $"{Path.GetExtension(path)}, {engine.GetType().Name}: {exc.Problem}, {exc.Message}");

                // ffmpeg knows all formats, so its opinion about the file is more important
                problem = problem == null || engine == ffmpeg ? exc : problem;
            }
        }

        throw problem!;
    }
}
