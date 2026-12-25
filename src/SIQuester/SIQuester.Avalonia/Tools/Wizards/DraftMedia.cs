using SIPackages;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Tools.Wizards;

/// <summary>
/// Media file which will be added to the package.
/// </summary>
/// <param name="Source">Source file.</param>
/// <param name="Name">Name in the package. References in questions use it.</param>
internal sealed record DraftMediaFile(MediaFile Source, string Name);

/// <summary>
/// Collects media files used in questions and gives them unique names.
/// </summary>
internal sealed class DraftMedia
{
    private const int MaxNameLength = 100;

    private readonly HashSet<string> _repeatedNames;
    private readonly Dictionary<MediaFile, DraftMediaFile> _files = [];
    private readonly Dictionary<(string ContentType, string Name), DraftMediaFile> _names = [];

    /// <summary>
    /// Files in the order in which they have been added.
    /// </summary>
    public IReadOnlyCollection<DraftMediaFile> Files => _files.Values;

    /// <param name="sourceFiles">All files which can be added. Files with equal names get names of their folders.</param>
    public DraftMedia(IEnumerable<MediaFile> sourceFiles) => _repeatedNames =
    [
        .. sourceFiles
            .GroupBy(file => (file.ContentType, GetSafeName(file.Name).ToLowerInvariant()))
            .Where(group => group.Count() > 1)
            .Select(group => group.Key.Item2)
    ];

    /// <summary>
    /// Adds the file. The same file is added only once.
    /// </summary>
    public DraftMediaFile Add(MediaFile file)
    {
        if (_files.TryGetValue(file, out var result))
        {
            return result;
        }

        result = new DraftMediaFile(file, GetUniqueName(file));
        _files[file] = result;
        _names[GetKey(file.ContentType, result.Name)] = result;
        return result;
    }

    /// <summary>
    /// Finds a file used by the content item.
    /// </summary>
    public DraftMediaFile? Find(ContentItem item) => item.IsRef ? _names.GetValueOrDefault(GetKey(item.Type, item.Value)) : null;

    /// <summary>
    /// Names which differ by letter case only are considered equal: such packages cannot be unpacked on Windows and macOS.
    /// </summary>
    private static (string, string) GetKey(string contentType, string name) => (contentType, name.ToLowerInvariant());

    private string GetUniqueName(MediaFile file)
    {
        var safeName = file.IsPackageFile ? file.Name : GetSafeName(file.Name);
        var name = safeName;

        if (_repeatedNames.Contains(safeName.ToLowerInvariant()))
        {
            // Files 1.jpg, 2.jpg... are usual for folders with questions: "Титаник_1.jpg" is more useful than "1_37.jpg"
            for (var count = 1; count <= file.Folders.Count; count++)
            {
                name = GetSafeName(string.Join('_', file.Folders.TakeLast(count).Append(file.Name)));

                if (!IsUsed(name))
                {
                    return name;
                }
            }
        }

        for (var index = 2; IsUsed(name); index++)
        {
            name = $"{Path.GetFileNameWithoutExtension(safeName)}_{index}{Path.GetExtension(safeName)}";
        }

        return name;

        bool IsUsed(string value) => _names.ContainsKey(GetKey(file.ContentType, value));
    }

    /// <summary>
    /// Makes a file name which is valid on all platforms and in the game.
    /// </summary>
    internal static string GetSafeName(string fileName)
    {
        var name = MediaStorageViewModel.GetPortableName(MediaFormats.GetPackageFileName(fileName));
        var extension = Path.GetExtension(name).ToLowerInvariant();
        var title = Path.GetFileNameWithoutExtension(name).Trim().TrimEnd('.', ' ');

        if (title.Length > MaxNameLength)
        {
            // A character from an additional Unicode plane must not be divided
            title = title[..(char.IsHighSurrogate(title[MaxNameLength - 1]) ? MaxNameLength - 1 : MaxNameLength)].TrimEnd('.', ' ');
        }

        return (title.Length == 0 ? "file" : title) + extension;
    }
}
