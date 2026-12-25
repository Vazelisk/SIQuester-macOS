using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tools.Wizards.Table;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Tools.Wizards.Views;

/// <summary>
/// Places where files mentioned in a table are looked for: a folder and opened packages.
/// </summary>
internal sealed class TableMediaViewModel : WizardOptions
{
    private readonly List<(QDocument Document, MediaLibrary Library)> _packages = [];
    private MediaLibrary _folderLibrary = MediaLibrary.Empty;
    private string _folder = "";
    private string _info = "";
    private int _imageSeconds;

    /// <summary>
    /// Folder with files mentioned in the table.
    /// </summary>
    public string Folder
    {
        get => _folder;
        private set
        {
            if (Set(ref _folder, value))
            {
                OnPropertyChanged(nameof(HasFolder));
            }
        }
    }

    public bool HasFolder => Folder.Length > 0;

    /// <summary>
    /// Tells what has been found and what the user can do.
    /// </summary>
    public string Info
    {
        get => _info;
        private set => Set(ref _info, value);
    }

    /// <summary>
    /// Duration of pictures without a duration in the table. Zero means the time set in the game.
    /// </summary>
    public int ImageSeconds
    {
        get => _imageSeconds;
        set => SetOption(ref _imageSeconds, value);
    }

    /// <summary>
    /// Libraries in the order of importance.
    /// </summary>
    public IReadOnlyList<MediaLibrary> Libraries => [_folderLibrary, .. _packages.Select(package => package.Library)];

    /// <summary>
    /// Sets or removes the folder.
    /// </summary>
    public void SetFolder(string folder, MediaLibrary library)
    {
        (_folderLibrary, Folder) = (library, folder);
        OnChanged();
    }

    /// <summary>
    /// Has the package been already searched.
    /// </summary>
    public bool Contains(QDocument document) => _packages.Exists(package => package.Document == document);

    /// <summary>
    /// Adds files of an opened package: an exported table refers to them.
    /// </summary>
    /// <remarks>
    /// Files are unpacked in background, so it is done only when the table needs them.
    /// </remarks>
    public async Task AddAsync(QDocument document)
    {
        var items = new[] { document.Images, document.Audio, document.Video, document.Html }
            .SelectMany(storage => storage.Files.Select(item => (storage, item)))
            .ToArray();

        try
        {
            _packages.Add((document, await Task.Run(() => MediaLibrary.Create(items))));
        }
        catch (ObjectDisposedException)
        {
            // The document has been closed in the meantime
        }
    }

    /// <summary>
    /// Forgets files of a closed package: they are deleted together with it.
    /// </summary>
    public void Remove(QDocument document)
    {
        if (_packages.RemoveAll(package => package.Document == document) > 0)
        {
            OnChanged();
        }
    }

    /// <summary>
    /// Shows results of the search.
    /// </summary>
    public void Show(int missingCount)
    {
        var parts = new List<string>();

        if (HasFolder)
        {
            parts.Add(Loc.T($"В папке: {WizardText.Files(_folderLibrary.Files.Count)}", $"In the folder: {WizardText.Files(_folderLibrary.Files.Count)}"));
        }

        parts.AddRange(_packages.Where(package => package.Library.Files.Count > 0).Select(package => Loc.T(
            $"В пакете «{package.Document.FileName}»: {WizardText.Files(package.Library.Files.Count)}",
            $"In the package \"{package.Document.FileName}\": {WizardText.Files(package.Library.Files.Count)}")));

        if (missingCount > 0)
        {
            parts.Add(Loc.T(
                $"Не хватает: {WizardText.Files(missingCount)}. Укажите папку с ними или откройте пакет, в котором они лежат",
                $"Missing: {WizardText.Files(missingCount)}. Select the folder with them or open the package which contains them"));
        }

        Info = parts.Count == 0
            ? Loc.T("Укажите папку, если в таблице есть имена картинок, звуков или видео", "Select a folder if the table contains names of pictures, sounds or videos")
            : string.Join(". ", parts);
    }
}
