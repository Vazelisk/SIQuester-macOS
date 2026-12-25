using SIPackages;
using SIPackages.Models;
using SIQuester.ViewModel;
using SIQuester.ViewModel.Helpers;

namespace SIQuester.Mac.Tools.MediaOptimizer;

/// <summary>
/// Changes media files of the document together with references to them.
/// </summary>
/// <remarks>
/// Methods which change a single file record several changes: call them inside a complex change of the document history.
/// </remarks>
internal static class MediaEditor
{
    /// <summary>
    /// Replaces images by reduced ones, merges identical files and removes unused files. The whole operation is a single undo step.
    /// </summary>
    /// <param name="document">Document.</param>
    /// <param name="images">Images and their reduced copies.</param>
    /// <param name="duplicates">Duplicates and files which are used instead of them.</param>
    /// <param name="unused">Files to remove.</param>
    public static void Optimize(
        QDocument document,
        IEnumerable<(MediaFile File, ImageResult Result)> images,
        IEnumerable<(MediaFile Duplicate, MediaFile Original)> duplicates,
        IEnumerable<MediaFile> unused)
    {
        using var change = document.OperationsManager.BeginComplexChange();

        foreach (var file in unused)
        {
            file.Storage.DeleteItem.Execute(file.Item);
        }

        foreach (var (duplicate, original) in duplicates)
        {
            Merge(document, duplicate.Storage, duplicate.Item, original.Item);
        }

        foreach (var (file, result) in images)
        {
            if (result.NewPath == null || !file.Storage.Files.Contains(file.Item))
            {
                continue;
            }

            var newName = result.IsConverted ? ImageOptimizer.GetConvertedName(file.Name) : file.Name;
            Replace(file.Storage, file.Item, result.NewPath, newName);
        }

        change.Commit();
    }

    /// <summary>
    /// Can the file be added to the document. The quality control forbids large files.
    /// </summary>
    public static bool IsAllowed(QDocument document, string category, long length) =>
        !document.Package.HasQualityControl || !Quality.FileSizeMb.TryGetValue(category, out var limit) || length <= limit * 1024L * 1024;

    /// <summary>
    /// Replaces the content of the file.
    /// </summary>
    /// <param name="storage">Storage which contains the file.</param>
    /// <param name="item">Replaced file.</param>
    /// <param name="path">Path to the new content.</param>
    /// <param name="newName">New file name.</param>
    public static void Replace(MediaStorageViewModel storage, MediaItemViewModel item, string path, string newName)
    {
        var newItem = storage.ReplaceFile(item, path);

        if (newItem.Name != newName)
        {
            Rename(storage, newItem, newName);
        }
    }

    /// <summary>
    /// Renames the file. References to it are updated by the storage. If the name is occupied, a number is added to it.
    /// </summary>
    public static void Rename(MediaStorageViewModel storage, MediaItemViewModel item, string newName) =>
        // Files with names which differ only by the letter case replace each other after unpacking on macOS and Windows
        item.Model.Name = FileHelper.GenerateUniqueFileName(
            newName,
            name => storage.Files.Any(other => other != item && other.Name.Equals(name, StringComparison.OrdinalIgnoreCase)));

    /// <summary>
    /// Replaces references to the duplicate by references to another file with the same content and removes the duplicate.
    /// </summary>
    public static void Merge(QDocument document, MediaStorageViewModel storage, MediaItemViewModel duplicate, MediaItemViewModel original)
    {
        document.RenameContentReference(CollectionNames.TryGetContentType(storage.Name) ?? storage.Name, duplicate.Name, original.Name);
        storage.DeleteItem.Execute(duplicate);
    }
}
