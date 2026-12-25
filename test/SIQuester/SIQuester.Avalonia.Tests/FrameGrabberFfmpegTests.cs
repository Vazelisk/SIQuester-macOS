using NUnit.Framework;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Tools.Frames.Sources;
using SkiaSharp;
using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Works instead of ffmpeg: describes files and draws frames.
/// </summary>
internal sealed class FakeFfmpeg : IProcessRunner
{
    /// <summary>
    /// Description of an ordinary film printed by ffmpeg.
    /// </summary>
    public const string FilmDescription = """
        Input #0, matroska,webm, from 'RIO.2011.mkv':
          Metadata:
            title           : RIO
          Duration: 01:51:07.65, start: 0.000000, bitrate: 10932 kb/s
          Chapters:
            Chapter #0:0: start 0.000000, end 341.340000
          Stream #0:0(eng): Video: h264 (High), yuv420p(tv, bt709, progressive), 1920x800 [SAR 1:1 DAR 12:5], 23.98 fps, 23.98 tbr, 1k tbn (default)
          Stream #0:1(rus): Audio: ac3, 48000 Hz, 5.1(side), fltp, 640 kb/s (default)
          Stream #0:2: Video: mjpeg (Baseline), yuvj420p(pc, bt470bg/unknown/unknown), 600x882 [SAR 1:1 DAR 100:147], 90k tbr, 90k tbn (attached pic)
        At least one output file must be specified
        """;

    public ConcurrentQueue<IReadOnlyList<string>> Calls { get; } = [];

    public string Description { get; init; } = FilmDescription;

    /// <summary>
    /// Creates a result for a frame. By default, it is a picture whose colour depends on time.
    /// </summary>
    public Func<double, IReadOnlyList<string>, ProcessResult>? Capture { get; init; }

    /// <summary>
    /// Moments of frames in the order of calls.
    /// </summary>
    public IEnumerable<double> Moments => Calls.Where(call => call.Contains("-ss")).Select(GetMoment);

    private static double GetMoment(IReadOnlyList<string> arguments) =>
        double.Parse(arguments[arguments.Index().First(item => item.Item == "-ss").Index + 1], System.Globalization.CultureInfo.InvariantCulture);

    public static byte[] Draw(double seconds, SKEncodedImageFormat format = SKEncodedImageFormat.Png)
    {
        using var bitmap = new SKBitmap(192, 80);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColor.FromHsv((float)(seconds * 7 % 360), 60, 70));
        canvas.DrawCircle((float)(seconds * 3 % 160) + 16, 40, 24, new SKPaint { Color = SKColors.White });
        canvas.Flush();
        return bitmap.Encode(format, 90).ToArray();
    }

    public Task<ProcessResult> RunAsync(string fileName, IReadOnlyList<string> arguments, TimeSpan timeLimit, CancellationToken cancellationToken)
    {
        Calls.Enqueue(arguments);

        if (!arguments.Contains("-ss"))
        {
            return Task.FromResult(new ProcessResult(1, [], Description));
        }

        var moment = GetMoment(arguments);
        return Task.FromResult(Capture?.Invoke(moment, arguments) ?? new ProcessResult(0, Draw(moment), ""));
    }
}

/// <summary>
/// Checks the engine which uses ffmpeg. The program itself is not required.
/// </summary>
internal sealed class FrameGrabberFfmpegTests
{
    private static async Task<IFrameSource> OpenAsync(FakeFfmpeg ffmpeg) => await new FfmpegFrameEngine("/bin/ffmpeg", ffmpeg).OpenAsync("/films/RIO 2011.mkv", CancellationToken.None);

    [Test]
    public void Description_IsParsed()
    {
        var video = FfmpegVideoInfo.Parse(FakeFfmpeg.FilmDescription)!;

        Assert.That(video.Info.Duration, Is.EqualTo(new TimeSpan(0, 1, 51, 7, 650)));
        Assert.That((video.Info.Width, video.Info.Height), Is.EqualTo((1920, 800)), "The cover is not a film");
        Assert.That(video.Info.FrameRate, Is.EqualTo(24000 / 1001.0));
        Assert.That((video.HasColorMatrix, video.IsHdr), Is.EqualTo((true, false)));
    }

    [TestCase("Video: mpeg2video (Main), yuv420p(tv, top first), 720x576 [SAR 64:45 DAR 16:9], 25 fps, 25 tbr, 90k tbn", 1024, 576, 25, false, false)]
    [TestCase("Video: hevc (Main 10) (hvc1 / 0x31637668), yuv420p10le(tv, bt2020nc/bt2020/smpte2084), 3840x1600 [SAR 1:1 DAR 12:5], 15 kb/s, 23.98 fps, 24k tbn (default)", 3840, 1600, 23.976, true, true)]
    [TestCase("Video: mpeg4 (Advanced Simple Profile) (XVID / 0x44495658), yuv420p, 720x304 [SAR 1:1 DAR 45:19], 2020 kb/s, 25 fps, 25 tbr, 25 tbn", 720, 304, 25, false, false)]
    [TestCase("Video: h264 (High) (avc1 / 0x31637661), yuv420p(progressive), 1280x720, 1205 kb/s, 29.97 fps, 29.97 tbr, 30k tbn (default)", 1280, 720, 29.970, false, false)]
    [TestCase("Video: vp9 (Profile 0), yuv420p(tv, bt709), 1920x1080, SAR 1:1 DAR 16:9, 60 fps, 60 tbr, 1k tbn (default)", 1920, 1080, 60, true, false)]
    public void Streams_OfDifferentFormats_AreParsed(string stream, int width, int height, double rate, bool hasMatrix, bool isHdr)
    {
        var video = FfmpegVideoInfo.Parse($"  Duration: 00:10:00.00, start: 0.000000, bitrate: 1 kb/s\n    Stream #0:0[0x1](und): {stream}\n")!;

        Assert.That((video.Info.Width, video.Info.Height), Is.EqualTo((width, height)));
        Assert.That(video.Info.FrameRate, Is.EqualTo(rate).Within(0.001));
        Assert.That((video.HasColorMatrix, video.IsHdr), Is.EqualTo((hasMatrix, isHdr)));
    }

    [Test]
    public void VerticalVideo_IsTurned()
    {
        var video = FfmpegVideoInfo.Parse("""
              Duration: 00:00:21.55, start: 0.000000, bitrate: 17241 kb/s
              Stream #0:0[0x1](und): Video: h264 (High) (avc1 / 0x31637661), yuv420p(tv, bt709), 1920x1080, 17053 kb/s, 29.98 fps, 29.97 tbr, 600 tbn (default)
                  Side data:
                    displaymatrix: rotation of -90.00 degrees
            """)!;

        Assert.That((video.Info.Width, video.Info.Height), Is.EqualTo((1080, 1920)));
    }

    [TestCase("text.mkv: Invalid data found when processing input")]
    [TestCase("  Duration: 00:03:10.00, start: 0.0, bitrate: 320 kb/s\n  Stream #0:0: Audio: mp3, 44100 Hz, stereo, fltp, 320 kb/s")]
    public async Task FilesWithoutVideo_AreReported(string description)
    {
        var error = await FramePageSession.GetErrorAsync(() => OpenAsync(new FakeFfmpeg { Description = description }));
        Assert.That(error.Problem, Is.EqualTo(FrameSourceProblem.Broken));
        Assert.That(description, Does.EndWith(error.Message));
    }

    [Test]
    public async Task Frame_IsTakenExactly_AndArgumentsAreNotQuoted()
    {
        var ffmpeg = new FakeFfmpeg();
        using var source = await OpenAsync(ffmpeg);

        // The frame number 24000 is shown from 1001 to 1001.04 seconds
        var picture = await source.CaptureAsync(TimeSpan.FromSeconds(1001.02), 960, CancellationToken.None);
        Assert.That(picture.Time.TotalSeconds, Is.EqualTo(1001).Within(0.0001));

        var arguments = ffmpeg.Calls.Last();
        Assert.That(ffmpeg.Moments.Single(), Is.EqualTo(1001 - 0.5 * 1001 / 24000).Within(0.0001), "A half of a frame earlier: the program gives the next frame");
        Assert.That(arguments, Does.Contain("/films/RIO 2011.mkv"));
        Assert.That(arguments, Does.Contain("scale=960:400,setsar=1"));
        Assert.That(arguments.Index().First(item => item.Item == "-ss").Index, Is.LessThan(arguments.Index().First(item => item.Item == "-i").Index), "The program jumps to the place at once");
    }

    [Test]
    public async Task ColoursOfHdVideo_AreConvertedProperly()
    {
        var ffmpeg = new FakeFfmpeg { Description = "Duration: 00:10:00.00\n  Stream #0:0: Video: h264, yuv420p(progressive), 1920x1080, 25 fps" };
        using var source = await OpenAsync(ffmpeg);
        await source.CaptureAsync(TimeSpan.FromSeconds(5), 1920, CancellationToken.None);

        Assert.That(ffmpeg.Calls.Last(), Does.Contain("scale=1920:1080:in_color_matrix=bt709,setsar=1"));
    }

    [Test]
    public async Task Hdr_IsConverted_IfTheProgramCanDoIt()
    {
        var ffmpeg = new FakeFfmpeg
        {
            Description = "Duration: 00:10:00.00\n  Stream #0:0: Video: hevc (Main 10), yuv420p10le(tv, bt2020nc/bt2020/smpte2084), 3840x1600, 24 fps",
            Capture = (moment, arguments) => arguments.Any(argument => argument.Contains("zscale"))
                ? new ProcessResult(234, [], "No such filter: 'zscale'")
                : new ProcessResult(0, FakeFfmpeg.Draw(moment), "")
        };

        using var source = await OpenAsync(ffmpeg);
        Assert.That((await source.CaptureAsync(TimeSpan.FromSeconds(5), 1920, CancellationToken.None)).Data, Is.Not.Empty);
        await source.CaptureAsync(TimeSpan.FromSeconds(6), 1920, CancellationToken.None);

        Assert.That(ffmpeg.Calls.Count(call => call.Any(argument => argument.Contains("zscale"))), Is.EqualTo(1), "The absent filter is not tried again");
    }

    [Test]
    public async Task EndOfFile_WithoutFrames_IsSkipped()
    {
        var ffmpeg = new FakeFfmpeg { Capture = (moment, _) => new ProcessResult(0, moment > 100 ? [] : FakeFfmpeg.Draw(moment), "") };
        using var source = await OpenAsync(ffmpeg);

        Assert.That((await source.CaptureAsync(TimeSpan.FromSeconds(101.5), 1920, CancellationToken.None)).Time.TotalSeconds, Is.EqualTo(99.5).Within(0.05));

        var error = await FramePageSession.GetErrorAsync(() => source.CaptureAsync(TimeSpan.FromSeconds(200), 1920, CancellationToken.None));
        Assert.That(error.Problem, Is.EqualTo(FrameSourceProblem.Broken));
    }

    [Test]
    public async Task ProblemsOfTheProgram_AreReported()
    {
        foreach (var (exception, problem) in new (Exception, FrameSourceProblem)[] { (new TimeoutException(), FrameSourceProblem.NoAnswer), (new Win32Exception(13), FrameSourceProblem.NoEngine) })
        {
            using var source = await OpenAsync(new FakeFfmpeg { Capture = (_, _) => throw exception });
            Assert.That((await FramePageSession.GetErrorAsync(() => source.CaptureAsync(TimeSpan.Zero, 1920, CancellationToken.None))).Problem, Is.EqualTo(problem));
        }
    }

    [Test]
    public void Program_IsLookedForInKnownFolders()
    {
        var name = OperatingSystem.IsWindows() ? "ffmpeg.exe" : "ffmpeg";
        var root = OperatingSystem.IsWindows() ? "C:\\" : "/";
        var (selected, folder) = ($"{root}tools", $"{root}bin");
        var path = string.Join(Path.PathSeparator, "relative", folder, $"{root}empty");

        string? find(string? selectedPath, params string[] files) => FfmpegLocator.Find(selectedPath, path, files.Contains);

        Assert.That(find(null, Path.Combine(folder, name)), Is.EqualTo(Path.Combine(folder, name)));
        Assert.That(find(null, Path.Combine("/opt/homebrew/bin", name)), Is.EqualTo(Path.Combine("/opt/homebrew/bin", name)), "Finder does not pass this folder to programs");
        Assert.That(find(selected, Path.Combine(folder, name), Path.Combine(selected, name)), Is.EqualTo(Path.Combine(selected, name)), "The choice of the user is more important");
        Assert.That(find(selected, Path.Combine(folder, name)), Is.EqualTo(Path.Combine(folder, name)), "The selected program has been removed");
        Assert.That(find(null, Path.Combine("relative", name)), Is.Null);
    }
}

/// <summary>
/// Checks starting of external programs.
/// </summary>
internal sealed class FrameGrabberProcessTests
{
    private static readonly TimeSpan LongTime = TimeSpan.FromSeconds(40);

    /// <summary>
    /// Program which works for half a minute.
    /// </summary>
    private static (string FileName, string[] Arguments) SlowProgram =>
        OperatingSystem.IsWindows() ? ("ping", ["-n", "30", "127.0.0.1"]) : ("/bin/sleep", ["30"]);

    [Test]
    public async Task Output_AndErrors_AreRead()
    {
        // Arguments with spaces and quotes come to the program unchanged
        var (fileName, arguments) = OperatingSystem.IsWindows()
            ? ("powershell", new[] { "-NoProfile", "-Command", "[Console]::Out.Write('two  words'); [Console]::Error.Write('problem'); exit 3" })
            : ("/bin/sh", ["-c", "printf '%s' \"$1\"; printf problem >&2; exit 3", "sh", "two  words"]);

        var result = await new ProcessRunner().RunAsync(fileName, arguments, LongTime, CancellationToken.None);

        Assert.That(System.Text.Encoding.UTF8.GetString(result.Output), Is.EqualTo("two  words"));
        Assert.That((result.ExitCode, result.Error), Is.EqualTo((3, "problem")));
    }

    [Test]
    public async Task SlowProgram_IsStopped_ByTimeAndByTheUser()
    {
        var watch = Stopwatch.StartNew();
        var (fileName, arguments) = SlowProgram;

        Assert.That(async () => await new ProcessRunner().RunAsync(fileName, arguments, TimeSpan.FromMilliseconds(300), CancellationToken.None), Throws.InstanceOf<TimeoutException>());

        using var cancellation = new CancellationTokenSource(300);
        Assert.That(async () => await new ProcessRunner().RunAsync(fileName, arguments, LongTime, cancellation.Token), Throws.InstanceOf<OperationCanceledException>());

        Assert.That(watch.Elapsed, Is.LessThan(TimeSpan.FromSeconds(20)));
        await Task.CompletedTask;
    }

    [Test]
    public void AbsentProgram_IsReported() =>
        Assert.That(async () => await new ProcessRunner().RunAsync(Path.Combine(TestEnvironment.CreateFolder(), "ffmpeg"), [], LongTime, CancellationToken.None), Throws.InstanceOf<Win32Exception>());
}

/// <summary>
/// Checks the choice of the engine.
/// </summary>
internal sealed class FrameEngineSelectorTests
{
    private sealed class FakeEngine(FrameSourceProblem? problem) : IFrameEngine, IFrameSource
    {
        public int Count { get; private set; }

        public VideoInfo Info { get; } = new(TimeSpan.FromMinutes(1), 100, 100, 25);

        public int Parallelism => 1;

        public Task<IFrameSource> OpenAsync(string path, CancellationToken cancellationToken)
        {
            Count++;
            return problem == null ? Task.FromResult<IFrameSource>(this) : throw new FrameSourceException(problem.Value, problem.Value.ToString());
        }

        public Task<FramePicture> CaptureAsync(TimeSpan position, int maxSize, CancellationToken cancellationToken) => throw new NotSupportedException();

        public void Dispose() { }
    }

    private static string CreateFile(string name)
    {
        var path = Path.Combine(TestEnvironment.CreateFolder(), name);
        File.WriteAllText(path, "");
        return path;
    }

    [TestCase("film.mp4", true)]
    [TestCase("film.MOV", true)]
    [TestCase("film.mkv", false)]
    [TestCase("film.avi", false)]
    public async Task EngineOfTheSystem_IsUsedForItsFormats(string name, bool isSystem)
    {
        var (web, ffmpeg) = (new FakeEngine(null), new FakeEngine(null));
        var source = await new FrameEngineSelector(web, () => ffmpeg).OpenAsync(CreateFile(name), CancellationToken.None);

        Assert.That(source, Is.EqualTo(isSystem ? web : ffmpeg));
        Assert.That(web.Count + ffmpeg.Count, Is.EqualTo(1));
    }

    [Test]
    public async Task OtherEngine_IsTried()
    {
        var (web, ffmpeg) = (new FakeEngine(FrameSourceProblem.UnknownFormat), new FakeEngine(null));
        Assert.That(await new FrameEngineSelector(web, () => ffmpeg).OpenAsync(CreateFile("film.mp4"), CancellationToken.None), Is.EqualTo(ffmpeg));

        // Browsers can open some MKV files, so they are tried when there is no ffmpeg
        var browser = new FakeEngine(null);
        Assert.That(await new FrameEngineSelector(browser, () => null).OpenAsync(CreateFile("film.mkv"), CancellationToken.None), Is.EqualTo(browser));
    }

    [Test]
    public async Task Problems_AreReported()
    {
        var web = new FakeEngine(FrameSourceProblem.UnknownFormat);

        var error = await FramePageSession.GetErrorAsync(() => new FrameEngineSelector(web, () => null).OpenAsync(CreateFile("film.mkv"), CancellationToken.None));
        Assert.That(error.Problem, Is.EqualTo(FrameSourceProblem.UnknownFormat));

        error = await FramePageSession.GetErrorAsync(() => new FrameEngineSelector(web, () => new FakeEngine(FrameSourceProblem.Broken)).OpenAsync(CreateFile("film.mp4"), CancellationToken.None));
        Assert.That(error.Problem, Is.EqualTo(FrameSourceProblem.Broken), "ffmpeg knows better what is wrong with the file");

        error = await FramePageSession.GetErrorAsync(() => new FrameEngineSelector(web, () => null).OpenAsync("/absent/film.mp4", CancellationToken.None));
        Assert.That(error.Problem, Is.EqualTo(FrameSourceProblem.NotFound));
    }
}
