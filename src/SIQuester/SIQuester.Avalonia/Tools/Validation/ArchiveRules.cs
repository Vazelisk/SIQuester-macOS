using SIPackages;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tools.MediaOptimizer;
using SIQuester.ViewModel.Helpers;
using System.IO.Compression;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using VmResources = SIQuester.ViewModel.Properties.Resources;

namespace SIQuester.Mac.Tools.Validation;

/// <summary>
/// Rules for the saved package file: a ZIP archive with markup and media. Every rule has a stable identifier.
/// </summary>
/// <remarks>
/// The editor opens many damaged packages without errors and shows only what it has managed to read,
/// while the game looks for files by exact entry names. So the file is checked separately from the opened document.
/// </remarks>
internal sealed class ArchiveRules
{
    private const string ContentFileName = "content.xml";

    /// <summary>
    /// Values for the calculation of checksums used by ZIP archives.
    /// </summary>
    private static readonly uint[] ChecksumTable =
    [
        .. Enumerable.Range(0, 256).Select(index => Enumerable.Range(0, 8).Aggregate((uint)index, (value, _) => (value & 1) == 0 ? value >> 1 : value >> 1 ^ 0xEDB88320))
    ];

    private static readonly string[] MediaFolders =
    [
        CollectionNames.ImagesStorageName, CollectionNames.AudioStorageName, CollectionNames.VideoStorageName, CollectionNames.HtmlStorageName
    ];

    /// <summary>
    /// Rules for problems which exist only in the file: the editor reads such packages without losses and writes them correctly.
    /// </summary>
    private static readonly HashSet<string> RulesFixedBySaving = ["C02", "C04", "C06", "C08", "X03", "X04", "X09"];

    /// <summary>
    /// Media file inside the archive.
    /// </summary>
    /// <param name="Entry">Archive entry.</param>
    /// <param name="Category">Name of the package folder.</param>
    /// <param name="Name">File name without escaping.</param>
    /// <param name="IsNested">Is the file located in a folder inside the package folder.</param>
    private sealed record MediaEntry(ZipArchiveEntry Entry, string Category, string Name, bool IsNested)
    {
        /// <summary>
        /// Does the game find the file: it looks for the entry with the same name, escaped or not.
        /// </summary>
        public bool IsStandard => !IsNested && (Entry.Name == Name || Entry.Name == Escape(Name));
    }

    private readonly ZipArchive _archive;
    private readonly PackageSnapshot? _snapshot;
    private readonly MediaUsage? _usage;
    private readonly IReadOnlyList<MediaEntry> _media;

    /// <summary>
    /// Files whose content has been checked.
    /// </summary>
    private readonly ICollection<SnapshotFile>? _readFiles;

    private ArchiveRules(ZipArchive archive, PackageSnapshot? snapshot, ICollection<SnapshotFile>? readFiles)
    {
        _readFiles = readFiles;
        _archive = archive;
        _snapshot = snapshot;
        _usage = snapshot == null ? null : new MediaUsage(snapshot.Package);

        _media =
        [
            .. archive.Entries
                .Where(entry => entry.Name.Length > 0 && !IsServiceFile(entry))
                .Select(entry => (Entry: entry, Parts: entry.FullName.Split('/')))
                .Where(item => item.Parts.Length > 1 && MediaFolders.Contains(item.Parts[0]))
                .Select(item => new MediaEntry(item.Entry, item.Parts[0], Unescape(item.Entry.Name), item.Parts.Length > 2))
        ];
    }

    /// <summary>
    /// Checks the file.
    /// </summary>
    /// <param name="path">Path to the package.</param>
    /// <param name="snapshot">Loaded package or null if it cannot be loaded.</param>
    /// <param name="readFiles">Gets files whose content has been checked. Others have been added or replaced after saving.</param>
    public static IReadOnlyList<Finding> Check(string path, PackageSnapshot? snapshot, ICollection<SnapshotFile>? readFiles = null)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
            var rules = new ArchiveRules(archive, snapshot, readFiles);

            var findings = new[]
            {
                snapshot is { IsChanged: true } ? [] : CheckFileSize(stream.Length, snapshot),
                rules.CheckContentExists(),
                rules.CheckEntries(),
                rules.CheckRepeatedEntries(),
                rules.CheckDirectories(),
                rules.CheckNestedFolders(),
                rules.CheckFolderNames(),
                rules.CheckEntryNames(),
                rules.CheckServiceFiles(),
                rules.CheckMarkup(path)
            };

            return [.. findings.SelectMany(finding => finding).Select(finding => snapshot is { IsOpened: true } ? MarkFixedBySaving(finding) : finding)];
        }
        catch (Exception exc) when (exc is FileNotFoundException or DirectoryNotFoundException)
        {
            return
            [
                Find(
                    "C01",
                    Severity.Warning,
                    Loc.T("Файл пакета не найден на диске", "The package file is not found on the disk"),
                    Loc.T("Возможно, он перемещён или удалён. Сохраните пакет", "Maybe it has been moved or deleted. Save the package"))
            ];
        }
        catch (Exception exc) when (exc is InvalidDataException or EndOfStreamException)
        {
            return [Find("C01", Severity.Error, VmResources.PackageCorruptedHint)];
        }
        catch (Exception exc) when (exc is IOException or UnauthorizedAccessException)
        {
            return [Find("C01", Severity.Warning, Loc.T("Не удалось прочитать файл пакета", "The package file cannot be read"), exc.GetDescription())];
        }
    }

    #region Helpers

    private static Finding Find(string ruleId, Severity severity, string message, string? details = null, string element = "") => new(ruleId, severity, message)
    {
        Details = details,
        Area = FindingArea.File,
        Element = element
    };

    /// <summary>
    /// When the package is opened, problems which the editor corrects itself are only information.
    /// </summary>
    private static Finding MarkFixedBySaving(Finding finding) => RulesFixedBySaving.Contains(finding.RuleId)
        ? finding with
        {
            Severity = Severity.Info,
            Details = Loc.T("Сохраните пакет: редактор исправит это сам", "Save the package: the editor will correct it itself"),
            IsFixedBySaving = true
        }
        : finding;

    private bool IsUsed(string category, string name) => _usage != null && CollectionNames.TryGetContentType(category) is { } type && _usage.IsUsed(type, name);

    private bool IsUsed(MediaEntry media) => IsUsed(media.Category, media.Name);

    /// <summary>
    /// Finds the media file of the checked package.
    /// </summary>
    private SnapshotFile? FindFile(MediaEntry media) => _snapshot?.Files.FirstOrDefault(file => file.Category == media.Category && file.Name == media.Name);

    private static bool IsServiceFile(ZipArchiveEntry entry) =>
        entry.FullName.StartsWith("__MACOSX/", StringComparison.Ordinal) || entry.Name is ".DS_Store" or "Thumbs.db" or "desktop.ini";

    private static string GetName(ZipArchiveEntry entry) => Unescape(entry.FullName);

    private static string Unescape(string name) => Uri.UnescapeDataString(name);

    /// <summary>
    /// Escapes a file name in the same way as the package library and the game do.
    /// </summary>
#pragma warning disable SYSLIB0013 // The method is obsolete, but the package format is based on its behaviour
    private static string Escape(string name) => Uri.EscapeUriString(name);
#pragma warning restore SYSLIB0013

    #endregion

    #region Entries

    /// <summary>
    /// C11: the file is too large for the game server.
    /// </summary>
    /// <param name="length">Size of the file. If the document has been changed, it is the size of its media: other data takes almost no place.</param>
    /// <param name="snapshot">Package.</param>
    public static IEnumerable<Finding> CheckFileSize(long length, PackageSnapshot? snapshot)
    {
        var limit = PackageTotals.GetSizeLimit(snapshot?.Package.HasQualityControl == true);

        if (length > limit * 1024L * 1024)
        {
            yield return Find(
                "C11",
                Severity.Warning,
                string.Format(VmResources.FileSizeLimitExceed, limit),
                Loc.T("Используйте «Инструменты» → «Уменьшить размер медиа»", "Use Tools → Reduce media size"));
        }
    }

    /// <summary>
    /// C02: there is no package markup in the root of the archive. For example, a folder has been compressed instead of its files.
    /// The editor finds the markup in this folder, the game does not.
    /// </summary>
    private IEnumerable<Finding> CheckContentExists()
    {
        if (_archive.GetEntry(ContentFileName) != null)
        {
            yield break;
        }

        var similar = _archive.Entries.FirstOrDefault(entry => entry.Name.Equals(ContentFileName, StringComparison.OrdinalIgnoreCase) && !IsServiceFile(entry))?.FullName;
        var isLoaded = similar != null && _snapshot != null;

        yield return Find(
            "C02",
            Severity.Error,
            isLoaded
                ? Loc.T("Игра не откроет пакет: он упакован вместе с папкой", "The game will not open the package: it has been packed together with its folder")
                : Loc.T($"В архиве нет файла {ContentFileName}", $"There is no {ContentFileName} file in the archive"),
            similar == null
                ? null
                : Loc.T(
                    $"Найден файл {similar}, а нужен {ContentFileName} в корне архива",
                    $"File {similar} is found, but {ContentFileName} in the root of the archive is required")
                    + (isLoaded ? Loc.T(". Откройте пакет и сохраните его", ". Open the package and save it") : ""));
    }

    /// <summary>
    /// C03: files which cannot be read: damaged, encrypted, compressed by an unsupported method. C12: the content of a media file is wrong.
    /// </summary>
    private IEnumerable<Finding> CheckEntries()
    {
        var media = _media.ToDictionary(item => item.Entry);

        foreach (var entry in _archive.Entries.Where(entry => entry.Name.Length > 0))
        {
            var item = media.GetValueOrDefault(entry);
            var state = Read(entry, item?.Category == CollectionNames.ImagesStorageName, out var data);

            if (state == EntryState.Damaged)
            {
                var name = item?.Name ?? GetName(entry);

                yield return Find(
                    "C03",
                    Severity.Error,
                    Loc.T($"Файл {name} повреждён, его нельзя прочитать", $"File {name} is damaged and cannot be read"),
                    Loc.T("Замените этот файл или удалите его из пакета", "Replace this file or delete it from the package"),
                    name)
                    with { Area = item == null ? FindingArea.File : FindingArea.Media, Target = item == null ? null : FindFile(item) };
            }
            else if (state == EntryState.Unsupported)
            {
                yield return Find(
                    "C03",
                    Severity.Error,
                    Loc.T($"Файл {GetName(entry)} сжат или зашифрован неподдерживаемым способом", $"File {GetName(entry)} is compressed or encrypted by an unsupported method"),
                    Loc.T("Распакуйте архив и упакуйте его снова обычным сжатием ZIP", "Unpack the archive and create it again with the usual ZIP compression"),
                    GetName(entry));
            }
            else if (item != null && FindFile(item) is { } file && file.Length == entry.Length) // Otherwise the file has been replaced after saving
            {
                _readFiles?.Add(file);

                if (IsUsed(item) && MediaContent.Check(file, data, state == EntryState.Changed) is { } finding)
                {
                    yield return finding;
                }
            }
        }
    }

    private enum EntryState
    {
        Correct,

        /// <summary>
        /// The content has been changed after the archive was created: a disk or a copy of the package is damaged.
        /// </summary>
        Changed,

        /// <summary>
        /// The content has been changed so that it cannot be unpacked.
        /// </summary>
        Damaged,

        /// <summary>
        /// The file is encrypted or compressed by an unknown method.
        /// </summary>
        Unsupported
    }

    /// <summary>
    /// Reads the file and compares it with the checksum.
    /// </summary>
    /// <param name="entry">File.</param>
    /// <param name="isImage">Must the whole content be returned. The beginning is enough for other files.</param>
    /// <param name="data">Content.</param>
    private static EntryState Read(ZipArchiveEntry entry, bool isImage, out byte[] data)
    {
        data = [];
        var problem = EntryState.Unsupported;

        if (entry.IsEncrypted)
        {
            return problem;
        }

        try
        {
            using var stream = entry.Open();
            problem = EntryState.Damaged; // The method is known, so only the data can be wrong
            using var content = new MemoryStream();
            var buffer = new byte[64 * 1024];
            var checksum = uint.MaxValue;

            while (stream.Read(buffer) is > 0 and var count)
            {
                foreach (var value in buffer.AsSpan(0, count))
                {
                    checksum = ChecksumTable[(byte)(checksum ^ value)] ^ checksum >> 8;
                }

                if (isImage || content.Length == 0)
                {
                    content.Write(buffer, 0, count);
                }
            }

            data = content.ToArray();
            return entry.Crc32 != 0 && entry.Crc32 != ~checksum ? EntryState.Changed : EntryState.Correct;
        }
        catch (InvalidDataException)
        {
            return problem;
        }
    }

    /// <summary>
    /// C04: several entries with the same name. The editor and the game use the last one, other programs can choose another.
    /// </summary>
    private IEnumerable<Finding> CheckRepeatedEntries()
    {
        // Names in unknown encodings are read as the same string, but these are different files
        var groups = _archive.Entries.Where(entry => !entry.FullName.Contains('\uFFFD')).GroupBy(entry => entry.FullName).Where(group => group.Skip(1).Any());

        foreach (var name in groups.Select(group => Unescape(group.Key)))
        {
            yield return Find(
                "C04",
                Severity.Warning,
                string.Format(VmResources.FileIsDuplicated, name),
                Loc.T("Откройте пакет и сохраните его: останется последний из них", "Open the package and save it: the last of them will be left"),
                name);
        }
    }

    /// <summary>
    /// C05: entries of folders. They are created by archivers and do not affect the game.
    /// </summary>
    private IEnumerable<Finding> CheckDirectories()
    {
        var folders = _archive.Entries.Where(entry => entry.FullName.EndsWith('/') && !IsServiceFile(entry)).Select(entry => entry.FullName).ToArray();

        if (folders.Length > 0)
        {
            yield return Find(
                "C05",
                Severity.Info,
                Loc.T("Архив содержит служебные записи папок", "The archive contains entries of folders"),
                $"{Loc.T("Они не мешают игре", "They do not affect the game")}: {string.Join(", ", folders)}");
        }
    }

    /// <summary>
    /// C06: media inside nested folders.
    /// </summary>
    private IEnumerable<Finding> CheckNestedFolders()
    {
        foreach (var media in _media.Where(media => media.IsNested))
        {
            if (_media.Any(other => !other.IsNested && other.Category == media.Category && other.Name == media.Name))
            {
                continue; // The file in the right place is used. This one gets another name in the editor, so it is reported as unused
            }

            var name = GetName(media.Entry);

            yield return Find(
                "C06",
                IsUsed(media) ? Severity.Error : Severity.Warning,
                Loc.T($"Файл {name} лежит во вложенной папке: игра его не найдёт", $"File {name} is in a nested folder: the game will not find it"),
                Loc.T("Откройте пакет и сохраните его: редактор положит файл на место", "Open the package and save it: the editor will put the file to the right place"),
                name);
        }
    }

    /// <summary>
    /// C07: media folders with a wrong letter case or a wrong separator.
    /// </summary>
    private IEnumerable<Finding> CheckFolderNames()
    {
        var groups = _archive.Entries
            .Where(entry => !entry.FullName.EndsWith('/'))
            .Select(entry => entry.FullName.Split(['/', '\\'], 2) is [var folder, var name] ? (Folder: folder, Separator: entry.FullName[folder.Length], Name: Unescape(name)) : default)
            .Where(entry => entry.Folder != null)
            .GroupBy(entry => (entry.Folder, entry.Separator));

        foreach (var group in groups)
        {
            var category = MediaFolders.FirstOrDefault(folder => folder.Equals(group.Key.Folder, StringComparison.OrdinalIgnoreCase));

            if (category == null || category == group.Key.Folder && group.Key.Separator == '/')
            {
                continue;
            }

            yield return Find(
                "C07",
                group.Any(entry => IsUsed(category, entry.Name)) ? Severity.Error : Severity.Warning,
                Loc.T($"Неверное имя папки {group.Key.Folder}{group.Key.Separator}", $"Wrong folder name {group.Key.Folder}{group.Key.Separator}"),
                Loc.T($"Правильное имя: {category}/. Файлов в папке: {group.Count()}", $"The correct name is {category}/. Number of files: {group.Count()}"));
        }
    }

    /// <summary>
    /// C08: the editor finds the file, but the game does not because the entry name is escaped in an unusual way.
    /// </summary>
    private IEnumerable<Finding> CheckEntryNames()
    {
        foreach (var group in _media.Where(media => !media.IsNested).GroupBy(media => (media.Category, media.Name)))
        {
            var media = group.First();

            // The game finds a file by its name in the archive too
            if (IsUsed(media) && !group.Any(item => item.IsStandard || IsUsed(item.Category, item.Entry.Name)))
            {
                yield return Find(
                    "C08",
                    Severity.Error,
                    Loc.T($"Файл {media.Name} записан в архив так, что игра его не найдёт", $"File {media.Name} is written to the archive in such a way that the game will not find it"),
                    Loc.T($"Откройте пакет и сохраните его. Имя в архиве: {media.Entry.Name}", $"Open the package and save it. Name in the archive: {media.Entry.Name}"),
                    media.Name)
                    with { Target = FindFile(media) };
            }
        }
    }

    /// <summary>
    /// C10: files created by operating systems. They only take place.
    /// </summary>
    private IEnumerable<Finding> CheckServiceFiles()
    {
        var files = _archive.Entries.Where(IsServiceFile).Select(entry => entry.FullName).ToArray();

        if (files.Length > 0)
        {
            yield return Find(
                "C10",
                Severity.Info,
                Loc.T($"Лишние служебные файлы: {files.Length}", $"Extra service files: {files.Length}"),
                $"{Loc.T("Они не мешают игре", "They do not affect the game")}: {string.Join(", ", files.Take(5))}{(files.Length > 5 ? ", …" : "")}");
        }
    }

    #endregion

    #region Markup

    /// <summary>
    /// X12: the markup cannot be read. Other X rules check its content.
    /// </summary>
    private IReadOnlyList<Finding> CheckMarkup(string path)
    {
        if (_archive.GetEntry(ContentFileName) is not { } entry)
        {
            return [];
        }

        try
        {
            using var stream = entry.Open();
            using var reader = XmlReader.Create(stream);

            // Spaces between elements matter for some versions of the package reader
            return MarkupRules.Check(XDocument.Load(reader, LoadOptions.PreserveWhitespace), LoadPackage(path));
        }
        catch (XmlException exc)
        {
            return [FindMarkupError(exc)];
        }
        catch (Exception exc) when (exc is DecoderFallbackException or InvalidDataException)
        {
            return [Find("X12", Severity.Error, Loc.T($"Файл {ContentFileName} повреждён", $"File {ContentFileName} is damaged"))];
        }
    }

    /// <summary>
    /// X12: describes an error of the package reader.
    /// </summary>
    internal static Finding FindMarkupError(XmlException error) =>
        Find("X12", Severity.Error, error.GetDescription(), Loc.T($"В файле {ContentFileName}", $"In file {ContentFileName}"));

    /// <summary>
    /// Loads the saved package. The opened document could be changed since then.
    /// </summary>
    private Package? LoadPackage(string path)
    {
        if (_snapshot is { IsOpened: false })
        {
            return _snapshot.Package;
        }

        try
        {
            using var snapshot = PackageSnapshot.Load(path);
            return snapshot.Package;
        }
        catch (Exception)
        {
            return null; // The reason is reported by the rules
        }
    }

    #endregion
}
