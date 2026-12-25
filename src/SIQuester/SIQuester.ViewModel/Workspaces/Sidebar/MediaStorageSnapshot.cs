using SIPackages;
using SIQuester.ViewModel.Helpers;
using SIQuester.ViewModel.Model;
using SIQuester.ViewModel.Properties;

namespace SIQuester.ViewModel;

/// <summary>
/// Describes where the content of a storage file is located.
/// </summary>
internal sealed class MediaFileSource
{
    /// <summary>
    /// Name of the file inside the package on disk. It is null when the package does not contain this file.
    /// </summary>
    public string? PackageName { get; set; }

    /// <summary>
    /// File on disk with the same content. New files always have it, files of the package get it when they are unpacked.
    /// </summary>
    public string? LocalPath { get; private set; }

    /// <summary>
    /// Is the local file a temporary copy that belongs to the application. Otherwise, it is a file of the user.
    /// </summary>
    public bool IsOwnCopy { get; private set; }

    /// <summary>
    /// File size in bytes.
    /// </summary>
    public long Length { get; set; }

    /// <summary>
    /// Can the content still be read.
    /// </summary>
    public bool IsAvailable => PackageName != null || File.Exists(LocalPath);

    /// <summary>
    /// Creates a source for a file that belongs to the user.
    /// </summary>
    public static MediaFileSource FromUserFile(string path, long length) => new() { LocalPath = path, Length = length };

    /// <summary>
    /// Forgets the file of the user after its content has been written to the package.
    /// </summary>
    public void ReleaseUserFile()
    {
        if (!IsOwnCopy)
        {
            LocalPath = null;
        }
    }

    /// <summary>
    /// Creates a source for a temporary file of the application.
    /// </summary>
    public static MediaFileSource FromOwnCopy(string path, long length)
    {
        var source = new MediaFileSource { Length = length };
        source.SetOwnCopy(path);
        return source;
    }

    /// <summary>
    /// Assigns a temporary copy of the content.
    /// </summary>
    public void SetOwnCopy(string path)
    {
        ReleaseOwnCopy();
        TempFileUsage.Add(path);

        LocalPath = path;
        IsOwnCopy = true;
    }

    /// <summary>
    /// Stops using the temporary copy.
    /// </summary>
    /// <returns>Path of the copy when nobody needs it any more.</returns>
    public string? ReleaseOwnCopy()
    {
        if (!IsOwnCopy || LocalPath == null)
        {
            return null;
        }

        var path = LocalPath;

        LocalPath = null;
        IsOwnCopy = false;

        return TempFileUsage.Remove(path) ? path : null;
    }
}

/// <summary>
/// Contains storage files at the moment when saving of the package has started.
/// </summary>
/// <param name="Files">All files of the storage.</param>
/// <param name="RemovedNames">Names of files that must be removed from the package.</param>
internal sealed record MediaStorageSnapshot(IReadOnlyList<MediaStorageSnapshot.StoredFile> Files, IReadOnlyList<string> RemovedNames)
{
    /// <summary>
    /// Describes a storage file.
    /// </summary>
    /// <param name="Source">Location of the content. It is changed when the package is saved, so the captured values must be used for writing.</param>
    /// <param name="Name">File name.</param>
    /// <param name="PackageName">Name of the file inside the current package file.</param>
    /// <param name="LocalPath">Path of the file on disk.</param>
    internal sealed record StoredFile(MediaFileSource Source, string Name, string? PackageName, string? LocalPath);

    /// <summary>
    /// New files.
    /// </summary>
    private IEnumerable<StoredFile> Added => Files.Where(file => file.PackageName == null);

    /// <summary>
    /// Renamed files.
    /// </summary>
    private IEnumerable<StoredFile> Renamed => Files.Where(file => file.PackageName != null && file.PackageName != file.Name);

    /// <summary>
    /// Changes a copy of the current package files in accordance with this snapshot.
    /// </summary>
    public async Task ApplyToAsync(DataCollection collection)
    {
        foreach (var name in RemovedNames)
        {
            collection.RemoveFile(name);
        }

        await RenameFilesAsync(collection).ConfigureAwait(false);

        foreach (var file in Added)
        {
            if (!File.Exists(file.LocalPath))
            {
                throw new FileNotFoundException(string.Format(Resources.ObjectNotFound, $"{file.Name} ({file.LocalPath})"), file.LocalPath);
            }

            using var stream = File.OpenRead(file.LocalPath);
            await collection.AddFileAsync(file.Name, stream).ConfigureAwait(false);
        }
    }

    private async Task RenameFilesAsync(DataCollection collection)
    {
        var occupiedNames = new HashSet<string>(collection);
        var waiting = Renamed.Select(file => (OldName: file.PackageName!, NewName: file.Name)).ToList();

        while (waiting.Count > 0)
        {
            var index = waiting.FindIndex(item => !occupiedNames.Contains(item.NewName));

            if (index == -1)
            {
                // Files have exchanged their names: one of them gets a temporary name
                var (oldName, newName) = waiting[0];
                var temporaryName = FileHelper.GenerateUniqueFileName(oldName, occupiedNames.Contains);

                await renameAsync(oldName, temporaryName);
                waiting[0] = (temporaryName, newName);
                continue;
            }

            var item = waiting[index];
            waiting.RemoveAt(index);
            await renameAsync(item.OldName, item.NewName);
        }

        async Task renameAsync(string oldName, string newName)
        {
            try
            {
                await collection.RenameFileAsync(oldName, newName).ConfigureAwait(false);
            }
            catch (InvalidDataException exc)
            {
                throw new InvalidDataException(string.Format(Resources.DamagedMediaFile, newName), exc);
            }

            occupiedNames.Remove(oldName);
            occupiedNames.Add(newName);
        }
    }

    /// <summary>
    /// Checks that the written package contains all files and their size is right.
    /// </summary>
    /// <exception cref="InvalidDataException">A file is missing or has another content.</exception>
    public void Verify(DataCollection collection)
    {
        var names = new HashSet<string>(collection);

        foreach (var file in Files)
        {
            // A file of the user could be changed after it has been added, so its size is not checked
            var isLengthKnown = file.PackageName != null || file.Source.IsOwnCopy;

            // A damaged file is unpacked only partly: its copy is shorter than the previous package told
            var length = file.PackageName == null && File.Exists(file.LocalPath) ? new FileInfo(file.LocalPath).Length : file.Source.Length;

            if (!names.Contains(file.Name) || isLengthKnown && collection.GetFileLength(file.Name) != length)
            {
                throw new InvalidDataException(string.Format(Resources.ObjectNotFound, file.Name));
            }
        }
    }

    /// <summary>
    /// Gets description of unsaved changes.
    /// </summary>
    public StorageChanges GetChanges() => new()
    {
        Added = [.. Added.Select(file => new AddedFile(file.LocalPath ?? "", file.Name))],
        Removed = [.. RemovedNames],
        Renamed = [.. Renamed.Select(file => new RenamedFile(file.PackageName!, file.Name))]
    };
}
