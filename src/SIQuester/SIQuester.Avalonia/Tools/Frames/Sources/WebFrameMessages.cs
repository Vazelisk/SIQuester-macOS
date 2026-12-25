using System.Text.Json;
using System.Text.Json.Serialization;

namespace SIQuester.Mac.Tools.Frames.Sources;

/// <summary>
/// Command for the page which takes frames.
/// </summary>
/// <param name="Type">Command name: open, capture, close.</param>
/// <param name="Source">Identifier of the video in the page.</param>
internal sealed record WebFrameCommand(string Type, int Source)
{
    /// <summary>
    /// Identifier which is returned in the answer.
    /// </summary>
    public int Request { get; init; }

    /// <summary>
    /// Page which must execute the command. A page loaded later ignores it.
    /// </summary>
    public string? Page { get; init; }

    /// <summary>
    /// Address of the video file.
    /// </summary>
    public string? Url { get; init; }

    /// <summary>
    /// Moment in seconds.
    /// </summary>
    public double? Time { get; init; }

    /// <summary>
    /// Maximum width and height of the picture.
    /// </summary>
    public int? MaxSize { get; init; }

    /// <summary>
    /// JPEG quality from 0 to 1.
    /// </summary>
    public double? Quality { get; init; }
}

/// <summary>
/// Message of the page which takes frames.
/// </summary>
internal sealed record WebFrameMessage
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    /// <summary>
    /// Message name: ready, visibility, activated, closed, opened, frame, failed.
    /// </summary>
    public string Type { get; init; } = "";

    /// <summary>
    /// Identifier of the command.
    /// </summary>
    public int Request { get; init; }

    /// <summary>
    /// Identifier of the page. It is different after every loading.
    /// </summary>
    public string? Page { get; init; }

    /// <summary>
    /// The page is not visible: its window is minimized or covered by other windows.
    /// </summary>
    public bool IsHidden { get; init; }

    public string? UserAgent { get; init; }

    /// <summary>
    /// Duration of the video in seconds.
    /// </summary>
    public double Duration { get; init; }

    public double FrameRate { get; init; }

    public int Width { get; init; }

    public int Height { get; init; }

    /// <summary>
    /// Exact time of the frame in seconds.
    /// </summary>
    public double Time { get; init; }

    /// <summary>
    /// Number of the part of the picture.
    /// </summary>
    public int Part { get; init; }

    /// <summary>
    /// Number of all parts of the picture.
    /// </summary>
    public int Count { get; init; }

    /// <summary>
    /// Part of the picture file in the Base64 format.
    /// </summary>
    public string? Data { get; init; }

    /// <summary>
    /// Error code of the media element.
    /// </summary>
    public int Code { get; init; }

    /// <summary>
    /// Error text.
    /// </summary>
    public string? Message { get; init; }

    public static string Serialize(WebFrameCommand command) => JsonSerializer.Serialize(command, Options);

    public static WebFrameMessage? Parse(string text) => JsonSerializer.Deserialize<WebFrameMessage>(text, Options);
}
