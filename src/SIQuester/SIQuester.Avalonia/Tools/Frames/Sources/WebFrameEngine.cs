namespace SIQuester.Mac.Tools.Frames.Sources;

/// <summary>
/// Decodes videos by the browser engine of the system. Works without additional programs: macOS plays MP4, MOV and M4V.
/// </summary>
internal sealed class WebFrameEngine(WebFramePage page) : IFrameEngine
{
    public async Task<IFrameSource> OpenAsync(string path, CancellationToken cancellationToken)
    {
        await page.ConnectAsync(cancellationToken);
        var session = page.Session;
        var (id, answer) = await page.OpenAsync(path, cancellationToken);

        return new WebFrameSource(page, path, id, session, new VideoInfo(TimeSpan.FromSeconds(answer.Duration), answer.Width, answer.Height, answer.FrameRate));
    }

    /// <summary>
    /// Video opened in the page.
    /// </summary>
    private sealed class WebFrameSource(WebFramePage page, string path, int id, int session, VideoInfo info) : IFrameSource
    {
        /// <summary>
        /// The picture is compressed again after it is reduced and cut, so losses must be not noticeable here.
        /// </summary>
        private const double Quality = 0.96;

        private readonly SemaphoreSlim _opening = new(1, 1);
        private int _id = id;
        private int _session = session;

        public VideoInfo Info { get; } = info;

        /// <summary>
        /// A video element shows one frame at a time.
        /// </summary>
        public int Parallelism => 1;

        public async Task<FramePicture> CaptureAsync(TimeSpan position, int maxSize, CancellationToken cancellationToken)
        {
            try
            {
                return await CaptureCoreAsync(position, maxSize, cancellationToken);
            }
            catch (FrameSourceException exc) when (exc is { Problem: FrameSourceProblem.NoAnswer, InnerException: null })
            {
                // The page has been closed because of another video or by the user, this video is not guilty
                return await CaptureCoreAsync(position, maxSize, cancellationToken);
            }
        }

        private async Task<FramePicture> CaptureCoreAsync(TimeSpan position, int maxSize, CancellationToken cancellationToken)
        {
            await page.ConnectAsync(cancellationToken);
            await ReopenAsync(cancellationToken);

            var answer = await page.CaptureAsync(_id, position, maxSize, Quality, cancellationToken);
            return new FramePicture(TimeSpan.FromSeconds(answer.Time), Convert.FromBase64String(answer.Data ?? ""));
        }

        /// <summary>
        /// Opens the video again if the page has been loaded again.
        /// </summary>
        private async Task ReopenAsync(CancellationToken cancellationToken)
        {
            await _opening.WaitAsync(cancellationToken);

            try
            {
                if (_session != page.Session)
                {
                    var session = page.Session;
                    (_id, _) = await page.OpenAsync(path, cancellationToken);
                    _session = session;
                }
            }
            finally
            {
                _opening.Release();
            }
        }

        public void Dispose() => page.Close(_id);
    }
}
