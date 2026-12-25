using SIQuester.Mac.Services;
using System.ComponentModel;
using System.Globalization;

namespace SIQuester.Mac.Tools.Frames.Sources;

/// <summary>
/// Takes frames by the ffmpeg program. It reads MKV, AVI and all other formats but must be installed by the user.
/// </summary>
/// <param name="program">Path to ffmpeg.</param>
/// <param name="runner">Runs the program.</param>
internal sealed class FfmpegFrameEngine(string program, IProcessRunner runner) : IFrameEngine
{
    private static readonly TimeSpan OpeningLimit = TimeSpan.FromSeconds(30);

    public async Task<IFrameSource> OpenAsync(string path, CancellationToken cancellationToken)
    {
        // Without an output file the program prints the description and reports an error, so the exit code has no meaning
        var result = await RunAsync(["-hide_banner", "-nostdin", "-i", path], OpeningLimit, cancellationToken);

        return FfmpegVideoInfo.Parse(result.Error) is { Info.Duration.Ticks: > 0 } info
            ? new FfmpegFrameSource(this, path, info)
            : throw new FrameSourceException(FrameSourceProblem.Broken, GetLastLine(result.Error));
    }

    private async Task<ProcessResult> RunAsync(IReadOnlyList<string> arguments, TimeSpan timeLimit, CancellationToken cancellationToken)
    {
        try
        {
            return await runner.RunAsync(program, arguments, timeLimit, cancellationToken);
        }
        catch (TimeoutException exc)
        {
            throw new FrameSourceException(FrameSourceProblem.NoAnswer, exc.Message, exc);
        }
        catch (Exception exc) when (exc is Win32Exception or InvalidOperationException or IOException)
        {
            throw new FrameSourceException(FrameSourceProblem.NoEngine, $"{program}: {exc.Message}", exc);
        }
    }

    private static string GetLastLine(string text) => text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).LastOrDefault("");

    /// <summary>
    /// Video opened by ffmpeg. The program is started for every frame.
    /// </summary>
    private sealed class FfmpegFrameSource(FfmpegFrameEngine engine, string path, FfmpegVideoInfo video) : IFrameSource
    {
        private const int MaxParallelism = 3;

        /// <summary>
        /// Films with a bigger height use another colour matrix than television.
        /// </summary>
        private const int MaxTelevisionHeight = 576;

        /// <summary>
        /// There can be no frame at the very end of a file.
        /// </summary>
        private const int MaxStepsBack = 3;

        private static readonly TimeSpan CaptureLimit = TimeSpan.FromSeconds(40);
        private static readonly TimeSpan StepBack = TimeSpan.FromSeconds(1);

        /// <summary>
        /// Conversion to the usual dynamic range. Some builds of ffmpeg do not contain these filters.
        /// </summary>
        private const string ToneMapping = "zscale=t=linear:npl=100,format=gbrpf32le,zscale=p=bt709,tonemap=tonemap=hable:desat=0,zscale=t=bt709:m=bt709:r=tv,format=yuv420p,";

        private bool _isToneMapped = video.IsHdr;

        public VideoInfo Info => video.Info;

        public int Parallelism { get; } = Math.Clamp(Environment.ProcessorCount / 3, 1, MaxParallelism);

        public async Task<FramePicture> CaptureAsync(TimeSpan position, int maxSize, CancellationToken cancellationToken)
        {
            for (var step = 0; ; step++)
            {
                // The program gives the first frame which starts not earlier than the given time, so the time is a half of a frame less
                var (start, time) = GetFrameTime(position);
                var result = await RunAsync(start, maxSize, cancellationToken);

                if (result.Output.Length > 0)
                {
                    return new FramePicture(time, result.Output);
                }

                if (result.ExitCode != 0 || step == MaxStepsBack || position <= TimeSpan.Zero)
                {
                    throw new FrameSourceException(FrameSourceProblem.Broken, GetLastLine(result.Error));
                }

                position = position > StepBack ? position - StepBack : TimeSpan.Zero;
            }
        }

        private (TimeSpan Start, TimeSpan Time) GetFrameTime(TimeSpan position)
        {
            if (Info.FrameRate <= 0)
            {
                return (position, position);
            }

            var index = Math.Floor(position.TotalSeconds * Info.FrameRate + 0.001);
            return (TimeSpan.FromSeconds(Math.Max(0, (index - 0.5) / Info.FrameRate)), TimeSpan.FromSeconds(index / Info.FrameRate));
        }

        private async Task<ProcessResult> RunAsync(TimeSpan start, int maxSize, CancellationToken cancellationToken)
        {
            var isToneMapped = _isToneMapped;
            var result = await engine.RunAsync(GetArguments(start, maxSize, isToneMapped), CaptureLimit, cancellationToken);

            if (isToneMapped && result is { ExitCode: not 0, Output.Length: 0 })
            {
                FileLog.Write("Warning", nameof(FfmpegFrameEngine), GetLastLine(result.Error));
                _isToneMapped = false;
                result = await engine.RunAsync(GetArguments(start, maxSize, false), CaptureLimit, cancellationToken);
            }

            return result;
        }

        private string[] GetArguments(TimeSpan start, int maxSize, bool isToneMapped)
        {
            var scale = Math.Min(1, (double)maxSize / Math.Max(Info.Width, Info.Height));
            var (width, height) = (Math.Max(1, (int)Math.Round(Info.Width * scale)), Math.Max(1, (int)Math.Round(Info.Height * scale)));

            // Files made of HD films often do not describe their colours, and the program would use the matrix of old television
            var matrix = !video.HasColorMatrix && Info.Height > MaxTelevisionHeight ? ":in_color_matrix=bt709" : "";

            return
            [
                "-hide_banner", "-loglevel", "error", "-nostdin",
                "-ss", start.TotalSeconds.ToString("0.######", CultureInfo.InvariantCulture),
                "-i", path,
                "-an", "-sn", "-dn",
                "-frames:v", "1",
                "-vf", $"{(isToneMapped ? ToneMapping : "")}scale={width}:{height}{matrix},setsar=1",
                "-c:v", "bmp", "-pix_fmt", "bgr24",
                "-f", "image2pipe", "pipe:1"
            ];
        }

        public void Dispose() { }
    }
}
