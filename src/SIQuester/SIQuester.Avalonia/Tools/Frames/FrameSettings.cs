using SIQuester.Mac.Services;
using SIQuester.Model;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SIQuester.Mac.Tools.Frames;

/// <summary>
/// Settings of the tool which takes frames from films. They are remembered between launches of the application.
/// </summary>
internal sealed record FrameSettings
{
    private const string FileName = "frames.json";

    private const int DefaultSeconds = 5;

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };

    /// <summary>
    /// Number of frames in a question.
    /// </summary>
    public int Count { get; init; } = 6;

    public FrameDistribution Distribution { get; init; }

    /// <summary>
    /// Skipped part at the beginning of a film in percents.
    /// </summary>
    public int SkipStart { get; init; } = 3;

    /// <summary>
    /// Skipped part at the end of a film in percents.
    /// </summary>
    public int SkipEnd { get; init; } = 8;

    /// <summary>
    /// Maximum width and height of pictures.
    /// </summary>
    public int MaxSize { get; init; } = 1920;

    /// <summary>
    /// JPEG quality.
    /// </summary>
    public int Quality { get; init; } = 85;

    /// <summary>
    /// Time of showing a picture in seconds. Null until the user changes it.
    /// </summary>
    public int? Seconds { get; init; }

    /// <summary>
    /// Cut black bars around the picture.
    /// </summary>
    public bool CutBars { get; init; } = true;

    /// <summary>
    /// Show the title together with the poster in the answer.
    /// </summary>
    public bool ShowTitle { get; init; } = true;

    /// <summary>
    /// Number of questions in a theme after which the next theme is filled. Zero means no limit, null - the usual number of the package.
    /// </summary>
    public int? QuestionsPerTheme { get; init; }

    /// <summary>
    /// Path to ffmpeg selected by the user.
    /// </summary>
    public string? FfmpegPath { get; init; }

    /// <summary>
    /// Folder from which films were opened last time.
    /// </summary>
    public string? Folder { get; init; }

    [JsonIgnore]
    public FrameFormat Format => new(MaxSize, Quality);

    /// <summary>
    /// Time of showing a picture.
    /// </summary>
    [JsonIgnore]
    public int ActualSeconds => Seconds ?? (AppSettings.Default.UseImageDuration ? AppSettings.Default.ImageDurationSeconds : DefaultSeconds);

    private static string FilePath => Path.Combine(AppEnvironment.DataFolder, FileName);

    public static FrameSettings Load()
    {
        try
        {
            return File.Exists(FilePath) ? (JsonSerializer.Deserialize<FrameSettings>(File.ReadAllText(FilePath), Options) ?? new FrameSettings()).Validate() : new FrameSettings();
        }
        catch (Exception exc) when (exc is IOException or UnauthorizedAccessException or JsonException)
        {
            FileLog.Write("Warning", nameof(FrameSettings), exc.Message);
            return new FrameSettings();
        }
    }

    /// <summary>
    /// The file could be changed by hand.
    /// </summary>
    private FrameSettings Validate() => this with
    {
        Count = Math.Clamp(Count, 1, FrameLimits.MaxCount),
        SkipStart = Math.Clamp(SkipStart, 0, FrameLimits.MaxSkip),
        SkipEnd = Math.Clamp(SkipEnd, 0, FrameLimits.MaxSkip),
        MaxSize = Math.Clamp(MaxSize, FrameLimits.MinSize, FrameLimits.MaxSize),
        Quality = Math.Clamp(Quality, FrameLimits.MinQuality, 100),
        Seconds = Seconds == null ? null : Math.Clamp(Seconds.Value, 0, FrameLimits.MaxSeconds),
        QuestionsPerTheme = QuestionsPerTheme == null ? null : Math.Max(0, QuestionsPerTheme.Value),
    };

    public void Save()
    {
        try
        {
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Options));
        }
        catch (Exception exc) when (exc is IOException or UnauthorizedAccessException)
        {
            FileLog.Write("Warning", nameof(FrameSettings), exc.Message);
        }
    }
}

/// <summary>
/// Limits of settings.
/// </summary>
internal static class FrameLimits
{
    public const int MaxCount = 30;

    public const int MaxSkip = 45;

    public const int MinSize = 320;

    public const int MaxSize = 3840;

    public const int MinQuality = 40;

    public const int MaxSeconds = 120;
}
