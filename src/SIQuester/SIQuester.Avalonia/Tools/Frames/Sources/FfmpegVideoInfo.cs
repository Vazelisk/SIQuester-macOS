using System.Globalization;
using System.Text.RegularExpressions;

namespace SIQuester.Mac.Tools.Frames.Sources;

/// <summary>
/// Description of a video printed by ffmpeg.
/// </summary>
/// <param name="Info">Duration, size and frame rate.</param>
/// <param name="HasColorMatrix">Does the file tell how its colours must be converted.</param>
/// <param name="IsHdr">Does the video have a high dynamic range. Without a conversion its frames look faded.</param>
internal sealed partial record FfmpegVideoInfo(VideoInfo Info, bool HasColorMatrix, bool IsHdr)
{
    [GeneratedRegex(@"Duration:\s*(\d+):(\d{2}):(\d{2}(?:\.\d+)?)", RegexOptions.CultureInvariant)]
    private static partial Regex DurationPattern { get; }

    /// <summary>
    /// Covers are also described as video streams.
    /// </summary>
    [GeneratedRegex(@"^\s*Stream #.*?: Video: (?<text>(?!.*\(attached pic\)).+)$", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex StreamPattern { get; }

    [GeneratedRegex(@"[ ,](\d{2,5})x(\d{2,5})(?=[ ,\[]|$)", RegexOptions.CultureInvariant)]
    private static partial Regex SizePattern { get; }

    /// <summary>
    /// Proportions of a point: DVD pictures are stretched when they are shown.
    /// </summary>
    [GeneratedRegex(@"SAR (\d+):(\d+)", RegexOptions.CultureInvariant)]
    private static partial Regex ProportionsPattern { get; }

    [GeneratedRegex(@"([\d.]+)(k?) (?:fps|tbr)", RegexOptions.CultureInvariant)]
    private static partial Regex FrameRatePattern { get; }

    [GeneratedRegex(@"rotation of (-?[\d.]+) degrees", RegexOptions.CultureInvariant)]
    private static partial Regex RotationPattern { get; }

    [GeneratedRegex(@"\((?:(?:tv|pc), )?(?:bt|smpte|fcc|ycgco)", RegexOptions.CultureInvariant)]
    private static partial Regex ColorMatrixPattern { get; }

    /// <summary>
    /// Reads the description.
    /// </summary>
    /// <returns>Description or null if there is no video in the file.</returns>
    public static FfmpegVideoInfo? Parse(string text)
    {
        if (StreamPattern.Match(text) is not { Success: true } match || SizePattern.Match(match.Groups["text"].Value) is not { Success: true } size)
        {
            return null;
        }

        var stream = match.Groups["text"].Value;
        var (width, height) = (GetNumber(size.Groups[1]), GetNumber(size.Groups[2]));

        if (ProportionsPattern.Match(stream) is { Success: true } proportions && GetNumber(proportions.Groups[1]) is > 0 and var x && GetNumber(proportions.Groups[2]) is > 0 and var y)
        {
            width = Math.Round(width * x / y);
        }

        if (RotationPattern.Match(text) is { Success: true } rotation && Math.Abs(GetNumber(rotation.Groups[1])) % 180 == 90)
        {
            (width, height) = (height, width);
        }

        var duration = DurationPattern.Match(text) is { Success: true } time
            ? TimeSpan.FromHours(GetNumber(time.Groups[1])) + TimeSpan.FromMinutes(GetNumber(time.Groups[2])) + TimeSpan.FromSeconds(GetNumber(time.Groups[3]))
            : TimeSpan.Zero;

        var frameRate = FrameRatePattern.Match(stream) is { Success: true } rate ? GetFrameRate(GetNumber(rate.Groups[1]) * (rate.Groups[2].Length > 0 ? 1000 : 1)) : 0;

        return new FfmpegVideoInfo(
            new VideoInfo(duration, (int)width, (int)height, frameRate),
            ColorMatrixPattern.IsMatch(stream),
            stream.Contains("smpte2084", StringComparison.Ordinal) || stream.Contains("arib-std-b67", StringComparison.Ordinal));
    }

    private static double GetNumber(Group group) => double.Parse(group.Value, NumberStyles.Float, CultureInfo.InvariantCulture);

    /// <summary>
    /// The frame rate is printed with two digits: 23.98 means 24000/1001.
    /// </summary>
    private static double GetFrameRate(double value)
    {
        var exact = Math.Ceiling(value) * 1000 / 1001;
        return value > 1000 ? 0 : Math.Abs(exact - value) < 0.006 ? exact : value;
    }
}
