using SIQuester.Model;
using SIQuester.ViewModel.Model;
using System.Text;
using System.Text.Json;

namespace SIQuester.ViewModel.Helpers;

/// <summary>
/// Provides access to auto-saved documents. Each document has its own folder.
/// </summary>
public static class AutoSaveStorage
{
    /// <summary>
    /// File with the package content.
    /// </summary>
    internal const string ContentFileName = "content.xml";

    /// <summary>
    /// File with changes of media files.
    /// </summary>
    private const string ChangesFileName = "changes.json";

    /// <summary>
    /// File with the path of the package.
    /// </summary>
    private const string OriginFileName = "origin.txt";

    private static string TempFolder => Path.Combine(Path.GetTempPath(), AppSettings.ProductName);

    private static string RootFolder => Path.Combine(TempFolder, AppSettings.AutoSaveSimpleFolderName);

    /// <summary>
    /// Gets the auto-save folder of an opened document. It is never shared:
    /// the same package can have an older auto-save that the user has not restored yet.
    /// </summary>
    internal static string GetFolder(string documentId) => Path.Combine(RootFolder, documentId);

    /// <summary>
    /// Gets all auto-saved documents. The oldest one is the first.
    /// </summary>
    internal static DirectoryInfo[] GetFolders()
    {
        var root = new DirectoryInfo(RootFolder);

        return root.Exists
            ? [.. root.GetDirectories().Where(folder => GetContentFile(folder).Exists).OrderBy(folder => GetContentFile(folder).LastWriteTimeUtc)]
            : [];
    }

    private static FileInfo GetContentFile(DirectoryInfo folder) => new(Path.Combine(folder.FullName, ContentFileName));

    /// <summary>
    /// Gets the path of the auto-saved package. It is empty when the package has never been saved by the user.
    /// </summary>
    internal static string GetOriginalPath(DirectoryInfo folder)
    {
        var originFile = Path.Combine(folder.FullName, OriginFileName);
        return File.Exists(originFile) ? File.ReadAllText(originFile) : "";
    }

    /// <summary>
    /// Finds an auto-save of the package.
    /// </summary>
    internal static DirectoryInfo? Find(string path) => GetFolders().LastOrDefault(folder => PathHelper.IsSameFile(GetOriginalPath(folder), path));

    /// <summary>
    /// Writes an auto-save. The previous version stays valid until the new one is completely written.
    /// </summary>
    internal static void Write(string folder, string originalPath, byte[] content, MediaChanges changes)
    {
        Directory.CreateDirectory(folder);

        (string Name, byte[] Data)[] files =
        [
            (OriginFileName, Encoding.UTF8.GetBytes(originalPath)),
            (ChangesFileName, JsonSerializer.SerializeToUtf8Bytes(changes)),
            (ContentFileName, content)
        ];

        // Files are replaced when all of them have been written. If the disk is full, a new list of changes must not appear near old texts
        foreach (var (name, data) in files)
        {
            using var stream = File.Create(GetNewPath(name));
            stream.Write(data);
            stream.Flush(true); // A power failure must not leave an empty file
        }

        foreach (var (name, _) in files)
        {
            File.Move(GetNewPath(name), Path.Combine(folder, name), true);
        }

        string GetNewPath(string name) => Path.Combine(folder, name + ".new");
    }

    /// <summary>
    /// Reads changes of media files.
    /// </summary>
    internal static MediaChanges? TryReadChanges(DirectoryInfo folder)
    {
        var changesFile = Path.Combine(folder.FullName, ChangesFileName);
        return File.Exists(changesFile) ? JsonSerializer.Deserialize<MediaChanges>(File.ReadAllBytes(changesFile)) : null;
    }

    /// <summary>
    /// Deletes temporary files of the application. Auto-saves that have not been restored yet stay together with their media files.
    /// </summary>
    public static void DeleteTempFiles()
    {
        var tempFolder = new DirectoryInfo(TempFolder);

        if (!tempFolder.Exists)
        {
            return;
        }

        var autoSaves = GetFolders();

        if (autoSaves.Length == 0)
        {
            tempFolder.Delete(true);
            return;
        }

        // Names of temporary files are unique
        var usedFiles = autoSaves.SelectMany(GetMediaFiles).Select(path => Path.GetFileName(path)).ToHashSet();

        foreach (var file in tempFolder.GetFiles("*", SearchOption.AllDirectories))
        {
            var isAutoSaved = usedFiles.Contains(file.Name) || autoSaves.Any(folder => folder.FullName == file.DirectoryName);

            if (!isAutoSaved)
            {
                file.Delete();
            }
        }
    }

    private static IEnumerable<string> GetMediaFiles(DirectoryInfo folder) =>
        TryReadChanges(folder) is { } changes
            ? new[] { changes.ImagesChanges, changes.AudioChanges, changes.VideoChanges, changes.HtmlChanges }
                .SelectMany(storage => storage.Added ?? [])
                .Select(file => file.Path)
            : [];
}
