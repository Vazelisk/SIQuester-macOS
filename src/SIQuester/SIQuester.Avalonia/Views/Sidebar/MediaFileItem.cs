using SIPackages;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tools.MediaOptimizer;
using SIQuester.ViewModel;
using System.ComponentModel;

namespace SIQuester.Mac.Views.Sidebar;

/// <summary>
/// File of a media storage with its size and usage.
/// </summary>
public sealed class MediaFileItem(MediaItemViewModel file) : INotifyPropertyChanged
{
    private IReadOnlyList<MediaUsagePlace> _places = [];

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>
    /// File of the storage.
    /// </summary>
    public MediaItemViewModel File { get; } = file;

    public string Name { get; private set; } = file.Name;

    /// <summary>
    /// File extension without a dot. Shown when there is no preview.
    /// </summary>
    public string Extension => Path.GetExtension(Name).TrimStart('.').ToUpperInvariant();

    /// <summary>
    /// File size in bytes.
    /// </summary>
    public long Size { get; private set; }

    public string SizeText => FileSize.Format(Size);

    /// <summary>
    /// Is the file used in the package.
    /// </summary>
    public bool IsUsed => _places.Count > 0;

    public string UsageText => _places.Count switch
    {
        0 => Loc.T("Не используется", "Not used"),
        1 when _places[0].Item == null => Loc.T("Логотип пакета", "Package logo"),
        1 => DocumentNodes.GetPath(_places[0].Node),
        var count => DocumentNodes.GetUsageText(count)
    };

    /// <summary>
    /// Lists all places where the file is used.
    /// </summary>
    public string UsageHint => IsUsed
        ? $"{SIQuester.Properties.Resources.NavigateToUsage}:{Environment.NewLine}{string.Join(Environment.NewLine, _places.Select(place => DocumentNodes.GetPath(place.Node)).Distinct().Take(20))}"
        : Loc.T("Файл не нужен ни одному вопросу", "No question needs this file");

    public bool IsImage => File.Type == CollectionNames.ImagesStorageName;

    /// <summary>
    /// Can the file be opened: sound and video are played, HTML is opened in the browser.
    /// </summary>
    public bool IsPlayable => !IsImage;

    internal IReadOnlyList<MediaUsagePlace> Places => _places;

    /// <summary>
    /// Shows the current state of the file.
    /// </summary>
    internal void Update(MediaUsage usage, long size)
    {
        if (Name != File.Name)
        {
            Name = File.Name;
            OnPropertyChanged(nameof(Name));
            OnPropertyChanged(nameof(Extension));
        }

        if (Size != size)
        {
            Size = size;
            OnPropertyChanged(nameof(SizeText));
        }

        var places = usage.Get(File);

        if (!places.SequenceEqual(_places))
        {
            _places = places;
            OnPropertyChanged(nameof(IsUsed));
            OnPropertyChanged(nameof(UsageText));
            OnPropertyChanged(nameof(UsageHint));
        }
        else if (places.Count == 1)
        {
            OnPropertyChanged(nameof(UsageText)); // The question could be moved or get another price
        }
    }

    private void OnPropertyChanged(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
