using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Tools.MediaOptimizer;
using SIQuester.Mac.Tools.Wizards.Table;

namespace SIQuester.Mac.Tools.Wizards.Views;

/// <summary>
/// Media file of a question in the preview.
/// </summary>
internal sealed class FrameItem : WizardOptions, IEquatable<FrameItem>
{
    private bool _isSelected;

    /// <summary>
    /// Source file. Null for links and missing files.
    /// </summary>
    public MediaFile? File { get; }

    public string Name { get; }

    /// <summary>
    /// Path to the local file. External links are not loaded by the preview.
    /// </summary>
    public string? Path { get; }

    public string ContentType { get; }

    public bool IsImage => ContentType == ContentTypes.Image;

    public bool IsAudio => ContentType == ContentTypes.Audio;

    public bool IsVideo => ContentType == ContentTypes.Video;

    public bool IsHtml => ContentType == ContentTypes.Html;

    /// <summary>
    /// The file has not been found.
    /// </summary>
    public bool IsMissing { get; }

    /// <summary>
    /// Duration in seconds. Empty if it is not set.
    /// </summary>
    public string Duration { get; }

    public string ToolTip { get; }

    public bool IsSelected
    {
        get => _isSelected;
        set => Set(ref _isSelected, value);
    }

    public FrameItem(ContentItem item, MediaFile? file)
    {
        File = file;
        ContentType = item.Type;
        Name = file?.Name ?? item.Value;
        IsMissing = file == null && item.IsRef;
        Path = file?.Path;
        Duration = item.Duration > TimeSpan.Zero ? CellFormats.FormatDuration(item.Duration) : "";
        ToolTip = file == null ? Name : $"{Name}, {FileSize.Format(file.Length)}";
    }

    public bool Equals(FrameItem? other) =>
        other != null && File == other.File && Name == other.Name && Path == other.Path && ContentType == other.ContentType && Duration == other.Duration && IsMissing == other.IsMissing;

    public override bool Equals(object? obj) => Equals(obj as FrameItem);

    public override int GetHashCode() => HashCode.Combine(Name, ContentType, Duration);
}
