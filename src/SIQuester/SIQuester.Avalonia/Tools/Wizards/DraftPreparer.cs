using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services.Media;
using SIQuester.Mac.Tools.MediaOptimizer;
using SIQuester.Model;
using SIQuester.ViewModel;
using SIQuester.ViewModel.Helpers;
using System.Collections.Concurrent;
using System.Security.Cryptography;

namespace SIQuester.Mac.Tools.Wizards;

/// <summary>
/// Options of picture reduction.
/// </summary>
/// <param name="MaxSize">Maximum width and height.</param>
/// <param name="Quality">JPEG quality.</param>
internal sealed record PictureReduction(int MaxSize, int Quality);

/// <summary>
/// Progress of a long operation.
/// </summary>
/// <param name="Done">Number of processed items.</param>
/// <param name="Total">Number of all items.</param>
internal readonly record struct WizardProgress(int Done, int Total);

/// <summary>
/// File which is ready to be added to a document.
/// </summary>
/// <param name="File">Media file of the draft.</param>
/// <param name="Path">Path to the file. Null if the document already contains the same file.</param>
internal sealed record PreparedFile(DraftMediaFile File, string? Path);

/// <summary>
/// Prepares media files before they are added to a document: converts and reduces pictures, finds files that are already in the document.
/// </summary>
internal static class DraftPreparer
{
    /// <summary>
    /// Bigger files are used from their original place.
    /// </summary>
    private const long MaxCopyLength = 500L * 1024 * 1024;

    /// <summary>
    /// Number of errors shown to the user.
    /// </summary>
    private const int MaxErrorCount = 10;

    /// <summary>
    /// Processes files in background.
    /// </summary>
    /// <param name="files">Files to add.</param>
    /// <param name="reduction">Reduction options or null to keep pictures as is.</param>
    /// <param name="hasQualityControl">Check size and format of results.</param>
    /// <param name="existingFiles">Files of the target document: content type, name and path.</param>
    /// <param name="progress">Progress receiver.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <exception cref="InvalidDataException">Some files cannot be used.</exception>
    public static async Task<IReadOnlyList<PreparedFile>> PrepareAsync(
        IReadOnlyCollection<DraftMediaFile> files,
        PictureReduction? reduction = null,
        bool hasQualityControl = false,
        ILookup<(string ContentType, string Name), string>? existingFiles = null,
        IProgress<WizardProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var workFolder = Path.Combine(Path.GetTempPath(), AppSettings.ProductName, AppSettings.MediaFolderName, Guid.NewGuid().ToString("N"));
        var result = new ConcurrentDictionary<DraftMediaFile, PreparedFile>();
        var errors = new ConcurrentQueue<string>();
        var done = 0;

        var options = new ParallelOptions
        {
            CancellationToken = cancellationToken,
            MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount / 2, 1, 4)
        };

        try
        {
            await Parallel.ForEachAsync(files.Index(), options, async (item, token) =>
            {
                var (index, file) = item;

                try
                {
                    var existingPaths = existingFiles?[(file.Source.ContentType, file.Name)].ToArray() ?? [];

                    if (existingPaths.Contains(file.Source.Path))
                    {
                        result[file] = new PreparedFile(file, null); // The table refers to a file of the same document
                        return;
                    }

                    var path = await PrepareFileAsync(file.Source, Path.Combine(workFolder, $"{index}"), reduction, token);

                    if (hasQualityControl && GetQualityError(file, path) is { } error)
                    {
                        errors.Enqueue(error);
                    }

                    result[file] = new PreparedFile(file, existingPaths.Any(existing => HasSameContent(existing, path)) ? null : path);
                }
                catch (Exception exc) when (exc is IOException or UnauthorizedAccessException or InvalidDataException)
                {
                    errors.Enqueue($"{file.Source.Name}: {(exc is InvalidDataException ? Loc.T("не удалось прочитать картинку", "cannot read the picture") : exc.GetDescription())}");
                }

                progress?.Report(new WizardProgress(Interlocked.Increment(ref done), files.Count));
            });

            if (!errors.IsEmpty)
            {
                var lines = errors.Order(FileNameComparer.Instance).Take(MaxErrorCount).ToList();

                if (errors.Count > MaxErrorCount)
                {
                    lines.Add($"{Loc.T("и ещё", "and more:")} {errors.Count - MaxErrorCount}");
                }

                throw new InvalidDataException($"{Loc.T("Эти файлы нельзя добавить в пакет", "These files cannot be added to the package")}:\n{string.Join('\n', lines)}");
            }
        }
        catch
        {
            TryDelete(workFolder);
            throw;
        }

        return [.. files.Select(file => result[file])];
    }

    /// <summary>
    /// Creates a file in the temporary folder of the application.
    /// </summary>
    /// <remarks>
    /// Files are copied even if they are not changed. A document does the same with every added file, but it would block the interface.
    /// Besides, files unpacked from another document are deleted together with this document.
    /// </remarks>
    private static async Task<string> PrepareFileAsync(MediaFile file, string workFolder, PictureReduction? reduction, CancellationToken cancellationToken)
    {
        if (!File.Exists(file.Path))
        {
            throw new FileNotFoundException(Loc.T("файл не найден", "file not found"));
        }

        if (file.ContentType != ContentTypes.Image)
        {
            return Copy(file.Path, workFolder);
        }

        var path = PictureConverter.IsConvertible(Path.GetExtension(file.Path).ToLowerInvariant())
            ? await PictureConverter.ConvertAsync(file.Path, workFolder, cancellationToken)
            : file.Path;

        if (reduction != null)
        {
            var reduced = ImageCompressor.Compress(path, reduction.MaxSize, reduction.Quality);

            if (reduced != path && new FileInfo(reduced).Length < new FileInfo(path).Length)
            {
                return reduced;
            }

            if (reduced != path)
            {
                TryDelete(Path.GetDirectoryName(reduced)!); // The new file is bigger: it has no sense
            }
        }

        return path == file.Path ? Copy(path, workFolder) : path;
    }

    private static string Copy(string path, string folder)
    {
        if (new FileInfo(path).Length > MaxCopyLength)
        {
            return path;
        }

        Directory.CreateDirectory(folder);
        var target = Path.Combine(folder, Path.GetFileName(path));
        File.Copy(path, target, true);
        return target;
    }

    private static string? GetQualityError(DraftMediaFile file, string path)
    {
        var (contentType, length) = (file.Source.ContentType, new FileInfo(path).Length);
        var maxLength = MediaFormats.GetRecommendedLength(contentType);

        return !MediaFormats.IsRecommended(path, contentType)
            ? $"{file.Source.Name}: {Loc.T("формат запрещён контролем качества", "the format is forbidden by quality control")}"
            : length > maxLength
                ? $"{file.Source.Name}: {FileSize.Format(length)}, {Loc.T("допустимо не больше", "the limit is")} {FileSize.Format(maxLength)}"
                : null;
    }

    private static bool HasSameContent(string first, string second)
    {
        try
        {
            if (new FileInfo(first).Length != new FileInfo(second).Length)
            {
                return false;
            }

            using var firstStream = File.OpenRead(first);
            using var secondStream = File.OpenRead(second);
            return SHA256.HashData(firstStream).AsSpan().SequenceEqual(SHA256.HashData(secondStream));
        }
        catch (IOException)
        {
            return false;
        }
    }

    private static void TryDelete(string folder)
    {
        try
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, true);
            }
        }
        catch (Exception exc) when (exc is IOException or UnauthorizedAccessException)
        {
            // Temporary files are removed when the application is closed
        }
    }

    /// <summary>
    /// Gets files of the document which have the same names as files of the draft.
    /// </summary>
    /// <remarks>
    /// Must be called from the UI thread; reading of the result is allowed from any thread.
    /// </remarks>
    public static ILookup<(string ContentType, string Name), string> FindExistingFiles(QDocument document, IEnumerable<DraftMediaFile> files)
    {
        var names = files.Select(file => (file.Source.ContentType, file.Name)).ToHashSet();

        return new[] { document.Images, document.Audio, document.Video, document.Html }
            .SelectMany(storage => storage.Files.Select(item => (Storage: storage, item.Model.Name, ContentType: CollectionNames.TryGetContentType(storage.Name) ?? "")))
            .Where(item => names.Contains((item.ContentType, item.Name)))
            .ToLookup(item => (item.ContentType, item.Name), item => item.Storage.Wrap(item.Name).Uri);
    }
}
