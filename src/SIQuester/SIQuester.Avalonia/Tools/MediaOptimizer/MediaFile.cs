using SIPackages;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Tools.MediaOptimizer;

/// <summary>
/// Describes a media file of the document, including files which have not been saved to the package yet.
/// </summary>
/// <param name="Storage">Storage which contains the file.</param>
/// <param name="Item">Storage item.</param>
/// <param name="Name">File name in the package.</param>
/// <param name="Length">File size in bytes.</param>
internal sealed record MediaFile(MediaStorageViewModel Storage, MediaItemViewModel Item, string Name, long Length)
{
    /// <summary>
    /// Path to a local copy of the file. It is null if the file has not been unpacked or cannot be read.
    /// </summary>
    public string? Path { get; init; }

    /// <summary>
    /// Name of the package folder: Images, Audio, Video, Html.
    /// </summary>
    public string Category => Item.Type;

    /// <summary>
    /// Type of content items which can use the file.
    /// </summary>
    public string ContentType => CollectionNames.TryGetContentType(Category) ?? Category;

    /// <summary>
    /// Opens the file. It is unpacked to the temporary folder when it is required for the first time.
    /// </summary>
    public Stream? Open() => Storage.TryGetStreamInfo(Name)?.Stream;

    /// <summary>
    /// Gets all files of the document. Must be called in the UI thread. The files themselves are not read.
    /// </summary>
    public static IReadOnlyList<MediaFile> GetAll(QDocument document) =>
    [
        .. new[] { document.Images, document.Audio, document.Video, document.Html }
            .SelectMany(storage => storage.Files.Select(item => new MediaFile(storage, item, item.Name, storage.GetLength(item.Name))))
    ];

    /// <summary>
    /// Gets all files of the document and unpacks them. Must be called in the UI thread, does not block it.
    /// </summary>
    public static Task<IReadOnlyList<MediaFile>> LoadAsync(QDocument document, CancellationToken cancellationToken = default)
    {
        var files = GetAll(document);

        return Task.Run<IReadOnlyList<MediaFile>>(
            () =>
            {
                var result = new List<MediaFile>(files.Count);

                foreach (var file in files)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    result.Add(file.Unpack());
                }

                return result;
            },
            cancellationToken);
    }

    private MediaFile Unpack()
    {
        try
        {
            return this with { Path = Storage.Wrap(Name).Uri };
        }
        catch (Exception exc) when (exc is IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException)
        {
            return this; // The file is damaged. Users of the list tell about it themselves
        }
    }
}
