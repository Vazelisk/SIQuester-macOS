using SIPackages.Core;
using SIQuester.ViewModel.Helpers;
using System.Text;

namespace SIQuester.Mac.Tools.Wizards;

/// <summary>
/// Contains files found by <see cref="MediaFolderScanner" />.
/// </summary>
/// <param name="Files">Media files in the natural order.</param>
/// <param name="Skipped">Names of files that cannot be used in a package.</param>
/// <param name="NotDownloaded">Names of files that are kept only in iCloud.</param>
/// <param name="IsLimited">There were too many files, only a part of them is taken.</param>
internal sealed record MediaScanResult(IReadOnlyList<MediaFile> Files, IReadOnlyList<string> Skipped, IReadOnlyList<string> NotDownloaded, bool IsLimited)
{
    public static MediaScanResult Empty { get; } = new([], [], [], false);
}

/// <summary>
/// Finds media files in folders selected by the user.
/// </summary>
internal static class MediaFolderScanner
{
    /// <summary>
    /// Protects from scanning of the whole disk when a wrong folder is selected.
    /// </summary>
    public const int MaxFileCount = 5000;

    private const int MaxDepth = 8;

    /// <summary>
    /// Extension of hidden files which macOS leaves instead of files moved to iCloud: ".film01_1.jpg.icloud".
    /// </summary>
    private const string CloudExtension = ".icloud";

    private static readonly EnumerationOptions Options = CreateOptions(FileAttributes.Hidden | FileAttributes.System);

    private static readonly EnumerationOptions HiddenOptions = CreateOptions(FileAttributes.System);

    private static EnumerationOptions CreateOptions(FileAttributes skippedAttributes) => new()
    {
        RecurseSubdirectories = true,
        MaxRecursionDepth = MaxDepth,
        IgnoreInaccessible = true,
        AttributesToSkip = skippedAttributes,
    };

    /// <summary>
    /// Collects media files from folders (with subfolders) and separate files.
    /// </summary>
    /// <param name="paths">Selected files and folders.</param>
    /// <param name="includeHtml">Take HTML files too.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <exception cref="UnauthorizedAccessException">The selected folder cannot be read.</exception>
    public static MediaScanResult Scan(IReadOnlyCollection<string> paths, bool includeHtml = false, CancellationToken cancellationToken = default)
    {
        // A separate file added to a folder stands next to files of this folder
        var selectedFolders = paths.Where(Directory.Exists).ToArray();
        var root = GetRoot(selectedFolders.Length > 0 ? selectedFolders : paths);
        var files = new Dictionary<string, MediaFile>(StringComparer.Ordinal);
        var skipped = new List<string>();
        var isLimited = false;

        foreach (var folder in selectedFolders)
        {
            // Subfolders without permissions are skipped, but it must be clear why nothing is found in the selected folder
            _ = Directory.EnumerateFileSystemEntries(folder).Any();
        }

        foreach (var path in paths.SelectMany(Enumerate))
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (IsServiceFile(root, path))
            {
                continue;
            }

            if (files.Count == MaxFileCount)
            {
                isLimited = true;
                break;
            }

            var file = new FileInfo(path);

            if (MediaFormats.TryGetContentType(path) is not { } contentType || contentType == ContentTypes.Html && !includeHtml || file.Length == 0)
            {
                skipped.Add(file.Name.Normalize(NormalizationForm.FormC));
                continue;
            }

            files.TryAdd(path, new MediaFile(path, contentType, file.Length, GetFolders(root, path)));
        }

        var result = RemoveCommonFolders([.. files.Values]);
        result.Sort(Compare);
        return new MediaScanResult(result, skipped, [.. selectedFolders.SelectMany(FindNotDownloaded)], isLimited);
    }

    private static IEnumerable<string> FindNotDownloaded(string folder) => Directory.EnumerateFiles(folder, $".*{CloudExtension}", HiddenOptions)
        .Select(path => Path.GetFileNameWithoutExtension(path)[1..].Normalize(NormalizationForm.FormC))
        .Where(name => MediaFormats.TryGetContentType(name) != null)
        .Order(FileNameComparer.Instance);

    /// <summary>
    /// Orders files by folders and then by names. Files located directly in a folder go before its subfolders.
    /// </summary>
    public static int Compare(MediaFile first, MediaFile second)
    {
        for (var i = 0; i < first.Folders.Count && i < second.Folders.Count; i++)
        {
            var result = FileNameComparer.Instance.Compare(first.Folders[i], second.Folders[i]);

            if (result != 0)
            {
                return result;
            }
        }

        return first.Folders.Count != second.Folders.Count
            ? first.Folders.Count.CompareTo(second.Folders.Count)
            : FileNameComparer.Instance.Compare(first.Name, second.Name);
    }

    private static IEnumerable<string> Enumerate(string path) =>
        Directory.Exists(path) ? Directory.EnumerateFiles(path, "*", Options) : File.Exists(path) ? [path] : [];

    /// <summary>
    /// Gets the folder which contains everything that has been selected.
    /// </summary>
    private static string GetRoot(IReadOnlyCollection<string> paths)
    {
        if (paths.Count == 1 && Directory.Exists(paths.First()))
        {
            return paths.First();
        }

        var parents = paths.Select(path => Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(path)) ?? "").Distinct().ToArray();

        if (parents.Length == 0)
        {
            return "";
        }

        var root = parents[0];

        while (root.Length > 0 && !parents.All(parent => IsInside(root, parent)))
        {
            root = Path.GetDirectoryName(root) ?? "";
        }

        return root;
    }

    private static bool IsInside(string root, string folder) =>
        folder == root || folder.StartsWith(Path.TrimEndingDirectorySeparator(root) + Path.DirectorySeparatorChar, StringComparison.Ordinal);

    private static string[] GetFolders(string root, string path)
    {
        var folder = Path.GetDirectoryName(path) ?? "";
        var relative = root.Length > 0 ? Path.GetRelativePath(root, folder) : folder;

        return relative == "." || relative.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(relative)
            ? []
            : [.. relative.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries).Select(name => name.Normalize(NormalizationForm.FormC))];
    }

    /// <summary>
    /// Hidden files and files created by operating systems. Users do not see them, so they are not even mentioned.
    /// </summary>
    private static bool IsServiceFile(string root, string path)
    {
        var name = Path.GetFileName(path);

        return name.StartsWith('.')
            || name.Equals("Thumbs.db", StringComparison.OrdinalIgnoreCase)
            || name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)
            || GetFolders(root, path).Any(folder => folder.StartsWith('.') || folder == "__MACOSX");
    }

    /// <summary>
    /// Removes outer folders that contain all files: they say nothing about the structure of the package.
    /// </summary>
    private static List<MediaFile> RemoveCommonFolders(List<MediaFile> files)
    {
        // Posters are often kept in a separate folder near the folder with frames
        var posters = PosterFinder.Find(files);
        var frames = files.Where(file => !posters.ContainsKey(file)).ToArray();

        if (frames.Length == 0)
        {
            return files;
        }

        var common = 0;

        while (frames.All(file => file.Folders.Count > common && file.Folders[common] == frames[0].Folders[common]))
        {
            common++;
        }

        return common == 0
            ? files
            : [.. files.Select(file => posters.ContainsKey(file) ? file : new MediaFile(file.Path, file.ContentType, file.Length, [.. file.Folders.Skip(common)]))];
    }
}
