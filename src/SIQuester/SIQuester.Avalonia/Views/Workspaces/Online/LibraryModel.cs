using Avalonia.Data.Converters;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services;
using SIQuester.ViewModel;
using SIStorage.Service.Contract.Models;
using SIStorage.Service.Contract.Requests;
using SIStorageService.ViewModel;
using System.ComponentModel;
using Resources = SIQuester.Properties.Resources;

namespace SIQuester.Mac.Views.Workspaces.Online;

/// <summary>
/// Shows packages of the online library.
/// </summary>
public sealed class LibraryModel : ModelViewBase
{
    public const string ServiceName = "vladimirkhil.com";

    private const int AllItemsId = -2;
    private const string SortByName = "name";
    private const string NewestFirst = "new";
    private const string OldestFirst = "old";

    private IReadOnlyList<LibraryPackage> _packages = [];
    private LibraryPackage? _selected;
    private string? _errorMessage;

    internal LibraryModel(ImportSIStorageViewModel source)
    {
        Source = source;

        // Errors are shown on the page. Otherwise every failed request would also show a message window with a system text
        source.Error -= MainViewModel.ShowError;
        source.Error += Source_Error;
        source.PropertyChanged += Source_PropertyChanged;
        Storage.PropertyChanged += Storage_PropertyChanged;

        UpdatePackages();

        // Everything could have failed before the page was shown
        if (!source.IsProgress && Storage.Packages.Length == 0 && Storage.Publishers.Length == 0)
        {
            _ = ReloadAsync();
        }
    }

    /// <summary>
    /// View model of the original page.
    /// </summary>
    public ImportSIStorageViewModel Source { get; }

    /// <summary>
    /// Library content. The object is shared by all pages of the library.
    /// </summary>
    public StorageViewModel Storage => Source.Storage;

    public bool IsLoading => Source.IsProgress;

    public IReadOnlyList<LibraryPackage> Packages
    {
        get => _packages;
        private set
        {
            _packages = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(CountInfo));
        }
    }

    public string CountInfo => _packages.Count > 0
        ? CountText.Packages(_packages.Count)
        : IsLoading || ErrorMessage != null ? "" : Loc.T("Пакетов с такими условиями нет", "There are no packages with such conditions");

    public LibraryPackage? Selected
    {
        get => _selected;
        set
        {
            if (_selected != value)
            {
                _selected = value;
                Storage.CurrentPackage = value?.Model;
                OnPropertyChanged();
                OnPropertyChanged(nameof(CanImport));
            }
        }
    }

    public bool CanImport => _selected?.Model.Model.ContentUri != null;

    public string? ErrorMessage
    {
        get => _errorMessage;
        private set
        {
            if (_errorMessage != value)
            {
                _errorMessage = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(CountInfo));
            }
        }
    }

    #region Filters

    // Lists of the service are replaced after loading. Selectors clear their values then: it must not start new requests, so null is ignored

    /// <summary>
    /// Part of a package name.
    /// </summary>
    public string Filter
    {
        get => Storage.Filter ?? "";
        set
        {
            if (Filter != value)
            {
                ErrorMessage = null;
                Storage.Filter = value;
            }
        }
    }

    public Publisher? Publisher
    {
        get => Storage.CurrentPublisher;
        set => Change(value, Storage.CurrentPublisher, publisher => Storage.CurrentPublisher = publisher);
    }

    public Tag? Tag
    {
        get => Storage.CurrentTag;
        set => Change(value, Storage.CurrentTag, tag => Storage.CurrentTag = tag);
    }

    public Language? Language
    {
        get => Storage.CurrentLanguage;
        set => Change(value, Storage.CurrentLanguage, language => Storage.CurrentLanguage = language);
    }

    private void Change<T>(T? value, T? current, Action<T> apply) where T : class
    {
        if (value != null && !value.Equals(current))
        {
            ErrorMessage = null;
            apply(value);
        }
    }

    public IReadOnlyDictionary<string, string> SortModes { get; } = new Dictionary<string, string>
    {
        [SortByName] = Loc.T("По названию", "By name"),
        [NewestFirst] = Loc.T("Сначала новые", "Newest first"),
        [OldestFirst] = Loc.T("Сначала старые", "Oldest first"),
    };

    public string SortMode
    {
        get => Storage.CurrentSortMode == PackageSortMode.Name
            ? SortByName
            : Storage.CurrentSortDirection == PackageSortDirection.Descending ? NewestFirst : OldestFirst;
        set
        {
            if (SortMode == value)
            {
                return;
            }

            ErrorMessage = null;

            // Every property starts a request: the last one gets the right order
            Storage.CurrentSortDirection = value == NewestFirst ? PackageSortDirection.Descending : PackageSortDirection.Ascending;
            Storage.CurrentSortMode = value == SortByName ? PackageSortMode.Name : PackageSortMode.CreatedDate;
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// Filter value to its name.
    /// </summary>
    public static IValueConverter ValueName { get; } = new FuncValueConverter<object?, string>(GetName);

    private static string GetName(object? value) => value switch
    {
        Publisher { Id: AllItemsId } or Tag { Id: AllItemsId } => Resources.PublishersAll,
        Publisher { Id: < 0 } or Tag { Id: < 0 } => Resources.PublishersNotSet,
        Publisher publisher => publisher.Name,
        Tag tag => tag.Name,
        Language language => OptionLists.GetName(OptionLists.Languages, language.Code),
        _ => ""
    };

    #endregion

    /// <summary>
    /// Loads the library again after an error.
    /// </summary>
    public async Task ReloadAsync()
    {
        ErrorMessage = null;
        await Source.OpenAsync();
    }

    /// <summary>
    /// Downloads the selected package and opens it in a new tab.
    /// </summary>
    public void Import()
    {
        if (CanImport)
        {
            Source.Select();
        }
    }

    private void Source_Error(Exception exc, string? message)
    {
        FileLog.Write("Warning", nameof(LibraryModel), exc.ToString());

        // The first error explains the problem better than the following ones
        ErrorMessage ??= OnlineError.Describe(exc, ServiceName);
    }

    private void Source_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ImportSIStorageViewModel.IsProgress))
        {
            OnPropertyChanged(nameof(IsLoading));
            OnPropertyChanged(nameof(CountInfo));
        }
    }

    private void Storage_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(StorageViewModel.Packages):
                UpdatePackages();
                break;

            case nameof(StorageViewModel.CurrentPublisher):
                OnPropertyChanged(nameof(Publisher));
                break;

            case nameof(StorageViewModel.CurrentTag):
                OnPropertyChanged(nameof(Tag));
                break;

            case nameof(StorageViewModel.Languages) or nameof(StorageViewModel.CurrentLanguage) or nameof(StorageViewModel.IsLoading):
                OnPropertyChanged(nameof(Language)); // The view model does not report about the default language
                break;
        }
    }

    private void UpdatePackages() => Packages = [.. Storage.Packages.Select(package => new LibraryPackage(package))];

    protected override void Dispose(bool disposing)
    {
        Storage.PropertyChanged -= Storage_PropertyChanged;
        Source.PropertyChanged -= Source_PropertyChanged;
        Source.Error -= Source_Error;
        base.Dispose(disposing);
    }
}
