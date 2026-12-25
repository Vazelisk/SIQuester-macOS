using SIPackages.Core;
using System.IO.Compression;

namespace SIPackages.Containers;

/// <summary>
/// Define a Zip-based package source.
/// </summary>
/// <remarks>
/// Inner file names could be Uri-escaped.
/// </remarks>
/// <inheritdoc cref="ISIPackageContainer" />
internal sealed class ZipSIPackageContainer : ISIPackageContainer
{
    /// <summary>
    /// Folder with file attributes which macOS adds to archives.
    /// </summary>
    private const string SystemFolder = "__MACOSX/";

    private readonly Stream _stream;
    private readonly ZipArchive _zipArchive;

    /// <summary>
    /// Entries by their full names. The game unpacks all entries one by one, so the last one of equal names is the right one.
    /// </summary>
    private readonly Dictionary<string, ZipArchiveEntry> _entries = new();

    /// <summary>
    /// Entries by their categories and names of files.
    /// </summary>
    private readonly Dictionary<string, Dictionary<string, ZipArchiveEntry>> _files = new();

    private ZipSIPackageContainer(Stream stream, ZipArchive zipArchive)
    {
        _stream = stream;
        _zipArchive = zipArchive;

        foreach (var entry in _zipArchive.Entries)
        {
            _entries[entry.FullName] = entry;
        }

        // Service files are not a part of the package and disappear when it is saved, so nobody must wait for them
        foreach (var category in _zipArchive.Entries
            .Where(entry => IsActual(entry) && !IsServiceFile(entry) && GetName(entry).Length > 0 && entry.FullName.Contains('/'))
            .GroupBy(entry => entry.FullName.Split('/', 2)[0]))
        {
            var files = _files[category.Key] = new Dictionary<string, ZipArchiveEntry>();
            var hidden = new List<ZipArchiveEntry>();

            foreach (var group in category.GroupBy(entry => Uri.UnescapeDataString(GetName(entry))))
            {
                // The same file can be stored under a plain and an escaped name or in several folders. The game chooses in this order
                var candidates = group.OrderBy(entry =>
                    entry.FullName == $"{category.Key}/{group.Key}" ? 0
                    : entry.FullName == $"{category.Key}/{GetStandardName(group.Key)}" ? 1
                    : entry.FullName == $"{category.Key}/{GetName(entry)}" ? 2 : 3).ToArray();

                files[group.Key] = candidates[0];
                hidden.AddRange(candidates.Skip(1));
            }

            // Other files get their own names. Otherwise, nobody would know about them, and a deleted file would return
            foreach (var entry in hidden)
            {
                files[GetUniqueName(Uri.UnescapeDataString(GetName(entry)), files)] = entry;
            }
        }
    }

    /// <summary>
    /// Is the entry not replaced by a later one. Names in unknown encodings are read as the same string, but these are different files.
    /// </summary>
    private bool IsActual(ZipArchiveEntry entry) => _entries[entry.FullName] == entry || entry.FullName.Contains('\uFFFD');

    /// <summary>
    /// Gets a file name without folders. The standard property also splits names by a colon and a backslash if the archive has been created on Windows.
    /// </summary>
    private static string GetName(ZipArchiveEntry entry) => entry.FullName[(entry.FullName.LastIndexOf('/') + 1)..];

    private static string GetUniqueName(string name, Dictionary<string, ZipArchiveEntry> files)
    {
        for (var i = 2; ; i++)
        {
            var newName = $"{Path.GetFileNameWithoutExtension(name)} ({i}){Path.GetExtension(name)}";

            if (!files.ContainsKey(newName))
            {
                return newName;
            }
        }
    }

    /// <summary>
    /// Creates a new instance of <see cref="ZipSIPackageContainer" /> class.
    /// </summary>
    /// <param name="stream">Stream that would contain package data.</param>
    /// <param name="leaveOpen">Should the stream be left open after packages disposal.</param>
    /// <returns>Created package.</returns>
    public static ZipSIPackageContainer Create(Stream stream, bool leaveOpen = false) =>
        new(stream, new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen));

    public static ZipSIPackageContainer Open(Stream stream, bool read = true) =>
        new(stream, new ZipArchive(stream, read ? ZipArchiveMode.Read : ZipArchiveMode.Update, false));

    /// <summary>
    /// Corrects an archive where the package is located in a folder: macOS creates such archives when a folder is compressed instead of its files.
    /// </summary>
    /// <param name="stream">Archive.</param>
    /// <param name="mainFileName">Name of the file that must be in the root.</param>
    /// <returns>Corrected archive in memory or null if the archive is right or is not a package.</returns>
    internal static Stream? MoveFilesToRoot(Stream stream, string mainFileName)
    {
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read, true);
        var files = archive.Entries.Where(entry => GetName(entry).Length > 0 && !entry.FullName.StartsWith(SystemFolder, StringComparison.Ordinal)).ToArray();
        var mainFiles = files.Where(entry => GetName(entry).Equals(mainFileName, StringComparison.OrdinalIgnoreCase)).ToArray();

        if (mainFiles.Any(entry => entry.FullName == mainFileName) || mainFiles.Length != 1)
        {
            stream.Position = 0;
            return null;
        }

        var mainFile = mainFiles[0];
        var folder = mainFile.FullName[..^GetName(mainFile).Length];
        var result = new MemoryStream();

        using (var target = new ZipArchive(result, ZipArchiveMode.Create, true))
        {
            foreach (var entry in files.Where(entry => entry.FullName.StartsWith(folder, StringComparison.Ordinal)))
            {
                var name = entry == mainFile ? mainFileName : entry.FullName[folder.Length..];

                using var source = entry.Open();
                using var copy = target.CreateEntry(name, name.Contains('/') ? CompressionLevel.NoCompression : CompressionLevel.Optimal).Open();
                source.CopyTo(copy);
            }
        }

        result.Position = 0;
        return result;
    }

    public IEnumerable<string> GetEntries(string category) => _files.TryGetValue(category, out var files) ? files.Keys : [];

    private ZipArchiveEntry? FindFile(string category, string name) => _files.TryGetValue(category, out var files) ? files.GetValueOrDefault(name) : null;

    public StreamInfo? GetStream(string name, bool read = true) => GetStream(_entries.GetValueOrDefault(name), read);

    public StreamInfo? GetStream(string category, string name, bool read = true) => GetStream(FindFile(category, name), read);

    private StreamInfo? GetStream(ZipArchiveEntry? entry, bool read)
    {
        if (entry == null)
        {
            return null;
        }

        var stream = entry.Open();

        if (!read)
        {
            stream.SetLength(0);
        }

        return new StreamInfo(stream, _zipArchive.Mode == ZipArchiveMode.Read ? entry.Length : 0);
    }

    public void CreateStream(string name) => _entries[name] = _zipArchive.CreateEntry(name, CompressionLevel.Optimal);

    public void CreateStream(string category, string name) => CreateFile(category, name);

    private ZipArchiveEntry CreateFile(string category, string name)
    {
        DeleteStream(category, name); // Two entries with the same name must never appear

        var fullName = $"{category}/{GetStandardName(name)}";

        if (_entries.ContainsKey(fullName))
        {
            fullName = $"{category}/{name}"; // The place is occupied by another file. The game searches for a plain name too
        }

        var entry = _entries[fullName] = _zipArchive.CreateEntry(fullName, CompressionLevel.NoCompression);

        if (!_files.TryGetValue(category, out var files))
        {
            _files[category] = files = new Dictionary<string, ZipArchiveEntry>();
        }

        files[name] = entry;
        return entry;
    }

    public async Task CreateStreamAsync(
        string category,
        string name,
        Stream stream,
        CancellationToken cancellationToken = default)
    {
        using var writeStream = CreateFile(category, name).Open();
        await stream.CopyToAsync(writeStream, cancellationToken);
    }

    public bool DeleteStream(string name)
    {
        if (!_entries.Remove(name, out var entry))
        {
            return false;
        }

        Delete(entry);
        return true;
    }

    public bool DeleteStream(string category, string name)
    {
        if (!_files.TryGetValue(category, out var files) || !files.Remove(name, out var entry))
        {
            return false;
        }

        _entries.Remove(entry.FullName);
        Delete(entry);
        return true;
    }

    /// <summary>
    /// Deletes an entry together with its previous versions.
    /// </summary>
    private void Delete(ZipArchiveEntry entry)
    {
        if (!entry.FullName.Contains('\uFFFD'))
        {
            foreach (var version in _zipArchive.Entries.Where(other => other != entry && other.FullName == entry.FullName).ToArray())
            {
                version.Delete();
            }
        }

        entry.Delete();
    }

    /// <summary>
    /// Deletes entries which have been replaced by later ones with the same name. Different programs choose different versions of them.
    /// </summary>
    internal void DeleteOldVersions()
    {
        foreach (var entry in _zipArchive.Entries.Where(entry => !IsActual(entry)).ToArray())
        {
            entry.Delete();
        }
    }

    /// <summary>
    /// Deletes files created by macOS and Windows for their own purposes. They get to the archive together with a compressed folder.
    /// </summary>
    internal void DeleteServiceFiles()
    {
        foreach (var entry in _zipArchive.Entries.Where(IsServiceFile).ToArray())
        {
            entry.Delete();
        }
    }

    private static bool IsServiceFile(ZipArchiveEntry entry) =>
        entry.FullName.StartsWith(SystemFolder, StringComparison.Ordinal) || GetName(entry) is ".DS_Store" or "Thumbs.db";

    /// <summary>
    /// Adds Unix permissions to entries written on Windows.
    /// </summary>
    /// <remarks>
    /// .NET marks updated entries as made by the current system. On macOS it turns absent permissions into forbidden access:
    /// files extracted by an archiver cannot be opened.
    /// </remarks>
    internal void AddPermissions()
    {
        const int UnixFile = 0x81A4; // -rw-r--r--
        const int UnixFolder = 0x41ED; // drwxr-xr-x

        foreach (var entry in _zipArchive.Entries)
        {
            if ((entry.ExternalAttributes >> 16) == 0 && !entry.IsEncrypted)
            {
                entry.ExternalAttributes |= (GetName(entry).Length == 0 ? UnixFolder : UnixFile) << 16;
            }
        }
    }

    public ISIPackageContainer CopyTo(Stream stream, bool closeCurrent, out bool isNew)
    {
        if (_zipArchive.Mode == ZipArchiveMode.Update)
        {
            // Changes are written to the stream only when the archive is closed, so the stream is empty or outdated.
            // It cannot be closed here: the archive does it itself
            isNew = _zipArchive.Entries.Count == 0;
            return CopyEntriesTo(stream);
        }

        isNew = false;

        _stream.Position = 0; // strictly required
        _stream.CopyTo(stream);
        stream.Position = 0;

        ISIPackageContainer copy;

        try
        {
            copy = new ZipSIPackageContainer(stream, new ZipArchive(stream, ZipArchiveMode.Update, true)) { _ownsStream = true };
        }
        catch (InvalidDataException)
        {
            // A header of some file is damaged. Such an archive cannot be updated, but all other files can be saved
            stream.Position = 0;
            stream.SetLength(0);
            copy = CopyEntriesTo(stream);
        }

        // Reopening current package
        if (closeCurrent)
        {
            _stream.Dispose(); // what about _zipArchive?
        }

        return copy;
    }

    private bool _ownsStream;

    private ZipSIPackageContainer CopyEntriesTo(Stream stream)
    {
        var archive = new ZipArchive(stream, ZipArchiveMode.Update, false);

        foreach (var entry in _zipArchive.Entries.Where(IsActual))
        {
            Stream source;

            try
            {
                source = entry.Open();
            }
            catch (Exception exc) when (exc is InvalidDataException or NotSupportedException)
            {
                continue; // The file is absent in the copy
            }

            using (source)
            {
                // Media files are already compressed
                using var target = archive.CreateEntry(entry.FullName, entry.FullName.Contains('/') ? CompressionLevel.NoCompression : CompressionLevel.Optimal).Open();
                source.CopyTo(target);
            }
        }

        return new ZipSIPackageContainer(stream, archive);
    }

    /// <summary>
    /// Gets a name under which the game looks for the file.
    /// </summary>
    private static string GetStandardName(string name) => Uri.EscapeUriString(name); // TODO: do not escape after everyone updates to the new version

    /// <summary>
    /// Moves files which the game cannot find to the right places. The editor is less strict: it accepts nested folders and any way of escaping.
    /// </summary>
    /// <param name="links">Links to files in the package. The game finds a file by its entry name too.</param>
    /// <param name="categories">Categories to process.</param>
    internal async Task NormalizeNamesAsync(IReadOnlySet<string> links, params string[] categories)
    {
        foreach (var category in categories)
        {
            if (!_files.TryGetValue(category, out var files))
            {
                continue;
            }

            foreach (var (name, entry) in files.ToArray())
            {
                var entryName = entry.FullName[(category.Length + 1)..];
                var standardName = GetStandardName(name);

                if (entryName == standardName
                    || entryName == name
                    || name.Contains('/') // Such a name cannot be written: the file would be moved to a nested folder
                    || links.Contains(entryName)
                    || _entries.ContainsKey($"{category}/{standardName}"))
                {
                    continue;
                }

                byte[] data;

                try
                {
                    using var stream = entry.Open();
                    using var memory = new MemoryStream();
                    await stream.CopyToAsync(memory).ConfigureAwait(false);
                    data = memory.ToArray();
                }
                catch (Exception exc) when (exc is InvalidDataException or NotSupportedException)
                {
                    continue; // A damaged file must not prevent saving
                }

                await CreateStreamAsync(category, name, new MemoryStream(data)).ConfigureAwait(false); // It deletes the old entry
            }
        }
    }

    public void Dispose()
    {
        try
        {
            _zipArchive.Dispose(); // Changes are written here
        }
        finally
        {
            if (_ownsStream)
            {
                _stream.Dispose();
            }
        }
    }

    public void Flush() => _stream.Flush();

    public long GetStreamLength(string name) => GetLength(_entries.GetValueOrDefault(name));

    public long GetStreamLength(string category, string name) => GetLength(FindFile(category, name));

    private static long GetLength(ZipArchiveEntry? entry)
    {
        if (entry == null)
        {
            return -1;
        }

        try
        {
            return entry.Length;
        }
        catch (InvalidOperationException) // The entry has been opened for writing
        {
            using var stream = entry.Open();
            return stream.Length;
        }
    }

    public MediaInfo? TryGetMedia(string category, string name) =>
        FindFile(category, name) is { } entry ? new MediaInfo(entry.Open, GetLength(entry), null) : null;
}
