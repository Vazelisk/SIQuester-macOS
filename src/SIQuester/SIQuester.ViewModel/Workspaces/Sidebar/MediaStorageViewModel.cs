using Microsoft.Extensions.Logging;
using SIPackages;
using SIPackages.Core;
using SIPackages.Models;
using SIQuester.Model;
using SIQuester.ViewModel.Contracts;
using SIQuester.ViewModel.Helpers;
using SIQuester.ViewModel.Model;
using SIQuester.ViewModel.PlatformSpecific;
using SIQuester.ViewModel.Properties;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Input;
using Utils.Commands;

namespace SIQuester.ViewModel;

/// <summary>
/// Defines sorting field options for media storage.
/// </summary>
public enum MediaSortField
{
    Name,
    Size
}

/// <summary>
/// Defines sorting direction options.
/// </summary>
public enum SortDirection
{
    Ascending,
    Descending
}

/// <summary>
/// Defines a media storage view model.
/// </summary>
public sealed class MediaStorageViewModel : WorkspaceViewModel
{
    /// <summary>
    /// Larger files are not copied to the temporary folder.
    /// </summary>
    private const long MaximumCopyLength = 500 * 1024 * 1024;

    private readonly QDocument _document;

    private readonly int _internalId = Random.Shared.Next();

    /// <summary>
    /// Number of times the package has been saved. A file with the same name can have another content after saving.
    /// </summary>
    private int _packageVersion;

    /// <summary>
    /// Number of storage files in the package on disk.
    /// </summary>
    private int _packageFileCount;

    /// <summary>
    /// Locations of all files. Deleted files are also here because their deletion can be undone.
    /// </summary>
    private readonly Dictionary<MediaItemViewModel, MediaFileSource> _sources = new();

    /// <summary>
    /// Locations of existing files by their current names.
    /// </summary>
    private readonly Dictionary<string, MediaFileSource> _activeSources = new();

    /// <summary>
    /// Guards file locations: they are used by background media loading and saving.
    /// </summary>
    private readonly Lock _sourcesLock = new();

    private bool _isNameChanging = false;

    private bool _hasPendingChanges = false;

    /// <summary>
    /// Are there any file changes that have not been written to the package.
    /// </summary>
    public bool HasPendingChanges
    {
        get => _hasPendingChanges;
        private set
        {
            if (_hasPendingChanges != value)
            {
                _hasPendingChanges = value;
                OnPropertyChanged();

                if (_hasPendingChanges)
                {
                    HasChanged?.Invoke();
                }
            }
        }
    }

    internal event Action<IChange>? Changed;

    internal void OnChanged(IChange change) => Changed?.Invoke(change);

    /// <summary>
    /// Collection files.
    /// </summary>
    public ObservableCollection<MediaItemViewModel> Files { get; } = new();

    private MediaItemViewModel? _currentFile = null;

    /// <summary>
    /// Current selected file.
    /// </summary>
    public MediaItemViewModel? CurrentFile
    {
        get => _currentFile;
        set
        {
            if (_currentFile != value)
            {
                _currentFile = value;
                OnPropertyChanged();
            }
        }
    }

    public ICommand AddItem { get; private set; }

    public ICommand DeleteItem { get; private set; }

    /// <summary>
    /// Compresses media item.
    /// </summary>
    public ICommand CompressItem { get; private set; }

    /// <summary>
    /// Navigates to media item usage.
    /// </summary>
    public ICommand NavigateToUsage { get; }

    private readonly string _header;

    private readonly string _name;

    internal string Name => _name;

    /// <summary>
    /// Type of content items which refer to the storage files.
    /// </summary>
    private string ContentType => CollectionNames.TryGetContentType(_name) ?? _name;

    public override string Header => _header;

    public event Action? HasChanged;

    private readonly ILogger<MediaStorageViewModel> _logger;

    private string _filter = "";

    /// <summary>
    /// Storage files names filter.
    /// </summary>
    public string Filter
    {
        get => _filter;
        set
        {
            if (_filter != value)
            {
                _filter = value;
                OnPropertyChanged();
            }
        }
    }

    private MediaSortField _sortField = MediaSortField.Name;
    private SortDirection _sortDirection = SortDirection.Ascending;

    /// <summary>
    /// Current sort field (Name or Size).
    /// </summary>
    public MediaSortField SortField
    {
        get => _sortField;
        set
        {
            if (_sortField != value)
            {
                _sortField = value;
                OnPropertyChanged();
            }
        }
    }

    /// <summary>
    /// Current sort direction (Ascending or Descending).
    /// </summary>
    public SortDirection SortDirection
    {
        get => _sortDirection;
        set
        {
            if (_sortDirection != value)
            {
                _sortDirection = value;
                OnPropertyChanged();
            }
        }
    }

    /// <summary>
    /// Available sort fields.
    /// </summary>
    public MediaSortField[] SortFields { get; } = new[] { MediaSortField.Name, MediaSortField.Size };

    /// <summary>
    /// Available sort directions.
    /// </summary>
    public SortDirection[] SortDirections { get; } = new[] { SortDirection.Ascending, SortDirection.Descending };

    public MediaStorageViewModel(QDocument document, DataCollection collection, string header, ILogger<MediaStorageViewModel> logger, bool canCompress = false)
    {
        _document = document;
        _header = header;
        _name = collection.Name;
        _logger = logger;

        FillFiles(collection);

        AddItem = new SimpleCommand(AddItem_Executed);
        DeleteItem = new SimpleCommand(Delete_Executed);
        CompressItem = new SimpleCommand(CompressItem_Executed) { CanBeExecuted = canCompress };
        NavigateToUsage = new SimpleCommand(NavigateToUsage_Executed);
    }

    private void FillFiles(DataCollection collection)
    {
        foreach (var name in collection.OrderBy(name => name, FileNameComparer.Instance))
        {
            var source = new MediaFileSource { PackageName = name, Length = collection.GetFileLength(name) };
            var item = CreateItem(name, source);

            _activeSources[name] = source;
            Subscribe(item);
            Files.Add(item);
        }

        _packageFileCount = Files.Count;
    }

    private MediaItemViewModel CreateItem(string name, MediaFileSource source)
    {
        var model = new Named(name);
        var item = new MediaItemViewModel(model, _name, () => Wrap(model.Name));

        lock (_sourcesLock)
        {
            _sources[item] = source;
        }

        return item;
    }

    private void Subscribe(MediaItemViewModel item)
    {
        item.Model.PropertyChanged -= Named_PropertyChanged;
        item.Model.PropertyChanged += Named_PropertyChanged;
    }

    /// <summary>
    /// Puts a file into the storage.
    /// </summary>
    private void Attach(MediaItemViewModel item, int index = -1)
    {
        if (!CheckAvailable(item))
        {
            return;
        }

        lock (_sourcesLock)
        {
            _activeSources[item.Model.Name] = _sources[item];
        }

        Subscribe(item);

        if (index < 0 || index > Files.Count)
        {
            Files.Add(item);
        }
        else
        {
            Files.Insert(index, item);
        }

        OnFilesChanged(item);
    }

    /// <summary>
    /// Checks that the content of a file still exists. Otherwise, reports an error.
    /// </summary>
    private bool CheckAvailable(MediaItemViewModel item)
    {
        bool isAvailable;

        lock (_sourcesLock)
        {
            isAvailable = _sources[item].IsAvailable;
        }

        if (!isAvailable)
        {
            OnError(new FileNotFoundException(string.Format(Resources.ObjectNotFound, item.Model.Name), item.Model.Name));
        }

        return isAvailable;
    }

    /// <summary>
    /// Removes a file from the storage.
    /// </summary>
    /// <returns>Position of the file or -1.</returns>
    private int Detach(MediaItemViewModel item)
    {
        var index = Files.IndexOf(item);

        if (index == -1)
        {
            return -1;
        }

        item.Model.PropertyChanged -= Named_PropertyChanged;

        lock (_sourcesLock)
        {
            _activeSources.Remove(item.Model.Name);
        }

        Files.RemoveAt(index);

        if (CurrentFile == item)
        {
            CurrentFile = null;
        }

        OnFilesChanged(item);
        return index;
    }

    private void OnFilesChanged(MediaItemViewModel item)
    {
        OnPropertyChanged(nameof(Files));
        UpdatePendingChanges();
        _document.OnMediaFileChanged(ContentType, item.Model.Name);
    }

    /// <summary>
    /// Checks if the storage differs from the package on disk.
    /// </summary>
    private bool IsChanged()
    {
        lock (_sourcesLock)
        {
            return _activeSources.Count != _packageFileCount || _activeSources.Any(item => item.Value.PackageName != item.Key);
        }
    }

    internal void UpdatePendingChanges() => HasPendingChanges = IsChanged();

    #region Renaming

    private void Named_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_isNameChanging || sender is not Named model || e is not ExtendedPropertyChangedEventArgs<string> change)
        {
            return;
        }

        var oldName = change.OldValue;
        var newName = GetNewName(model.Name, oldName);

        if (newName == oldName || IsNameUsed(newName))
        {
            SetName(model, oldName);
            return;
        }

        using var group = _document.OperationsManager.BeginComplexChange();

        Rename(model, oldName, newName);
        OnChanged(new CustomChange(() => Rename(model, newName, oldName), () => Rename(model, oldName, newName)));

        // Changes of references are recorded by the document. Undo must restore exactly them: a broken reference could already have the new name
        _document.RenameContentReference(ContentType, oldName, newName);

        group.Commit();
    }

    /// <summary>
    /// Corrects the name entered by the user. The extension is kept because the game detects media format by it.
    /// </summary>
    private static string GetNewName(string name, string oldName)
    {
        name = name.Trim();

        if (name.Length == 0)
        {
            return oldName;
        }

        var portableName = GetPortableName(name);
        return Path.HasExtension(portableName) ? portableName : portableName.TrimEnd('.') + Path.GetExtension(oldName);
    }

    private bool IsNameUsed(string name)
    {
        lock (_sourcesLock)
        {
            return _activeSources.ContainsKey(name);
        }
    }

    /// <summary>
    /// Renames a file. References to it are not changed.
    /// </summary>
    private void Rename(Named model, string oldName, string newName)
    {
        SetName(model, newName);

        lock (_sourcesLock)
        {
            if (_activeSources.Remove(oldName, out var source))
            {
                _activeSources[newName] = source;
            }
        }

        UpdatePendingChanges();
    }

    private void SetName(Named model, string name)
    {
        _isNameChanging = true;

        try
        {
            model.Name = name;
        }
        finally
        {
            _isNameChanging = false;
        }
    }

    #endregion

    private void Delete_Executed(object? arg)
    {
        if (arg is not MediaItemViewModel item)
        {
            return;
        }

        var index = Detach(item);

        if (index > -1)
        {
            OnChanged(new CustomChange(() => Attach(item, index), () => Detach(item)));
        }
    }

    private void CompressItem_Executed(object? arg)
    {
        if (arg is not MediaItemViewModel item || !Files.Contains(item))
        {
            return;
        }

        try
        {
            var path = Wrap(item.Model.Name).Uri;
            var newPath = PlatformManager.Instance.CompressImage(path);

            if (newPath != path)
            {
                ReplaceFile(item, newPath);
            }
        }
        catch (Exception ex)
        {
            OnError(ex);
        }
    }

    /// <summary>
    /// Replaces the content of a file keeping its name.
    /// </summary>
    /// <param name="item">File to replace.</param>
    /// <param name="path">Path to the new content.</param>
    /// <returns>New file.</returns>
    public MediaItemViewModel ReplaceFile(MediaItemViewModel item, string path)
    {
        var newItem = CreateItem(item.Model.Name, CreateLocalSource(path));
        replace(item, newItem);
        OnChanged(new CustomChange(() => replace(newItem, item), () => replace(item, newItem)));
        return newItem;

        void replace(MediaItemViewModel from, MediaItemViewModel to)
        {
            if (!CheckAvailable(to))
            {
                return; // The existing version stays in its place
            }

            var isCurrent = CurrentFile == from;
            Attach(to, Detach(from));

            if (isCurrent)
            {
                CurrentFile = to;
            }
        }
    }

    private void NavigateToUsage_Executed(object? arg)
    {
        if (arg is not MediaItemViewModel item)
        {
            return;
        }

        if (ContentType == ContentTypes.Image && _document.Package.Model.LogoItem is { IsRef: true } logo && logo.Value == item.Name)
        {
            _document.Navigate.Execute(_document.Package);
            return;
        }

        foreach (var round in _document.Package.Rounds)
        {
            foreach (var theme in round.Themes)
            {
                foreach (var question in theme.Questions)
                {
                    foreach (var content in question.Model.GetContent().Concat(question.Model.GetScriptContent()))
                    {
                        if (content.IsRef && content.Type == ContentType && content.Value == item.Name)
                        {
                            _document.Navigate.Execute(question);
                            return;
                        }
                    }
                }
            }
        }
    }

    #region Adding

    private void AddItem_Executed(object? arg)
    {
        var multiselect = arg is not bool b || b;
        var files = PlatformManager.Instance.ShowMediaOpenUI(_name, !_document.Package.HasQualityControl, multiselect);

        if (files == null)
        {
            return;
        }

        foreach (var file in files)
        {
            try
            {
                AddFile(file);
            }
            catch (Exception exc)
            {
                OnError(exc);
            }
        }
    }

    /// <summary>
    /// Adds a file to the storage.
    /// </summary>
    /// <param name="file">File path.</param>
    /// <param name="name">Name in the storage. By default, it is created from the file name.</param>
    /// <returns>Added file. Its name can differ from the original one.</returns>
    public MediaItemViewModel AddFile(string file, string? name = null)
    {
        if (_document.Package.HasQualityControl)
        {
            ValidateFileExtensionAndSize(file);
        }

        return AddFileCore(file, name);
    }

    private MediaItemViewModel AddFileCore(string file, string? name)
    {
        // Names that differ only by letter case are different for the game but not for file systems of macOS and Windows
        var uniqueName = name == null
            ? FileHelper.GenerateUniqueFileName(GetPortableName(Path.GetFileName(file)), IsNameUsedIgnoringCase)
            : FileHelper.GenerateUniqueFileName(GetPortableName(name), IsNameUsed);

        var item = CreateItem(uniqueName, CreateLocalSource(file));

        Attach(item);
        OnChanged(new CustomChange(() => Detach(item), () => Attach(item)));

        return item;
    }

    private bool IsNameUsedIgnoringCase(string name)
    {
        lock (_sourcesLock)
        {
            return _activeSources.ContainsKey(name) || _activeSources.Keys.Any(other => other.Equals(name, StringComparison.OrdinalIgnoreCase));
        }
    }

    /// <summary>
    /// Creates a temporary copy of the file, so the user can move, change or delete the original one before the package is saved.
    /// </summary>
    private MediaFileSource CreateLocalSource(string path)
    {
        var file = new FileInfo(path);

        if (!file.Exists)
        {
            throw new FileNotFoundException(string.Format(Resources.ObjectNotFound, path), path);
        }

        var applicationFolder = Path.Combine(Path.GetFullPath(Path.GetTempPath()), AppSettings.ProductName);

        if (file.FullName.StartsWith(applicationFolder + Path.DirectorySeparatorChar, StringComparison.Ordinal))
        {
            return MediaFileSource.FromOwnCopy(file.FullName, file.Length);
        }

        if (file.Length <= MaximumCopyLength)
        {
            try
            {
                var folder = Path.Combine(applicationFolder, AppSettings.MediaFolderName);
                Directory.CreateDirectory(folder);

                var copy = Path.Combine(folder, Guid.NewGuid().ToString("N") + file.Extension);
                file.CopyTo(copy);
                return MediaFileSource.FromOwnCopy(copy, file.Length);
            }
            catch (IOException exc)
            {
                _logger.LogWarning(exc, "The original file will be used because it cannot be copied: {error}", exc.Message);
            }
        }

        using (file.OpenRead())
        {
            // The file must be readable
        }

        return MediaFileSource.FromUserFile(file.FullName, file.Length);
    }

    /// <summary>
    /// Makes a file name valid on all platforms.
    /// </summary>
    /// <remarks>
    /// macOS returns names in the decomposed Unicode form ("й" is two characters) and allows characters which are forbidden on Windows.
    /// </remarks>
    internal static string GetPortableName(string fileName)
    {
        var name = string.Concat(fileName.Normalize(System.Text.NormalizationForm.FormC)
            .Replace("%", "")
            .Select(c => c < ' ' || "<>:\"/\\|?*".Contains(c) ? '_' : c));

        return name.Length == 0 || name[0] == '.' && name.IndexOf('.', 1) < 0 ? $"file{name}" : name;
    }

    private void ValidateFileExtensionAndSize(string fileName)
    {
        var fileExtensions = Quality.FileExtensions[_name];
        var extension = Path.GetExtension(fileName).ToLowerInvariant();

        if (!fileExtensions.Contains(extension))
        {
            throw new InvalidOperationException(
                string.Format(
                    Resources.InvalidFileExtension,
                    fileName,
                    extension,
                    string.Join(", ", fileExtensions)));
        }

        var maximumSize = Quality.FileSizeMb[_name];

        if (new FileInfo(fileName).Length > maximumSize * 1024 * 1024)
        {
            throw new InvalidOperationException(
                string.Format(
                    Resources.InvalidFileSize,
                    fileName,
                    maximumSize));
        }
    }

    #endregion

    #region Reading

    /// <summary>
    /// Gets file size in bytes or -1 when there is no such file.
    /// </summary>
    internal long GetLength(string link)
    {
        lock (_sourcesLock)
        {
            return _activeSources.TryGetValue(link, out var source) ? source.Length : -1;
        }
    }

    /// <summary>
    /// Gets current content of a file. Files of the package are unpacked to the temporary folder.
    /// </summary>
    /// <param name="link">File name.</param>
    /// <exception cref="FileNotFoundException">There is no such file.</exception>
    // TODO: switch from IMedia to MediaInfo struct
    internal IMedia Wrap(string link) =>
        TryGetLocalMedia(link) ?? _document.Lock.WithLock(
            () =>
            {
                // The file could be unpacked or renamed while this thread was waiting for the lock
                if (TryGetLocalMedia(link) is { } localMedia)
                {
                    return localMedia;
                }

                MediaFileSource? source;

                lock (_sourcesLock)
                {
                    _activeSources.TryGetValue(link, out source);
                }

                if (source?.PackageName == null)
                {
                    throw new FileNotFoundException(string.Format(Resources.ObjectNotFound, link), link);
                }

                return Unpack(source, source.PackageName, link);
            });

    private IMedia? TryGetLocalMedia(string link)
    {
        string? path;

        lock (_sourcesLock)
        {
            path = _activeSources.TryGetValue(link, out var source) ? source.LocalPath : null;
        }

        return File.Exists(path) ? new Media(path, new FileInfo(path).Length) : null;
    }

    /// <summary>
    /// Creates a temporary copy of a package file. The document must be locked by the caller.
    /// </summary>
    /// <param name="source">File.</param>
    /// <param name="packageName">Name of the file inside the package.</param>
    /// <param name="name">Name which is known to the user: the file could be renamed after the package had been saved.</param>
    /// <exception cref="IOException">The data of the file is damaged.</exception>
    private IMedia Unpack(MediaFileSource source, string packageName, string? name = null)
    {
        var collection = _document.GetInternalCollection(_name); // This value cannot be cached as internal collection link can eventually change
        IMedia media;

        try
        {
            media = PlatformManager.Instance.PrepareMedia(
                new Media(
                    () => collection.GetFile(packageName) ?? throw new FileNotFoundException(string.Format(Resources.ObjectNotFound, packageName), packageName),
                    () => collection.GetFileLength(packageName),
                    $"{_internalId}/{_packageVersion}/{packageName}"),
                collection.Name);
        }
        catch (InvalidDataException exc)
        {
            // The message of .NET is in English and does not name the file. All callers are ready for problems with files
            throw new IOException(string.Format(Resources.DamagedMediaFile, name ?? packageName), exc);
        }

        lock (_sourcesLock)
        {
            source.SetOwnCopy(media.Uri);
        }

        return media;
    }

    /// <summary>
    /// Opens current content of a file. Returns null when there is no such file.
    /// </summary>
    internal StreamInfo? TryGetStreamInfo(string link)
    {
        try
        {
            var media = Wrap(link);
            return media.GetStream?.Invoke() ?? new StreamInfo(File.OpenRead(media.Uri), media.StreamLength);
        }
        catch (FileNotFoundException)
        {
            return null;
        }
    }

    /// <summary>
    /// Copies current content of a file to the specified path.
    /// </summary>
    internal void ExportFile(string link, string targetPath)
    {
        var streamInfo = TryGetStreamInfo(link) ?? throw new FileNotFoundException(string.Format(Resources.ObjectNotFound, link), link);

        using var stream = streamInfo.Stream;
        using var target = File.Create(targetPath);
        stream.CopyTo(target);
    }

    #endregion

    #region Saving

    /// <summary>
    /// Captures current files for saving.
    /// </summary>
    internal MediaStorageSnapshot CreateSnapshot()
    {
        lock (_sourcesLock)
        {
            var activeSources = _activeSources.Values.ToHashSet();

            return new MediaStorageSnapshot(
                [.. _activeSources.Select(item => new MediaStorageSnapshot.StoredFile(item.Value, item.Key, item.Value.PackageName, item.Value.LocalPath))],
                [.. _sources.Values.Where(source => source.PackageName != null && !activeSources.Contains(source)).Select(source => source.PackageName!)]);
        }
    }

    /// <summary>
    /// Describes all captured files as new ones and unpacks them if necessary.
    /// Used when there is no package file which could be opened again after a crash. Must be called in background.
    /// </summary>
    internal StorageChanges GetAllFiles(MediaStorageSnapshot snapshot) => new()
    {
        Added = [.. snapshot.Files.Select(file => (Path: TryGetLocalPath(file.Source), file.Name)).Where(file => file.Path != null).Select(file => new AddedFile(file.Path!, file.Name))],
        Removed = [],
        Renamed = []
    };

    private string? TryGetLocalPath(MediaFileSource source)
    {
        try
        {
            return File.Exists(source.LocalPath)
                ? source.LocalPath
                : _document.Lock.WithLock(() => File.Exists(source.LocalPath) || source.PackageName == null ? source.LocalPath : Unpack(source, source.PackageName).Uri);
        }
        catch (Exception exc) when (exc is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException)
        {
            _logger.LogWarning(exc, "File cannot be auto-saved: {error}", exc.Message); // It must not prevent auto-saving of others
            return null;
        }
    }

    /// <summary>
    /// Unpacks files which will be absent in the new version of the package: their deletion can be undone after saving.
    /// The document must be locked by the caller.
    /// </summary>
    internal void KeepRemovedFiles(MediaStorageSnapshot snapshot)
    {
        MediaFileSource[] removedSources;

        lock (_sourcesLock)
        {
            var savedSources = snapshot.Files.Select(file => file.Source).ToHashSet();

            removedSources = _sources.Values
                .Where(source => source.PackageName != null && !savedSources.Contains(source) && source.Length <= MaximumCopyLength && !File.Exists(source.LocalPath))
                .ToArray();
        }

        foreach (var source in removedSources)
        {
            try
            {
                Unpack(source, source.PackageName!);
            }
            catch (Exception exc) when (exc is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException)
            {
                _logger.LogWarning(exc, "Removed file has not been kept: {error}", exc.Message); // It must not prevent saving
            }
        }
    }

    /// <summary>
    /// Updates file locations after the package with captured files has been written. Later changes stay unsaved.
    /// The document must be locked by the caller.
    /// </summary>
    internal void AcceptSnapshot(MediaStorageSnapshot snapshot)
    {
        lock (_sourcesLock)
        {
            foreach (var source in _sources.Values)
            {
                source.PackageName = null;
            }

            foreach (var file in snapshot.Files)
            {
                if (file.PackageName == null && File.Exists(file.LocalPath))
                {
                    file.Source.Length = new FileInfo(file.LocalPath).Length; // A large file of the user could be changed after it had been added
                }

                file.Source.PackageName = file.Name;
                file.Source.ReleaseUserFile(); // The user can change or delete this file
            }

            _packageFileCount = snapshot.Files.Count;
            _packageVersion++;
        }
    }

    /// <summary>
    /// Repeats changes that have been auto-saved. Content references are not changed.
    /// </summary>
    /// <param name="storageChanges">Changes to repeat.</param>
    /// <param name="missingFiles">Files that do not exist any more.</param>
    /// <param name="isOtherVersion">Has the package been changed after the auto-save. It can already contain the same changes.</param>
    internal void RestoreChanges(StorageChanges storageChanges, ICollection<string> missingFiles, bool isOtherVersion = false)
    {
        // Order is important: a new file could get the name of a removed or a renamed one
        var items = Files.ToDictionary(file => file.Model.Name);

        foreach (var name in storageChanges.Removed ?? [])
        {
            if (items.TryGetValue(name, out var item))
            {
                Delete_Executed(item);
            }
        }

        var renamedFiles = (storageChanges.Renamed ?? [])
            .Where(file => items.ContainsKey(file.OldName) && !(isOtherVersion && items.ContainsKey(file.NewName)))
            .Select(file => (items[file.OldName].Model, file.OldName, file.NewName))
            .ToArray();

        if (renamedFiles.Length > 0)
        {
            var previousNames = renamedFiles.Select(file => (file.Model, file.NewName, file.OldName)).ToArray();

            SetNames(renamedFiles);
            OnChanged(new CustomChange(() => SetNames(previousNames), () => SetNames(renamedFiles)));
        }

        foreach (var (path, name) in storageChanges.Added ?? [])
        {
            try
            {
                if (isOtherVersion && Files.FirstOrDefault(file => file.Model.Name == name) is { } existingFile)
                {
                    ReplaceFile(existingFile, path); // Restored texts refer to the auto-saved file
                    continue;
                }

                // The files have been already accepted by the user, so they are not checked again
                AddFileCore(path, name);
            }
            catch (Exception exc) when (exc is IOException or UnauthorizedAccessException)
            {
                _logger.LogWarning(exc, "File has not been restored: {error}", exc.Message);
                missingFiles.Add(name);
            }
        }
    }

    private void SetNames((Named Model, string OldName, string NewName)[] files)
    {
        lock (_sourcesLock)
        {
            // Files can exchange their names
            var sources = files.Select(file => _activeSources.Remove(file.OldName, out var source) ? source : null).ToArray();

            for (var i = 0; i < files.Length; i++)
            {
                if (sources[i] is { } source)
                {
                    _activeSources[files[i].NewName] = source;
                }
            }
        }

        foreach (var (model, _, newName) in files)
        {
            SetName(model, newName);
        }

        UpdatePendingChanges();
    }

    /// <summary>
    /// Deletes temporary copies of files. The storage cannot be used after that.
    /// </summary>
    internal void DeleteLocalCopies()
    {
        string[] copies;

        lock (_sourcesLock)
        {
            copies = _sources.Values.Select(source => source.ReleaseOwnCopy()).OfType<string>().ToArray();
        }

        foreach (var copy in copies)
        {
            try
            {
                File.Delete(copy);
            }
            catch (Exception exc) when (exc is IOException or UnauthorizedAccessException)
            {
                _logger.LogWarning(exc, "Temporary file has not been deleted: {error}", exc.Message);
            }
        }
    }

    #endregion
}
