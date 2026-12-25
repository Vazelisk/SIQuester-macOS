using SIQuester.ViewModel;
using System.IO.Enumeration;
using System.Text;

namespace SIQuester.Mac.Tools.Wizards.Table;

/// <summary>
/// Finds media files by names written in a table.
/// </summary>
internal sealed class MediaLibrary
{
    private readonly ILookup<string, MediaFile> _names;
    private readonly ILookup<string, MediaFile> _titles;
    private readonly ILookup<string, MediaFile> _questions;
    private readonly ILookup<string, MediaFile> _folders;

    /// <summary>
    /// Library without files.
    /// </summary>
    public static MediaLibrary Empty { get; } = new([]);

    /// <summary>
    /// All files of the library.
    /// </summary>
    public IReadOnlyList<MediaFile> Files { get; }

    /// <param name="files">Files in the natural order.</param>
    public MediaLibrary(IReadOnlyList<MediaFile> files)
    {
        Files = files;
        _names = files.ToLookup(file => file.Name, StringComparer.OrdinalIgnoreCase);
        _titles = files.ToLookup(file => file.Title, StringComparer.OrdinalIgnoreCase);
        _questions = files.ToLookup(file => FrameName.Parse(file.Title).Key, StringComparer.OrdinalIgnoreCase);
        _folders = files.Where(file => file.Folders.Count > 0).ToLookup(file => file.Folders[^1], StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Creates a library from media files of an opened package.
    /// </summary>
    /// <remarks>
    /// Unpacks files which have not been unpacked yet, so it must not be called from the UI thread.
    /// </remarks>
    public static MediaLibrary Create(IEnumerable<(MediaStorageViewModel Storage, MediaItemViewModel Item)> items)
    {
        var files = new List<MediaFile>();

        foreach (var (storage, item) in items)
        {
            if (SIPackages.CollectionNames.TryGetContentType(storage.Name) is not { } contentType)
            {
                continue;
            }

            try
            {
                var media = storage.Wrap(item.Model.Name);
                files.Add(new MediaFile(media.Uri, contentType, media.StreamLength, name: item.Model.Name));
            }
            catch (IOException)
            {
                // The file is broken: it will be reported as missing if the table refers to it
            }
        }

        files.Sort(MediaFolderScanner.Compare);
        return new MediaLibrary(files);
    }

    /// <summary>
    /// Finds files by a reference.
    /// </summary>
    /// <remarks>
    /// The exact name goes first: packages can contain files whose names look like masks or differ by letter case only.
    /// </remarks>
    /// <param name="reference">
    /// File name with or without extension, relative path, mask ("film01_*"), or a common name of several frames ("film01" for film01_1, film01_2...).
    /// </param>
    /// <param name="contentType">Required content type or null for any type.</param>
    public IReadOnlyList<MediaFile> Find(string reference, string? contentType = null)
    {
        if (Filter(_names[reference]).FirstOrDefault(file => file.Name == reference) is { } exactFile)
        {
            return [exactFile];
        }

        var value = reference.Trim().Normalize(NormalizationForm.FormC).Replace('\\', '/').Trim('/');

        if (value.Length == 0)
        {
            return [];
        }

        if (value.Contains('*') || value.Contains('?'))
        {
            var mask = value[(value.LastIndexOf('/') + 1)..];
            return Filter(Files.Where(file => FileSystemName.MatchesSimpleExpression(mask, file.Name) || FileSystemName.MatchesSimpleExpression(mask, file.Title)));
        }

        var name = value[(value.LastIndexOf('/') + 1)..];
        var files = Filter(_names[name]);

        if (files.Length > 1 && value.Contains('/'))
        {
            var exactFiles = files.Where(file => $"/{file}".EndsWith($"/{value}", StringComparison.OrdinalIgnoreCase)).ToArray();
            files = exactFiles.Length > 0 ? exactFiles : files;
        }

        if (files.Length == 0)
        {
            files = Filter(_titles[name]);
        }

        if (files.Length > 0)
        {
            return files[..1];
        }

        if (MediaFormats.IsMediaName(name))
        {
            return []; // An exact name must not be replaced with something similar
        }

        files = Filter(_questions[name]);
        return files.Length > 0 ? files : Filter(_folders[name]);

        MediaFile[] Filter(IEnumerable<MediaFile> source) => [.. source.Where(file => contentType == null || file.ContentType == contentType)];
    }
}
