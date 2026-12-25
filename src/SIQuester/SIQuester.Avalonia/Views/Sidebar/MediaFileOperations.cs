using Avalonia.Input;
using Avalonia.Platform.Storage;
using SIPackages.Models;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tools.MediaOptimizer;
using SIQuester.Model;
using SIQuester.ViewModel;
using SIQuester.ViewModel.Helpers;
using SIQuester.ViewModel.PlatformSpecific;
using System.Collections.Concurrent;
using Resources = SIQuester.ViewModel.Properties.Resources;

namespace SIQuester.Mac.Views.Sidebar;

/// <summary>
/// Operations with files of a media storage. Every operation is a single undo step.
/// </summary>
internal static class MediaFileOperations
{
    /// <summary>
    /// Number of file names listed in a question to the user.
    /// </summary>
    private const int MaxFilesInMessage = 20;

    /// <summary>
    /// Asks the user for files and adds them.
    /// </summary>
    public static IReadOnlyList<MediaItemViewModel> AddFromDialog(QDocument document, MediaStorageViewModel storage)
    {
        EditCommands.Flush();

        // The command of the view model asks for files itself, but then every file is a separate undo step
        var files = PlatformManager.Instance.ShowMediaOpenUI(storage.Name, !document.Package.HasQualityControl);
        return files == null ? [] : Add(document, storage, files);
    }

    /// <summary>
    /// Adds files. Files that cannot be added are reported in one message.
    /// </summary>
    public static IReadOnlyList<MediaItemViewModel> Add(QDocument document, MediaStorageViewModel storage, IEnumerable<string> files)
    {
        var added = new List<MediaItemViewModel>();
        var errors = new List<string>();

        DocumentCommands.Edit(document, () =>
        {
            foreach (var file in files)
            {
                try
                {
                    added.Add(storage.AddFile(file));
                }
                catch (Exception exc) when (exc is InvalidOperationException or IOException or UnauthorizedAccessException)
                {
                    errors.Add(exc.GetDescription());
                }
            }
        });

        ShowErrors(errors);
        return added;
    }

    /// <summary>
    /// Adds files dropped to the storage. Only files of the right type are accepted, folders are replaced with their files.
    /// </summary>
    public static IReadOnlyList<MediaItemViewModel> AddDropped(QDocument document, MediaStorageViewModel storage, IEnumerable<string> paths)
    {
        var extensions = Quality.FileExtensions[storage.Name];

        bool isSupported(string path) => extensions.Contains(Path.GetExtension(path).ToLowerInvariant());

        var files = new List<string>();
        var wrongFiles = new List<string>();

        foreach (var path in paths)
        {
            if (Directory.Exists(path))
            {
                files.AddRange(Directory.EnumerateFiles(path).Where(isSupported).Order(FileNameComparer.Instance));
            }
            else
            {
                (isSupported(path) ? files : wrongFiles).Add(path);
            }
        }

        var added = files.Count > 0 ? Add(document, storage, files) : [];

        if (wrongFiles.Count > 0 || files.Count == 0)
        {
            var names = string.Join(", ", wrongFiles.Select(Path.GetFileName));

            PlatformManager.Instance.ShowExclamationMessage(string.Format(
                Loc.T("Не добавлено: {0}. В раздел «{1}» можно перетащить файлы {2}", "Not added: {0}. The \"{1}\" section accepts {2} files"),
                names.Length > 0 ? names : Loc.T("в папке нет подходящих файлов", "the folder contains no suitable files"),
                storage.Header,
                string.Join(", ", extensions)));
        }

        return added;
    }

    /// <summary>
    /// Renames a file and updates all references to it.
    /// </summary>
    /// <param name="newName">Name checked by <see cref="MediaFileName" />: the storage silently corrects or refuses other names.</param>
    public static void Rename(QDocument document, MediaItemViewModel file, string newName) =>
        DocumentCommands.Edit(document, () => file.Model.Name = newName);

    /// <summary>
    /// Deletes files. Asks the user if they are used in the package.
    /// </summary>
    public static void Delete(QDocument document, MediaStorageViewModel storage, IReadOnlyCollection<MediaItemViewModel> files)
    {
        if (files.Count == 0)
        {
            return;
        }

        var usage = MediaUsage.Collect(document);
        var usedFiles = files.Where(file => usage.Get(file).Count > 0).ToArray();

        if (usedFiles.Length > 0 && !PlatformManager.Instance.ConfirmExclamationWithWindow(GetWarning(files.Count, usedFiles, usage)))
        {
            return;
        }

        DocumentCommands.Edit(document, () =>
        {
            foreach (var file in files)
            {
                storage.DeleteItem.Execute(file);
            }
        });
    }

    private static string GetWarning(int count, MediaItemViewModel[] usedFiles, MediaUsage usage)
    {
        if (count == 1)
        {
            var places = usage.Get(usedFiles[0]);

            return string.Format(
                Loc.T(
                    "Файл «{0}» используется в пакете ({1}). Без него этот фрагмент не будет показан в игре. Удалить файл?",
                    "The file \"{0}\" is used in the package ({1}). This fragment will not be shown in the game without it. Delete the file?"),
                usedFiles[0].Name,
                string.Join("; ", places.Select(place => DocumentNodes.GetPath(place.Node)).Distinct().Take(3)) + (places.Count > 3 ? "…" : ""));
        }

        return string.Format(
            Loc.T(
                "Из выбранных файлов ({0}) в пакете используются: {1}. Без них фрагменты вопросов не будут показаны в игре. Удалить все выбранные файлы?",
                "Of the selected files ({0}) these are used in the package: {1}. Question fragments will not be shown in the game without them. Delete all selected files?"),
            count,
            usedFiles.Length <= 5 ? string.Join(", ", usedFiles.Select(file => file.Name)) : usedFiles.Length);
    }

    /// <summary>
    /// Deletes all files which are not used in the package. Asks the user before that.
    /// </summary>
    /// <returns>Have any files been deleted.</returns>
    public static bool DeleteUnused(QDocument document)
    {
        EditCommands.Flush();
        var usage = MediaUsage.Collect(document);

        (MediaStorageViewModel Storage, string Title, MediaItemViewModel[] Files)[] unusedFiles =
        [
            .. new[]
            {
                (Storage: document.Images, Title: Resources.Image),
                (Storage: document.Audio, Title: Resources.Audio),
                (Storage: document.Video, Title: Resources.Video),
                (Storage: document.Html, Title: Resources.Html)
            }
            .Select(item => (item.Storage, item.Title, item.Storage.Files.Where(file => usage.Get(file).Count == 0).ToArray()))
        ];

        string[] titles = [.. unusedFiles.SelectMany(item => item.Files.Select(file => $"{item.Title}: {file.Name}"))];

        if (titles.Length == 0)
        {
            PlatformManager.Instance.Inform(Loc.T("Неиспользуемых файлов нет", "There are no unused files"));
            return false;
        }

        var list = string.Join(", ", titles.Take(MaxFilesInMessage));

        if (titles.Length > MaxFilesInMessage)
        {
            list += $" {string.Format(Loc.T("и ещё {0}", "and {0} more"), titles.Length - MaxFilesInMessage)}";
        }

        if (!PlatformManager.Instance.ConfirmExclamationWithWindow($"{Resources.ConfirmFilesRemoval}: {list}?"))
        {
            return false;
        }

        DocumentCommands.Edit(document, () =>
        {
            foreach (var (storage, _, files) in unusedFiles)
            {
                foreach (var file in files)
                {
                    storage.DeleteItem.Execute(file);
                }
            }
        });

        return true;
    }

    /// <summary>
    /// Compresses pictures. They are processed in background: hundreds of frames would block the interface for a long time.
    /// The document is changed when all of them are ready.
    /// </summary>
    /// <param name="document">Document which contains the pictures.</param>
    /// <param name="storage">Storage of the pictures.</param>
    /// <param name="files">Pictures to compress.</param>
    /// <param name="progress">Receives the number of processed pictures.</param>
    /// <returns>Description of the result.</returns>
    public static async Task<string> CompressAsync(
        QDocument document,
        MediaStorageViewModel storage,
        IReadOnlyCollection<MediaItemViewModel> files,
        IProgress<int>? progress = null)
    {
        var compressedFiles = new ConcurrentDictionary<MediaItemViewModel, string>();
        var errors = new ConcurrentQueue<string>();
        var processedCount = 0;
        var options = new ParallelOptions { MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount / 2, 1, 4) };

        await Parallel.ForEachAsync(files, options, (file, _) =>
        {
            try
            {
                var path = storage.Wrap(file.Name).Uri;
                var newPath = PlatformManager.Instance.CompressImage(path);

                if (newPath != path)
                {
                    compressedFiles[file] = newPath;
                }
            }
            catch (Exception exc)
            {
                errors.Enqueue($"{file.Name}: {exc.GetDescription()}");
            }

            progress?.Report(Interlocked.Increment(ref processedCount));
            return ValueTask.CompletedTask;
        });

        if (App.Current?.MainViewModel.DocList.Contains(document) != true)
        {
            return ""; // The document has been closed meanwhile
        }

        var (count, oldSize, newSize) = (0, 0L, 0L);

        if (!compressedFiles.IsEmpty)
        {
            DocumentCommands.Edit(document, () =>
            {
                // A file could be deleted or replaced while it was being processed
                foreach (var file in files.Where(file => compressedFiles.ContainsKey(file) && storage.Files.Contains(file)))
                {
                    count++;
                    oldSize += storage.GetLength(file.Name);
                    newSize += storage.GetLength(storage.ReplaceFile(file, compressedFiles[file]).Name);
                }
            });
        }

        ShowErrors([.. errors]);

        if (count == 0)
        {
            return Loc.T("Сжатие не требуется", "Compression is not required");
        }

        var sizes = $"{FileSize.Format(oldSize)} → {FileSize.Format(newSize)}";

        return files.Count == 1
            ? $"{Loc.T("Сжато", "Compressed")}: {sizes}"
            : $"{Loc.T("Сжато файлов", "Files compressed")}: {count} ({sizes})";
    }

    /// <summary>
    /// Puts files to the clipboard as Finder does it.
    /// </summary>
    public static async Task CopyAsync(MediaStorageViewModel storage, IReadOnlyCollection<MediaItemViewModel> files)
    {
        if (App.Current?.MainWindow is not { Clipboard: { } clipboard } window)
        {
            return;
        }

        // Unpacked files have generated names, so copies with the original names are created. They are deleted together with other temporary files
        var folder = Path.Combine(Path.GetTempPath(), AppSettings.ProductName, AppSettings.MediaFolderName, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var data = new DataTransfer();

        foreach (var name in files.Select(file => file.Name).ToArray())
        {
            var path = Path.Combine(folder, name);
            await Task.Run(() => storage.ExportFile(name, path));

            if (await window.StorageProvider.TryGetFileFromPathAsync(path) is { } file)
            {
                data.Add(DataTransferItem.CreateFile(file));
            }
        }

        await clipboard.SetDataAsync(data);
    }

    /// <summary>
    /// Saves a copy of the file to the place selected by the user.
    /// </summary>
    public static async Task ExportAsync(MediaStorageViewModel storage, MediaItemViewModel file)
    {
        string? path = file.Name;

        if (!PlatformManager.Instance.ShowSaveUI(Resources.ExportMedia, "", null, ref path))
        {
            return;
        }

        try
        {
            await Task.Run(() => storage.ExportFile(file.Name, path));
        }
        catch (Exception exc) when (exc is IOException or UnauthorizedAccessException)
        {
            MainViewModel.ShowError(exc, Resources.ExportMediaError);
        }
    }

    /// <summary>
    /// Saves copies of several files to a folder. Existing files are not overwritten.
    /// </summary>
    /// <returns>Number of saved files.</returns>
    public static async Task<int> ExportAsync(MediaStorageViewModel storage, IReadOnlyCollection<MediaItemViewModel> files, string folder)
    {
        var count = 0;
        var errors = new List<string>();

        foreach (var name in files.Select(file => file.Name).ToArray())
        {
            try
            {
                await Task.Run(() => storage.ExportFile(name, FileHelper.GenerateUniqueFilePath(Path.Combine(folder, name))));
                count++;
            }
            catch (Exception exc) when (exc is IOException or UnauthorizedAccessException)
            {
                errors.Add($"{name}: {exc.GetDescription()}");
            }
        }

        ShowErrors(errors);
        return count;
    }

    private static void ShowErrors(List<string> errors)
    {
        if (errors.Count > 0)
        {
            PlatformManager.Instance.ShowExclamationMessage(string.Join(Environment.NewLine + Environment.NewLine, errors.Take(10)));
        }
    }
}
