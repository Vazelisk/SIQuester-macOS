using SIPackages;
using SIPackages.Core;
using SIPackages.Models;

namespace SIQuester.Mac.Tools.Wizards;

/// <summary>
/// Knows which files can be used in packages.
/// </summary>
internal static class MediaFormats
{
    /// <summary>
    /// Formats which are played by browsers (and by the game) but are not recommended. They are forbidden in packages with quality control.
    /// </summary>
    private static readonly Dictionary<string, string> AdditionalFormats = new()
    {
        [".m4a"] = ContentTypes.Audio,
        [".aac"] = ContentTypes.Audio,
        [".wav"] = ContentTypes.Audio,
        [".ogg"] = ContentTypes.Audio,
        [".oga"] = ContentTypes.Audio,
        [".flac"] = ContentTypes.Audio,
        [".webm"] = ContentTypes.Video,
        [".m4v"] = ContentTypes.Video,
        [".mov"] = ContentTypes.Video,
    };

    private static readonly string[] Categories =
    [
        CollectionNames.ImagesStorageName,
        CollectionNames.AudioStorageName,
        CollectionNames.VideoStorageName,
        CollectionNames.HtmlStorageName,
    ];

    /// <summary>
    /// Detects content type by the file extension. Returns null for files that cannot be used in a package.
    /// </summary>
    public static string? TryGetContentType(string fileName)
    {
        var extension = Path.GetExtension(fileName).ToLowerInvariant();

        if (extension.Length == 0)
        {
            return null;
        }

        foreach (var category in Categories)
        {
            if (Quality.FileExtensions[category].Contains(extension))
            {
                return CollectionNames.TryGetContentType(category);
            }
        }

        return PictureConverter.CanConvert(extension) ? ContentTypes.Image : AdditionalFormats.GetValueOrDefault(extension);
    }

    /// <summary>
    /// Gets extensions of all files that can be used as media of the listed types.
    /// </summary>
    public static IEnumerable<string> GetExtensions(IReadOnlyCollection<string> contentTypes) => Categories
        .SelectMany(category => Quality.FileExtensions[category])
        .Concat(AdditionalFormats.Keys)
        .Concat(PictureConverter.Extensions.Where(PictureConverter.CanConvert))
        .Where(extension => contentTypes.Contains(TryGetContentType($"file{extension}") ?? ""));

    /// <summary>
    /// Does the file name look like a name of a media file.
    /// </summary>
    public static bool IsMediaName(string fileName) =>
        TryGetContentType(fileName) != null || PictureConverter.IsConvertible(Path.GetExtension(fileName).ToLowerInvariant());

    /// <summary>
    /// Is the format allowed in packages with quality control.
    /// </summary>
    public static bool IsRecommended(string fileName, string contentType) =>
        Quality.FileExtensions.TryGetValue(CollectionNames.GetCollectionName(contentType), out var extensions)
        && extensions.Contains(Path.GetExtension(fileName).ToLowerInvariant());

    /// <summary>
    /// Gets recommended maximum file size in bytes.
    /// </summary>
    public static long GetRecommendedLength(string contentType) =>
        Quality.FileSizeMb[CollectionNames.GetCollectionName(contentType)] * 1024L * 1024;

    /// <summary>
    /// Gets a file name under which the file is stored in a package: converted pictures get another extension.
    /// </summary>
    public static string GetPackageFileName(string fileName) =>
        PictureConverter.IsConvertible(Path.GetExtension(fileName).ToLowerInvariant()) ? Path.ChangeExtension(fileName, PictureConverter.TargetExtension) : fileName;
}
