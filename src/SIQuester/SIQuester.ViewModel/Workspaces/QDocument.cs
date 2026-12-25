using Microsoft.Extensions.Logging;
using Notions;
using SIPackages;
using SIPackages.Containers;
using SIPackages.Core;
using SIPackages.Helpers;
using SIPackages.Models;
using SIQuester.Model;
using SIQuester.ViewModel.Contracts;
using SIQuester.ViewModel.Contracts.Host;
using SIQuester.ViewModel.Helpers;
using SIQuester.ViewModel.Model;
using SIQuester.ViewModel.PlatformSpecific;
using SIQuester.ViewModel.Properties;
using SIQuester.ViewModel.Serializers;
using SIQuester.ViewModel.Services;
using SIQuester.ViewModel.Workspaces.Dialogs;
using SIQuester.ViewModel.Workspaces.Sidebar;
using SIStatisticsService.Contract;
using SIStatisticsService.Contract.Models;
using System.Collections;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Windows.Input;
using System.Xml;
using System.Xml.Xsl;
using Utils;
using Utils.Commands;
using Lock = Utils.Lock;

namespace SIQuester.ViewModel;

// TODO: this class is too heavy. It requires refactoring

/// <summary>
/// Represents a document opened inside the editor.
/// </summary>
public sealed class QDocument : WorkspaceViewModel
{
    private static readonly HttpClient HttpClient = new() { DefaultRequestVersion = HttpVersion.Version20 };
    private const string ClipboardKey = "siqdata";

    private const string SIExtension = "siq";

    /// <summary>
    /// Maximum file size allowed by game server.
    /// </summary>
    private const int GameServerFileSizeLimitMB = 100;

    /// <summary>
    /// Maximum file size allowed by game server for packages with quality control.
    /// </summary>
    private const int GameServerFileSizeQualityLimitMB = 150;



    /// <summary>
    /// Delay before the filled question count is recalculated.
    /// </summary>
    private static readonly TimeSpan FilledQuestionCountUpdateDelay = TimeSpan.FromMilliseconds(500);

    /// <summary>
    /// Созданный объект
    /// </summary>
    public static object? ActivatedObject { get; set; }

    /// <summary>
    /// Guards access to package files. It is never held while waiting for the interface thread, so that thread can safely wait for the lock.
    /// </summary>
    internal Lock Lock { get; }

    /// <summary>
    /// Allows only one saving operation at a time.
    /// </summary>
    private readonly Lock _saveLock = new("Save");

    private bool _changed = false;

    /// <summary>
    /// Saves document under different name.
    /// </summary>
    public IAsyncCommand SaveAs { get; private set; }

    /// <summary>
    /// Copies document item.
    /// </summary>
    public ICommand Copy { get; private set; }

    /// <summary>
    /// Pastes document item.
    /// </summary>
    public ICommand Paste { get; private set; }

    public OperationsManager OperationsManager { get; } = new();

    private IItemViewModel? _activeNode = null;

    private IItemViewModel[] _activeChain = Array.Empty<IItemViewModel>();

    public MediaStorageViewModel Images { get; private set; }

    public MediaStorageViewModel Audio { get; private set; }

    public MediaStorageViewModel Video { get; private set; }

    public MediaStorageViewModel Html { get; private set; }

    public AppSettings Settings => AppSettings.Default;

    public MediaStorageViewModel? TryGetCollectionByMediaType(string mediaType) => mediaType switch
    {
        ContentTypes.Image => Images,
        ContentTypes.Audio => Audio,
        ContentTypes.Video => Video,
        ContentTypes.Html => Html,
        _ => null,
    };

    public MediaStorageViewModel GetCollectionByMediaType(string mediaType) => TryGetCollectionByMediaType(mediaType)
        ?? throw new ArgumentException($"Invalid media type {mediaType}", nameof(mediaType));

    private readonly ILogger<QDocument> _logger;

    private bool _isProgress;

    public bool IsProgress
    {
        get => _isProgress;
        set { if (_isProgress != value) { _isProgress = value; OnPropertyChanged(); } }
    }

    private bool _isDownloading;

    /// <summary>
    /// Are external media files being downloaded. The document can be edited meanwhile.
    /// </summary>
    public bool IsDownloading
    {
        get => _isDownloading;
        private set { if (_isDownloading != value) { _isDownloading = value; OnPropertyChanged(); } }
    }

    private object? _dialog = null;

    public object? Dialog
    {
        get => _dialog;
        set
        {
            if (_dialog != value)
            {
                if (_dialog is WorkspaceViewModel previousWorkspace)
                {
                    previousWorkspace.Closed -= Workspace_Closed;
                    previousWorkspace.Error -= OnError;
                }

                _dialog = value;

                if (_dialog is WorkspaceViewModel workspace)
                {
                    workspace.Closed += Workspace_Closed;
                    workspace.Error += OnError;
                }

                OnPropertyChanged();
            }
        }
    }

    private void Workspace_Closed(WorkspaceViewModel obj) => Dialog = null;

    private string _searchText;

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (_searchText != value)
            {
                _searchText = value;
                OnPropertyChanged();
                MakeSearch();
            }
        }
    }

    private CancellationTokenSource? _cancellation = null;

    private readonly object _searchSync = new();

    private async void MakeSearch()
    {
        lock (_searchSync)
        {
            if (_cancellation != null)
            {
                _cancellation.Cancel();
                _cancellation = null;
            }
        }

        // The active node is not changed when there is nothing to show: a mistyped letter must not move the user to the beginning of the package
        if (string.IsNullOrEmpty(_searchText))
        {
            SearchFailed = false;
            ClearSearchText.CanBeExecuted = false;
            NextSearchResult.CanBeExecuted = false;
            PreviousSearchResult.CanBeExecuted = false;
            return;
        }

        var cancellation = _cancellation = new CancellationTokenSource();
        ClearSearchText.CanBeExecuted = true;

        try
        {
            await Task.Run(() => Search(_searchText, cancellation.Token), cancellation.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception exc)
        {
            OnError(exc);
            return;
        }

        if (cancellation.IsCancellationRequested)
        {
            return; // The text has been changed: another search shows its results
        }

        if (SearchResults != null && SearchResults.Results.Count > 0)
        {
            SearchFailed = false;
            NextSearchResult.CanBeExecuted = true;
            PreviousSearchResult.CanBeExecuted = true;
            Navigate.Execute(SearchResults.Results[SearchResults.Index]);
        }
        else
        {
            SearchFailed = true;
            NextSearchResult.CanBeExecuted = false;
            PreviousSearchResult.CanBeExecuted = false;
        }
    }

    internal void ClearLinks(RoundViewModel round)
    {
        if (!AppSettings.Default.RemoveLinks || OperationsManager.IsMakingUndo || _isLinksClearingBlocked)
        {
            return;
        }

        foreach (var theme in round.Themes)
        {
            ClearLinks(theme);
        }
    }

    internal void ClearLinks(ThemeViewModel theme)
    {
        if (!AppSettings.Default.RemoveLinks || OperationsManager.IsMakingUndo || _isLinksClearingBlocked)
        {
            return;
        }

        foreach (var question in theme.Questions)
        {
            ClearLinks(question);
        }
    }

    internal void ClearLinks(QuestionViewModel question)
    {
        if (!AppSettings.Default.RemoveLinks || OperationsManager.IsMakingUndo || _isLinksClearingBlocked)
        {
            return;
        }

        foreach (var content in GetContent(question.Model))
        {
            ClearLinks(content);
        }
    }

    internal void ClearLinks(ContentItem contentItem)
    {
        if (!AppSettings.Default.RemoveLinks || OperationsManager.IsMakingUndo || _isLinksClearingBlocked || !contentItem.IsRef)
        {
            return;
        }

        var contentType = contentItem.Type;
        var link = contentItem.Value;

        // A package can contain types of content which are unknown to the editor. An error here left the item deleted without a possibility to undo it
        if (TryGetCollectionByMediaType(contentType) is { } collection && !HasLinksTo(contentType, link)) // Called after items removal so works properly
        {
            RemoveFileByName(collection, link);
        }
    }

    private static void RemoveFileByName(MediaStorageViewModel collection, string fileName)
    {
        for (var i = 0; i < collection.Files.Count; i++)
        {
            if (collection.Files[i].Model.Name == fileName)
            {
                collection.DeleteItem.Execute(collection.Files[i]);
                break;
            }
        }
    }

    /// <summary>
    /// Checks is the link exists in document.
    /// </summary>
    private bool HasLinksTo(string contentType, string link)
    {
        if (contentType == ContentTypes.Image && Document.Package.LogoItem is { IsRef: true } logo && logo.Value == link)
        {
            return true;
        }

        return Document.Package.Rounds.SelectMany(GetContent).Any(item => item.IsRef && item.Type == contentType && item.Value == link);
    }

    private bool _searchFailed = false;

    public bool SearchFailed
    {
        get => _searchFailed;
        set { if (_searchFailed != value) { _searchFailed = value; OnPropertyChanged(); } }
    }

    #region Commands

    /// <summary>
    /// Imports another package into current.
    /// </summary>
    public ICommand ImportSiq { get; private set; }

    /// <summary>
    /// Сохранить
    /// </summary>
    public AsyncCommand Save { get; private set; }

    /// <summary>
    /// Save document as a template.
    /// </summary>
    public IAsyncCommand SaveAsTemplate { get; private set; }

    /// <summary>
    /// Exports package into preview image.
    /// </summary>
    public ICommand ExportPreview { get; private set; }

    /// <summary>
    /// Exports package to question database format.
    /// </summary>
    public ICommand ExportBase { get; private set; }
    
    /// <summary>
    /// Экспорт в формат Динабанка
    /// </summary>
    public ICommand ExportDinabank { get; private set; }

    /// <summary>
    /// Exports package to Steam Workshop.
    /// </summary>
    public ICommand ExportToSteam { get; }

    /// <summary>
    /// Экспорт в табличный формат
    /// </summary>
    public ICommand ExportTable { get; private set; }

    /// <summary>
    /// Exports document to YAML format.
    /// </summary>
    public ICommand ExportYaml { get; private set; }

    /// <summary>
    /// Викифицировать пакет
    /// </summary>
    public ICommand Wikify { get; private set; }

    public ICommand ConvertToCompTvSI { get; private set; }

    public ICommand ConvertToCompTvSISimple { get; private set; }

    public ICommand ConvertToSportSI { get; private set; }

    public ICommand ConvertToMillionaire { get; private set; }

    public ICommand Navigate { get; private set; }

    public ICommand SelectThemes { get; private set; }

    public ICommand PlayQuestion { get; private set; }

    public ICommand ExpandAll { get; private set; }

    public ICommand CollapseAllMedia { get; private set; }

    public ICommand ExpandAllMedia { get; private set; }

    public ICommand DownloadAllExternalMedia { get; private set; }

    public ICommand Delete { get; private set; }

    public SimpleCommand NextSearchResult { get; private set; }

    public SimpleCommand PreviousSearchResult { get; private set; }

    public SimpleCommand ClearSearchText { get; private set; }

    #endregion

    private bool _isSideOpened;

    /// <summary>
    /// Is side panel opened.
    /// </summary>
    public bool IsSideOpened
    {
        get => _isSideOpened;
        set
        {
            if (_isSideOpened != value)
            {
                _isSideOpened = value;
                OnPropertyChanged();
            }
        }
    }


    /// <summary>
    /// Current active node.
    /// </summary>
    public IItemViewModel? ActiveNode
    {
        get => _activeNode;
        set
        {
            if (_activeNode != value)
            {
                _activeNode = value;
                OnPropertyChanged();
                SetActiveChain();
                
                if (_activeItem is ContentItemsViewModel contentItems && contentItems.Owner != _activeNode)
                {
                    ActiveItem = null;
                }
            }
        }
    }

    private object? _activeItem;

    public object? ActiveItem
    {
        get => _activeItem;
        set
        {
            if (_activeItem != value)
            {
                if (_activeItem is ContentItemsViewModel contentItems)
                {
                    contentItems.CurrentItem = null;
                }

                _activeItem = value;
                OnPropertyChanged();
            }
        }
    }

    internal DataCollection GetInternalCollection(string name) =>
        name switch
        {
            CollectionNames.ImagesStorageName => Document.Images,
            CollectionNames.AudioStorageName => Document.Audio,
            CollectionNames.VideoStorageName => Document.Video,
            CollectionNames.HtmlStorageName => Document.Html,
            _ => throw new ArgumentException($"Invalid collection name {name}", nameof(name))
        };

    public MediaStorageViewModel GetCollection(string name) =>
        name switch
        {
            CollectionNames.ImagesStorageName => Images,
            CollectionNames.AudioStorageName => Audio,
            CollectionNames.VideoStorageName => Video,
            CollectionNames.HtmlStorageName => Html,
            _ => throw new ArgumentException($"Invalid collection name {name}", nameof(name))
        };

    /// <summary>
    /// Fills a chain of nodes from root to current active node.
    /// </summary>
    private void SetActiveChain()
    {
        var chain = new List<IItemViewModel>();

        for (var current = _activeNode; current != null; current = current.Owner)
        {
            chain.Insert(0, current);
        }

        ActiveChain = chain.ToArray();
    }

    public IItemViewModel[] ActiveChain
    {
        get => _activeChain;
        private set
        {
            _activeChain = value;
            OnPropertyChanged();
        }
    }

    private bool _isDisposed = false;

    public SIDocument Document { get; private set; }

    public PackageViewModel Package { get; }

    public PackageViewModel[] Packages => new PackageViewModel[] { Package };

    private string _path;

    /// <summary>
    /// Путь к файлу пакета
    /// </summary>
    public string Path
    {
        get => _path;
        set
        {
            if (_path != value)
            {
                _path = value;
                _fileState = GetFileState(value);

                OnPropertyChanged();
                OnPropertyChanged(nameof(Header));
                OnPropertyChanged(nameof(ToolTip));
            }
        }
    }

    /// <summary>
    /// State of the package file after it has been read or written by this document.
    /// </summary>
    private (long Length, DateTime Time)? _fileState;

    private static (long Length, DateTime Time)? GetFileState(string path)
    {
        if (path.Length == 0)
        {
            return null;
        }

        var file = new FileInfo(path);
        return file.Exists ? (file.Length, file.LastWriteTimeUtc) : null;
    }

    /// <summary>
    /// Has the package file been changed by another program. An opened file is not locked on macOS: for example, a cloud drive can replace it.
    /// </summary>
    private bool IsChangedOutside() =>
        GetFileState(_path) is { } state && (_fileState is not { } knownState || !IsSameState(state, knownState));

    private static bool IsSameState((long Length, DateTime Time) state, (long Length, DateTime Time) otherState) =>
        state.Length == otherState.Length && (state.Time - otherState.Time).Duration() <= FileTimeAccuracy;

    /// <summary>
    /// Checks if the opened package file is not the one that has been auto-saved.
    /// </summary>
    internal bool IsOtherVersion(DirectoryInfo autoSaveFolder) =>
        _fileState is { } state
        && AutoSaveStorage.TryReadChanges(autoSaveFolder) is { PackageLength: { } length, PackageTime: { } time }
        && !IsSameState(state, (length, time));

    /// <summary>
    /// Some file systems keep time with an accuracy of two seconds.
    /// </summary>
    private static readonly TimeSpan FileTimeAccuracy = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Checks if the file is opened by another tab.
    /// </summary>
    internal Func<string, bool>? IsOpenedInOtherTab { get; set; }

    public override string ToolTip => _path;

    private bool NeedSave() => Changed || string.IsNullOrEmpty(_path);

    protected internal override async ValueTask SaveIfNeededAsync(CancellationToken cancellationToken = default)
    {
        if (!NeedSave())
        {
            return;
        }

        await Save.ExecuteAsync(null);
    }

    protected internal override async ValueTask SaveToTempAsync(CancellationToken cancellationToken = default)
    {
        if (!_changed || _changeCount == _autoSavedChangeCount)
        {
            return;
        }

        await _saveLock.WithLockAsync(async () =>
        {
            if (_isDisposed || !_changed)
            {
                return; // The document has been closed or saved while waiting
            }

            // Autosave document to temp path
            var path = AutoSaveFolder;
            var originalPath = _keptVersionPath != null ? "" : _path;
            var changeCount = _changeCount;

            var fileState = _fileState;
            var hasQualityControl = Document.Package.HasQualityControl;
            var (images, audio, video, html) = (Images.CreateSnapshot(), Audio.CreateSnapshot(), Video.CreateSnapshot(), Html.CreateSnapshot());

            using var content = new MemoryStream();

            using (var writer = SafeXmlWriter.Create(content))
            {
                Document.Package.WriteXml(writer);
            }

            await Task.Run(
                () => AutoSaveStorage.Write(path, originalPath, content.ToArray(), new MediaChanges
                {
                    ImagesChanges = GetChanges(Images, images),
                    AudioChanges = GetChanges(Audio, audio),
                    VideoChanges = GetChanges(Video, video),
                    HtmlChanges = GetChanges(Html, html),
                    HasQualityControl = hasQualityControl,
                    PackageLength = fileState?.Length,
                    PackageTime = fileState?.Time,
                }),
                cancellationToken);

            // A package created from a template, downloaded or opened as a copy has never been saved: after a crash its files cannot be taken from anywhere
            StorageChanges GetChanges(MediaStorageViewModel storage, MediaStorageSnapshot snapshot) =>
                originalPath.Length > 0 ? snapshot.GetChanges() : storage.GetAllFiles(snapshot);

            _logger.LogInformation("Document has been autosaved to {path}", path);
            _autoSavedChangeCount = changeCount;
        },
        cancellationToken);
    }

    private string _filename;

    public string FileName
    {
        get => _filename;
        set
        {
            if (_filename != value)
            {
                _filename = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(Header));
            }
        }
    }

    /// <summary>
    /// Производились ли изменения в документе
    /// </summary>
    public bool Changed
    {
        get => _changed;
        set
        {
            if (_changed != value)
            {
                _changed = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(Header));
            }

            if (_changed)
            {
                _changeCount++;
            }
        }
    }

    /// <summary>
    /// Number of changes. It allows to detect changes made while the document is being saved.
    /// </summary>
    private int _changeCount;

    /// <summary>
    /// Number of changes at the moment of the last auto-save.
    /// </summary>
    private int _autoSavedChangeCount;

    public override string Header => $"{FileName}{(NeedSave() ? "*" : "")}";

    public SearchResults? SearchResults { get; private set; } = null;

    private AuthorsStorageViewModel? _authors;

    public AuthorsStorageViewModel Authors
    {
        get
        {
            if (_authors == null)
            {
                _authors = new AuthorsStorageViewModel(this);
                _authors.Changed += OperationsManager.AddChange;
            }

            return _authors;
        }
    }

    private SourcesStorageViewModel? _sources;

    public SourcesStorageViewModel Sources
    {
        get
        {
            if (_sources == null)
            {
                _sources = new SourcesStorageViewModel(this);
                _sources.Changed += OperationsManager.AddChange;
            }

            return _sources;
        }
    }

    private int _sideIndex = 0;

    public int SideIndex
    {
        get => _sideIndex;
        set
        {
            if (_sideIndex != value)
            {
                _sideIndex = value;
                OnPropertyChanged();
            }
        }
    }

    private StatisticsViewModel? _statistics;

    public StatisticsViewModel Statistics
    {
        get
        {
            if (_statistics == null)
            {
                _statistics = new StatisticsViewModel(this);
                _statistics.Error += OnError;
            }

            return _statistics;
        }
    }

    private void CreatePropertyListeners()
    {
        AttachItem(Package);

        Images.HasChanged += Media_Commited;
        Audio.HasChanged += Media_Commited;
        Video.HasChanged += Media_Commited;
        Html.HasChanged += Media_Commited;
    }

    private void AttachItem(IItemViewModel item)
    {
        Listen(item);
        item.GetModel().PropertyChanged += Object_PropertyValueChanged;

        switch (item)
        {
            case PackageViewModel package:
                package.Rounds.CollectionChanged += Object_CollectionChanged;
                package.Tags.CollectionChanged += Object_CollectionChanged;
                foreach (var round in package.Rounds) AttachItem(round);
                break;

            case RoundViewModel round:
                round.Themes.CollectionChanged += Object_CollectionChanged;
                foreach (var theme in round.Themes) AttachItem(theme);
                break;

            case ThemeViewModel theme:
                theme.Questions.CollectionChanged += Object_CollectionChanged;
                foreach (var question in theme.Questions) AttachItem(question);
                break;

            case QuestionViewModel question:
                AttachParametersListener(question.Parameters);
                question.Right.CollectionChanged += Object_CollectionChanged;
                question.Wrong.CollectionChanged += Object_CollectionChanged;
                question.TypeNameChanged += Question_TypeNameChanged;
                break;
        }
    }

    private void DetachItem(IItemViewModel item)
    {
        StopListen(item);
        item.GetModel().PropertyChanged -= Object_PropertyValueChanged;

        switch (item)
        {
            case PackageViewModel package:
                package.Rounds.CollectionChanged -= Object_CollectionChanged;
                package.Tags.CollectionChanged -= Object_CollectionChanged;
                foreach (var round in package.Rounds) DetachItem(round);
                break;

            case RoundViewModel round:
                round.Themes.CollectionChanged -= Object_CollectionChanged;
                foreach (var theme in round.Themes) DetachItem(theme);
                break;

            case ThemeViewModel theme:
                theme.Questions.CollectionChanged -= Object_CollectionChanged;
                foreach (var question in theme.Questions) DetachItem(question);
                break;

            case QuestionViewModel question:
                DetachParametersLsteners(question.Parameters);
                question.Right.CollectionChanged -= Object_CollectionChanged;
                question.Wrong.CollectionChanged -= Object_CollectionChanged;
                question.TypeNameChanged -= Question_TypeNameChanged;
                break;
        }
    }

    private void AttachAny(object? item)
    {
        switch (item)
        {
            case IItemViewModel node: AttachItem(node); break;
            case StepParameterRecord parameter: AttachParameterListeners(parameter); break;
            case ContentItemViewModel content: content.Model.PropertyChanged += Object_PropertyValueChanged; break;
        }
    }

    private void DetachAny(object? item)
    {
        switch (item)
        {
            case IItemViewModel node: DetachItem(node); break;
            case StepParameterRecord parameter: DetachParameterListeners(parameter); break;
            case ContentItemViewModel content: content.Model.PropertyChanged -= Object_PropertyValueChanged; break;
        }
    }

    private static int CountQuestions(object? item) => item switch
    {
        RoundViewModel round => CountQuestionsInRound(round),
        ThemeViewModel theme => theme.Questions.Count,
        QuestionViewModel => 1,
        _ => 0,
    };

    private void AttachParametersListener(StepParametersViewModel parameters)
    {
        parameters.CollectionChanged += Object_CollectionChanged;

        foreach (var parameter in parameters)
        {
            AttachParameterListeners(parameter);
        }
    }

    private void AttachParameterListeners(StepParameterRecord parameter)
    {
        parameter.Value.PropertyChanged += Object_PropertyValueChanged;
        parameter.Value.Model.PropertyChanged += Object_PropertyValueChanged;

        if (parameter.Value.ContentValue != null)
        {
            parameter.Value.ContentValue.CollectionChanged += Object_CollectionChanged;

            foreach (var item in parameter.Value.ContentValue)
            {
                item.Model.PropertyChanged += Object_PropertyValueChanged;
            }
        }
        else if (parameter.Value.NumberSetValue != null)
        {
            parameter.Value.NumberSetValue.PropertyChanged += Object_PropertyValueChanged;
        }
        else if (parameter.Value.GroupValue != null)
        {
            AttachParametersListener(parameter.Value.GroupValue);
        }
    }

    private void Question_TypeNameChanged(QuestionViewModel question, string oldValue)
    {
        if (question.Parameters == null || OperationsManager.IsMakingUndo)
        {
            return;
        }

        OperationsManager.RecordComplexChange(() => OnTypeNameChanged(question, oldValue));
    }

    private void OnTypeNameChanged(QuestionViewModel question, string oldValue)
    {
        OperationsManager.AddChange(new SimplePropertyValueChange
        {
            Element = question,
            PropertyName = nameof(QuestionViewModel.TypeName),
            Value = oldValue
        });

        var requiredParametes = new List<(string, StepParameter)>();

        var typeName = question.TypeName;

        switch (typeName)
        {
            case QuestionTypes.Secret:
            case QuestionTypes.SecretPublicPrice:
                requiredParametes.Add((QuestionParameterNames.SelectionMode, new StepParameter { SimpleValue = StepParameterValues.SetAnswererSelect_ExceptCurrent }));

                requiredParametes.Add((QuestionParameterNames.Price, new StepParameter
                {
                    Type = StepParameterTypes.NumberSet,
                    NumberSetValue = new NumberSet()
                }));

                requiredParametes.Add((QuestionParameterNames.Theme, new StepParameter { SimpleValue = "" }));
                break;

            case QuestionTypes.SecretNoQuestion:
                requiredParametes.Add((QuestionParameterNames.SelectionMode, new StepParameter { SimpleValue = StepParameterValues.SetAnswererSelect_ExceptCurrent }));

                requiredParametes.Add((QuestionParameterNames.Price, new StepParameter
                {
                    Type = StepParameterTypes.NumberSet,
                    NumberSetValue = new NumberSet()
                }));
                break;

            default:
                break;
        }

        foreach (var parameter in question.Parameters.ToArray())
        {
            if (parameter.Key == QuestionParameterNames.Question
                || parameter.Key == QuestionParameterNames.Answer
                || parameter.Key == QuestionParameterNames.AnswerType
                || parameter.Key == QuestionParameterNames.AnswerOptions
                || parameter.Key == QuestionParameterNames.AnswerDeviation
                || parameter.Key == QuestionParameterNames.AnswerDuration)
            {
                continue;
            }

            var existingParameter = requiredParametes.FirstOrDefault(p => p.Item1 == parameter.Key);

            if (existingParameter.Item2 != null)
            {
                requiredParametes.Remove(existingParameter);
            }
            else
            {
                question.Parameters.Remove(parameter);
            }
        }

        foreach (var parameter in requiredParametes)
        {
            question.Parameters.InsertSorted(new StepParameterRecord(parameter.Item1, new StepParameterViewModel(question, parameter.Item2)));
        }
    }

    private void Object_PropertyValueChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (OperationsManager.IsMakingUndo || sender == null || e.PropertyName == null)
        {
            return;
        }

        if (e is ExtendedPropertyChangedEventArgs<int> extNumber)
        {
            OperationsManager.AddChange(new SimplePropertyValueChange
            {
                Element = sender,
                PropertyName = e.PropertyName,
                Value = extNumber.OldValue
            });
        }
        else if (e is ExtendedPropertyChangedEventArgs<NumberSetMode> extNumberSet)
        {
            var numberSetViewModel = (NumberSetEditorNewViewModel)sender;

            using var change = OperationsManager.BeginComplexChange();

            OperationsManager.AddChange(new SimplePropertyValueChange
            {
                Element = sender,
                PropertyName = e.PropertyName,
                Value = extNumberSet.OldValue
            });

            switch (numberSetViewModel.Mode)
            {
                case NumberSetMode.FixedValue:
                    numberSetViewModel.Maximum = numberSetViewModel.Minimum;
                    break;

                case NumberSetMode.MinimumOrMaximumInRound:
                    numberSetViewModel.Maximum = numberSetViewModel.Minimum = 0;
                    break;

                case NumberSetMode.Range:
                    numberSetViewModel.Step = 0;
                    break;

                case NumberSetMode.RangeWithStep:
                    break;

                default:
                    break;
            }

            change.Commit();
        }
        else if (e is ExtendedPropertyChangedEventArgs<TimeSpan> extTimeSpan)
        {
            OperationsManager.AddChange(new SimplePropertyValueChange
            {
                Element = sender,
                PropertyName = e.PropertyName,
                Value = extTimeSpan.OldValue
            });
        }
        else if (e is ExtendedPropertyChangedEventArgs<bool> extBool)
        {
            OperationsManager.AddChange(new SimplePropertyValueChange
            {
                Element = sender,
                PropertyName = e.PropertyName,
                Value = extBool.OldValue
            });
        }
        else
        {
            if (e is not ExtendedPropertyChangedEventArgs<string> ext)
            {
                return;
            }

            OperationsManager.AddChange(
                new SimplePropertyValueChange
                {
                    Element = sender,
                    PropertyName = e.PropertyName,
                    Value = ext.OldValue
                });
        }
    }

    private void Media_Commited() => Changed = true;

    private void Listen(IItemViewModel owner)
    {
        owner.Info.Authors.CollectionChanged += Object_CollectionChanged;
        owner.Info.Sources.CollectionChanged += Object_CollectionChanged;
        owner.Info.Comments.PropertyChanged += Object_PropertyValueChanged;
        owner.Info.ShowmanComments.PropertyChanged += Object_PropertyValueChanged;
    }

    private void StopListen(IItemViewModel owner)
    {
        owner.Info.Authors.CollectionChanged -= Object_CollectionChanged;
        owner.Info.Sources.CollectionChanged -= Object_CollectionChanged;
        owner.Info.Comments.PropertyChanged -= Object_PropertyValueChanged;
        owner.Info.ShowmanComments.PropertyChanged -= Object_PropertyValueChanged;
    }

    private void Object_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (sender == null)
        {
            return;
        }

        switch (e.Action)
        {
            case NotifyCollectionChangedAction.Add:
                if (e.NewItems == null)
                {
                    return;
                }

                foreach (var item in e.NewItems)
                {
                    AttachAny(item);
                    QuestionCount += CountQuestions(item);
                }
                break;

            case NotifyCollectionChangedAction.Remove:
                if (e.OldItems == null)
                {
                    return;
                }

                foreach (var item in e.OldItems)
                {
                    DetachAny(item);
                    QuestionCount -= CountQuestions(item);
                }
                break;

            case NotifyCollectionChangedAction.Replace:
                if (e.NewItems == null || e.OldItems == null)
                {
                    return;
                }

                if (e.NewItems.Count == e.OldItems.Count)
                {
                    bool equals = true;

                    for (int i = 0; i < e.NewItems.Count; i++)
                    {
                        if (!Equals(e.NewItems[i], e.OldItems[i]))
                        {
                            equals = false;
                            break;
                        }
                    }

                    if (equals)
                    {
                        return;
                    }
                }

                foreach (var oldItem in e.OldItems)
                {
                    DetachAny(oldItem);
                    QuestionCount -= CountQuestions(oldItem);
                }

                foreach (var newItem in e.NewItems)
                {
                    AttachAny(newItem);
                    QuestionCount += CountQuestions(newItem);
                }

                break;

            case NotifyCollectionChangedAction.Reset:
                // On reset, recompute the entire count
                QuestionCount = CountTotalQuestions();
                return;
        }

        if (!OperationsManager.IsMakingUndo)
        {
            OperationsManager.AddChange(new CollectionChange((IList)sender, e));
        }
    }

    private void DetachParametersLsteners(StepParametersViewModel parameters)
    {
        parameters.CollectionChanged -= Object_CollectionChanged;

        foreach (var parameter in parameters)
        {
            DetachParameterListeners(parameter);
        }
    }

    private void DetachParameterListeners(StepParameterRecord parameter)
    {
        parameter.Value.PropertyChanged -= Object_PropertyValueChanged;
        parameter.Value.Model.PropertyChanged -= Object_PropertyValueChanged;

        if (parameter.Value.ContentValue != null)
        {
            parameter.Value.ContentValue.CollectionChanged -= Object_CollectionChanged;

            foreach (var contentItem in parameter.Value.ContentValue)
            {
                contentItem.Model.PropertyChanged -= Object_PropertyValueChanged;
            }
        }
        else if (parameter.Value.NumberSetValue != null)
        {
            parameter.Value.NumberSetValue.PropertyChanged -= Object_PropertyValueChanged;
        }
        else if (parameter.Value.GroupValue != null)
        {
            DetachParametersLsteners(parameter.Value.GroupValue);
        }
    }

    /// <summary>
    /// Counts the total number of questions in the entire package.
    /// </summary>
    private int CountTotalQuestions() =>
        Package.Rounds.Sum(round => CountQuestionsInRound(round));

    /// <summary>
    /// Counts the total number of questions in a round.
    /// </summary>
    private static int CountQuestionsInRound(RoundViewModel round) =>
        round.Themes.Sum(theme => theme.Questions.Count);

    /// <summary>
    /// Counts the questions that have both content and a right answer filled in.
    /// </summary>
    private int CountFilledQuestions()
    {
        // Theme counters are refreshed together with the package counter (same delayed pass)
        foreach (var round in Package.Rounds)
        {
            foreach (var theme in round.Themes)
            {
                theme.UpdateStats();
            }
        }

        return Package.Rounds.Sum(round => round.Themes.Sum(theme => theme.Questions.Count(question => question.Model.IsFilled())));
    }

    public StorageContextViewModel StorageContext { get; set; }

    private bool _isLinksClearingBlocked;


    private readonly IClipboardService _clipboardService;
    private readonly ILoggerFactory _loggerFactory;
    private readonly ISIStatisticsServiceClient _statisticsClient;

    private bool _hasQuestionStatistics;

    /// <summary>
    /// Gets whether question statistics are loaded and available.
    /// </summary>
    public bool HasQuestionStatistics
    {
        get => _hasQuestionStatistics;
        private set
        {
            if (_hasQuestionStatistics != value)
            {
                _hasQuestionStatistics = value;
                OnPropertyChanged();
            }
        }
    }

    private bool _showQuestionStatistics;

    /// <summary>
    /// Gets or sets whether to show question statistics in the tree view.
    /// </summary>
    public bool ShowQuestionStatistics
    {
        get => _showQuestionStatistics;
        set
        {
            if (_showQuestionStatistics != value)
            {
                _showQuestionStatistics = value;
                OnPropertyChanged();

                if (value)
                {
                    ExpandAll.Execute(true);

                    if (!HasQuestionStatistics)
                    {
                        _ = LoadQuestionStatisticsAsync();
                    }
                }
            }
        }
    }

    private bool _isLoadingStatistics;

    /// <summary>
    /// Gets whether statistics are currently being loaded.
    /// </summary>
    public bool IsLoadingStatistics
    {
        get => _isLoadingStatistics;
        private set
        {
            if (_isLoadingStatistics != value)
            {
                _isLoadingStatistics = value;
                OnPropertyChanged();
            }
        }
    }

    private int _gamesFinishedPercent;

    /// <summary>
    /// Gets the percentage of games finished (relative to games started).
    /// </summary>
    public int GamesFinishedPercent
    {
        get => _gamesFinishedPercent;
        private set
        {
            if (_gamesFinishedPercent != value)
            {
                _gamesFinishedPercent = value;
                OnPropertyChanged();
            }
        }
    }

    private int _gamesStartedCount;

    /// <summary>
    /// Gets the number of games started for this package.
    /// </summary>
    public int GamesStartedCount
    {
        get => _gamesStartedCount;
        private set
        {
            if (_gamesStartedCount != value)
            {
                _gamesStartedCount = value;
                OnPropertyChanged();
            }
        }
    }

    private int _gamesFinishedCount;

    /// <summary>
    /// Gets the number of games finished for this package.
    /// </summary>
    public int GamesFinishedCount
    {
        get => _gamesFinishedCount;
        private set
        {
            if (_gamesFinishedCount != value)
            {
                _gamesFinishedCount = value;
                OnPropertyChanged();
            }
        }
    }

    private int _questionCount;

    /// <summary>
    /// Gets the total number of questions in the document.
    /// </summary>
    public int QuestionCount
    {
        get => _questionCount;
        private set
        {
            if (_questionCount != value)
            {
                _questionCount = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(AllQuestionsFilled));
            }
        }
    }

    private int _filledQuestionCount;

    /// <summary>
    /// Gets the number of questions that have both content and a right answer filled in.
    /// </summary>
    public int FilledQuestionCount
    {
        get => _filledQuestionCount;
        private set
        {
            if (_filledQuestionCount != value)
            {
                _filledQuestionCount = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(AllQuestionsFilled));
            }
        }
    }

    /// <summary>
    /// Gets whether every question in the document is filled.
    /// </summary>
    public bool AllQuestionsFilled => QuestionCount > 0 && FilledQuestionCount == QuestionCount;

    private readonly IPackageTemplatesRepository _packageTemplatesRepository;
    private readonly IDocumentViewModelFactory _documentViewModelFactory;

    public QDocument(
        SIDocument document,
        StorageContextViewModel storageContextViewModel,
        IPackageTemplatesRepository packageTemplatesRepository,
        IDocumentViewModelFactory documentViewModelFactory,
        IClipboardService clipboardService,
        ILoggerFactory loggerFactory,
        ISIStatisticsServiceClient statisticsClient)
    {
        Lock = new Lock(document.Package.Name);

        OperationsManager.Changed += OperationsManager_Changed;
        OperationsManager.Error += OperationsManager_Error;

        _packageTemplatesRepository = packageTemplatesRepository;
        _documentViewModelFactory = documentViewModelFactory;
        _clipboardService = clipboardService;
        _loggerFactory = loggerFactory;
        _statisticsClient = statisticsClient;
        _logger = loggerFactory.CreateLogger<QDocument>();

        StorageContext = storageContextViewModel;

        ImportSiq = new SimpleCommand(ImportSiq_Executed);

        Save = new AsyncCommand(Save_Executed);
        SaveAs = new AsyncCommand(SaveAs_Executed);
        SaveAsTemplate = new AsyncCommand(SaveAsTemplate_Executed);

        ExportPreview = new SimpleCommand(ExportPreview_Executed);
        ExportBase = new SimpleCommand(ExportBase_Executed);
        ExportDinabank = new SimpleCommand(ExportDinabank_Executed);
        ExportToSteam = new SimpleCommand(ExportToSteam_Executed);
        ExportTable = new SimpleCommand(ExportTable_Executed);
        ExportYaml = new SimpleCommand(ExportYaml_Executed);

        ConvertToCompTvSI = new SimpleCommand(ConvertToCompTvSI_Executed);
        ConvertToCompTvSISimple = new SimpleCommand(ConvertToCompTvSISimple_Executed);
        ConvertToMillionaire = new SimpleCommand(ConvertToMillionaire_Executed);
        ConvertToSportSI = new SimpleCommand(ConvertToSportSI_Executed);

        Wikify = new SimpleCommand(Wikify_Executed);

        Navigate = new SimpleCommand(Navigate_Executed);

        SelectThemes = new SimpleCommand(SelectThemes_Executed);
        PlayQuestion = new SimpleCommand(PlayQuestion_Executed);

        ExpandAll = new SimpleCommand(ExpandAll_Executed);

        CollapseAllMedia = new SimpleCommand(CollapseAllMedia_Executed);
        ExpandAllMedia = new SimpleCommand(ExpandAllMedia_Executed);
        DownloadAllExternalMedia = new SimpleCommand(DownloadAllExternalMedia_Executed);

        Delete = new SimpleCommand(Delete_Executed);

        Copy = new SimpleCommand(Copy_Executed);
        Paste = new SimpleCommand(Paste_Executed);

        NextSearchResult = new SimpleCommand(NextSearchResult_Executed) { CanBeExecuted = false };
        PreviousSearchResult = new SimpleCommand(PreviousSearchResult_Executed) { CanBeExecuted = false };
        ClearSearchText = new SimpleCommand(ClearSearchText_Executed) { CanBeExecuted = false };

        _filename = "";
        _path = "";
        _searchText = "";

        Document = document;
        Package = new PackageViewModel(Document.Package, this);
        Package.Info.Authors.UpdateCommands();

        Package.IsExpanded = true;
        Package.IsSelected = true;
        ActiveNode = Package;

        foreach (var round in Package.Rounds)
        {
            round.IsExpanded = true;
        }

        var msvmLogger = loggerFactory.CreateLogger<MediaStorageViewModel>();

        Images = new MediaStorageViewModel(this, Document.Images, Resources.Images, msvmLogger, true);
        Audio = new MediaStorageViewModel(this, Document.Audio, Resources.Audio, msvmLogger);
        Video = new MediaStorageViewModel(this, Document.Video, Resources.Video, msvmLogger);
        Html = new MediaStorageViewModel(this, Document.Html, Resources.Html, msvmLogger);

        Images.Changed += OperationsManager.AddChange;
        Audio.Changed += OperationsManager.AddChange;
        Video.Changed += OperationsManager.AddChange;
        Html.Changed += OperationsManager.AddChange;

        Authors.Error += OnError;
        Sources.Error += OnError;
        Images.Error += OnError;
        Audio.Error += OnError;
        Video.Error += OnError;
        Html.Error += OnError;

        CreatePropertyListeners();

        // Initialize question count after package is loaded and listeners are set up
        QuestionCount = CountTotalQuestions();
        FilledQuestionCount = CountFilledQuestions();
    }

    private void OperationsManager_Error(Exception exc) => OnError(exc);

    private void OperationsManager_Changed()
    {
        Changed = true; // TODO: delegate all change logic to OperationsManager
        ScheduleFilledQuestionCountUpdate();
    }

    private bool _filledQuestionCountUpdateScheduled;

    /// <summary>
    /// Updates the filled question count after a delay merging the changes that happen during it.
    /// </summary>
    /// <remarks>
    /// Recounting the whole package on each change would be too slow,
    /// so the recount is delayed and performed only once for a series of changes.
    /// </remarks>
    private async void ScheduleFilledQuestionCountUpdate()
    {
        if (_filledQuestionCountUpdateScheduled)
        {
            return;
        }

        _filledQuestionCountUpdateScheduled = true;

        try
        {
            await Task.Delay(FilledQuestionCountUpdateDelay);
            FilledQuestionCount = CountFilledQuestions();
        }
        catch (Exception exc)
        {
            OnError(exc);
        }
        finally
        {
            _filledQuestionCountUpdateScheduled = false;
        }
    }

    private ICollection<string> FillFiles(MediaStorageViewModel mediaStorage, int maxFileSize, List<WarningViewModel> warnings)
    {
        var files = new List<string>();

        foreach (var item in mediaStorage.Files)
        {
            var name = item.Model.Name;

            if (files.Contains(name))
            {
                warnings.Add(new WarningViewModel(string.Format(Resources.FileIsDuplicated, name), () => NavigateToStorageItem(mediaStorage, item)));
            }

            if (AppSettings.Default.CheckFileSize && mediaStorage.GetLength(item.Model.Name) > maxFileSize * 1024 * 1024)
            {
                warnings.Add(new WarningViewModel(string.Format(Resources.InvalidFileSize, name, maxFileSize), () => NavigateToStorageItem(mediaStorage, item)));
            }

            files.Add(name);
        }

        return files;
    }

    internal void NavigateToStorageItem(MediaStorageViewModel mediaStorage, MediaItemViewModel? item)
    {
        IsSideOpened = true;
        SideIndex = mediaStorage == Images ? 2 : (mediaStorage == Audio ? 3 : (mediaStorage == Video ? 4 : 5));
        mediaStorage.CurrentFile = item;
    }

    /// <summary>
    /// Checks missing and unused files in document.
    /// </summary>
    internal async Task<(IEnumerable<WarningViewModel>, string)> CheckLinksAsync()
    {
        var warnings = new List<WarningViewModel>();
        var errors = new List<string>();
        var recommendedSize = Quality.FileSizeMb;

        var images = FillFiles(Images, recommendedSize[CollectionNames.ImagesStorageName], warnings);
        var audio = FillFiles(Audio, recommendedSize[CollectionNames.AudioStorageName], warnings);
        var video = FillFiles(Video, recommendedSize[CollectionNames.VideoStorageName], warnings);
        var html = FillFiles(Html, recommendedSize[CollectionNames.HtmlStorageName], warnings);

        CheckCommonFiles(images, audio, video, html, errors);

        var (usedImages, usedAudio, usedVideo, usedHtml) = await CollectUsedFilesAsync(images, warnings);

        foreach (var item in images.Except(usedImages))
        {
            warnings.Add(
                new WarningViewModel(string.Format(Resources.UnusedFile, item),
                () => NavigateToStorageItem(Images, Images.Files.FirstOrDefault(f => f.Model.Name == item))));
        }

        foreach (var item in audio.Except(usedAudio))
        {
            warnings.Add(
                new WarningViewModel(string.Format(Resources.UnusedFile, item),
                () => NavigateToStorageItem(Audio, Audio.Files.FirstOrDefault(f => f.Model.Name == item))));
        }

        foreach (var item in video.Except(usedVideo))
        {
            warnings.Add(
                new WarningViewModel(string.Format(Resources.UnusedFile, item),
                () => NavigateToStorageItem(Video, Video.Files.FirstOrDefault(f => f.Model.Name == item))));
        }

        foreach (var item in html.Except(usedHtml))
        {
            warnings.Add(
                new WarningViewModel(string.Format(Resources.UnusedFile, item),
                () => NavigateToStorageItem(Html, Html.Files.FirstOrDefault(f => f.Model.Name == item))));
        }

        return (warnings, string.Join(Environment.NewLine, errors));
    }

    private async Task<(ICollection<string> usedImages,
        ICollection<string> usedAudio,
        ICollection<string> usedVideo,
        ICollection<string> usedHtml)>
        CollectUsedFilesAsync(
        ICollection<string> images,
        List<WarningViewModel> warnings)
    {
        var usedImages = new HashSet<string>();
        var usedAudio = new HashSet<string>();
        var usedVideo = new HashSet<string>();
        var usedHtml = new HashSet<string>();
        var links = new List<(string Link, Action Navigate)>();

        var logoItem = Document.Package.LogoItem;

        if (logoItem != null && logoItem.IsRef)
        {
            if (images.Contains(logoItem.Value))
            {
                usedImages.Add(logoItem.Value);
            }
            else
            {
                warnings.Add(new WarningViewModel(
                    string.Format(Resources.MissingLogoFile, logoItem.Value),
                    () => ActiveNode = Package));
            }
        }

        foreach (var round in Package.Rounds)
        {
            foreach (var theme in round.Themes)
            {
                foreach (var question in theme.Questions)
                {
                    foreach (var item in question.Model.GetScriptContent().Where(item => item.IsRef))
                    {
                        (item.Type switch
                        {
                            ContentTypes.Image => usedImages,
                            ContentTypes.Audio => usedAudio,
                            ContentTypes.Video => usedVideo,
                            ContentTypes.Html => usedHtml,
                            _ => null
                        })?.Add(item.Value);
                    }

                    foreach (var contentItemViewModel in question.GetContent())
                    {
                        var owner = contentItemViewModel.Owner;

                        if (owner == null)
                        {
                            continue;
                        }

                        var contentItem = contentItemViewModel.Model;
                        HashSet<string> usedFiles;

                        void navigateToItem()
                        {
                            Navigate.Execute(question);
                            ActiveItem = owner;
                            owner.CurrentItem = contentItemViewModel;
                        }

                        switch (contentItem.Type)
                        {
                            case ContentTypes.Image:
                                usedFiles = usedImages;
                                break;

                            case ContentTypes.Audio:
                                usedFiles = usedAudio;
                                break;

                            case ContentTypes.Video:
                                usedFiles = usedVideo;
                                break;

                            case ContentTypes.Html:
                                usedFiles = usedHtml;
                                break;

                            default:
                                continue;
                        }

                        var collection = TryGetCollectionByMediaType(contentItem.Type);

                        if (collection != null && collection.Files.Any(f => f.Model.Name == contentItem.Value))
                        {
                            usedFiles.Add(contentItem.Value);
                        }
                        else if (!contentItem.IsRef)
                        {
                            links.Add((contentItem.Value, navigateToItem)); // External file
                        }
                        else
                        {
                            // Names inside the archive are escaped, and the game finds files by them too: such a file must not be removed as unused
                            usedFiles.Add(Uri.UnescapeDataString(contentItem.Value));

                            warnings.Add(new WarningViewModel(
                                $"{Resources.MissingFile} \"{contentItem.Value}\"",
                                navigateToItem));
                        }
                    }
                }
            }
        }

        // The user can change the package while servers are answering, so it must be already read
        await CheckExternalLinksAsync(links, warnings);
        return (usedImages, usedAudio, usedVideo, usedHtml);
    }

    private static async Task CheckExternalLinksAsync(List<(string Link, Action Navigate)> links, List<WarningViewModel> warnings)
    {
        using var limit = new SemaphoreSlim(MaximumLinkRequestCount);
        var errors = await Task.WhenAll(links.Select(item => item.Link).Distinct().Select(checkAsync));

        foreach (var (link, error) in errors.Where(result => result.Error != null))
        {
            warnings.AddRange(links
                .Where(item => item.Link == link)
                .Select(item => new WarningViewModel($"{Resources.MissingLink} \"{link}\" ({error})", item.Navigate)));
        }

        async Task<(string Link, string? Error)> checkAsync(string link)
        {
            await limit.WaitAsync();

            try
            {
                return (link, await CheckExternalLinkAsync(link));
            }
            finally
            {
                limit.Release();
            }
        }
    }

    /// <summary>
    /// Number of external links which are checked at the same time.
    /// </summary>
    private const int MaximumLinkRequestCount = 8;

    /// <summary>
    /// Checks that the external media is available.
    /// </summary>
    /// <returns>Error message or null.</returns>
    private static async Task<string?> CheckExternalLinkAsync(string uri)
    {
        if (!Uri.TryCreate(uri, UriKind.Absolute, out var absoluteUri) || absoluteUri.Scheme != Uri.UriSchemeHttp && absoluteUri.Scheme != Uri.UriSchemeHttps)
        {
            return "URI";
        }

        try
        {
            using var cancellation = new CancellationTokenSource(ExternalLinkTimeout);
            using var request = new HttpRequestMessage(HttpMethod.Head, absoluteUri);
            using var response = await HttpClient.SendAsync(request, cancellation.Token);

            return response.IsSuccessStatusCode ? null : $"{(int)response.StatusCode} {response.ReasonPhrase}";
        }
        catch (Exception exc) when (exc is HttpRequestException or OperationCanceledException or InvalidOperationException or NotSupportedException)
        {
            return exc.GetDescription();
        }
    }

    private static readonly TimeSpan ExternalLinkTimeout = TimeSpan.FromSeconds(7);

    private static void CheckCommonFiles(ICollection<string> images, ICollection<string> audio, ICollection<string> video, ICollection<string> html, List<string> errors)
    {
        var crossList = images.Intersect(audio)
            .Union(images.Intersect(video))
            .Union(audio.Intersect(video))
            .Union(images.Intersect(html))
            .Union(audio.Intersect(html))
            .Union(video.Intersect(html))
            .ToArray();

        if (crossList.Length == 0)
        {
            return;
        }

        foreach (var item in crossList)
        {
            errors.Add(string.Format(Resources.FileInMultipleCategories, item));
        }
    }

    internal void Copy_Executed(object? arg)
    {
        if (_activeNode == null)
        {
            return;
        }

        try
        {
            var itemData = new InfoOwnerData(this, _activeNode);
            _clipboardService.SetData(ClipboardKey, JsonSerializer.Serialize(itemData));
        }
        catch (Exception exc)
        {
            OnError(exc);
        }
    }

    internal void Paste_Executed(object? arg)
    {
        if (_activeNode == null)
        {
            return;
        }

        if (!_clipboardService.ContainsData(ClipboardKey))
        {
            return;
        }

        try
        {
            using var change = OperationsManager.BeginComplexChange();

            var clipboardData = _clipboardService.GetData(ClipboardKey);

            InfoOwnerData? itemData = clipboardData switch
            {
                InfoOwnerData data => data,
                string json => JsonSerializer.Deserialize<InfoOwnerData>(json),
                _ => null,
            };

            if (itemData == null)
            {
                return;
            }

            var level = itemData.ItemLevel;

            if (level == InfoOwnerData.Level.Round)
            {
                var round = (Round)ImportItem(itemData);

                if (_activeNode is PackageViewModel myPackage)
                {
                    myPackage.Rounds.Add(new RoundViewModel(round));
                }
                else
                {
                    if (_activeNode is RoundViewModel myRound && myRound.OwnerPackage != null)
                    {
                        myRound.OwnerPackage.Rounds.Insert(myRound.OwnerPackage.Rounds.IndexOf(myRound) + 1, new RoundViewModel(round));
                    }
                    else
                    {
                        return;
                    }
                }
            }
            else if (level == InfoOwnerData.Level.Theme)
            {
                var theme = (Theme)ImportItem(itemData);

                if (_activeNode is RoundViewModel myRound)
                {
                    myRound.Themes.Add(new ThemeViewModel(theme));
                }
                else
                {
                    if (_activeNode is ThemeViewModel myTheme && myTheme.OwnerRound != null)
                    {
                        myTheme.OwnerRound.Themes.Insert(
                            myTheme.OwnerRound.Themes.IndexOf(myTheme) + 1,
                            new ThemeViewModel(theme));
                    }
                    else
                    {
                        return;
                    }
                }
            }
            else if (level == InfoOwnerData.Level.Question)
            {
                var question = (Question)ImportItem(itemData);

                if (_activeNode is ThemeViewModel myTheme)
                {
                    myTheme.Questions.Add(new QuestionViewModel(question));
                }
                else
                {
                    if (_activeNode is QuestionViewModel myQuestion && myQuestion.OwnerTheme != null)
                    {
                        myQuestion.OwnerTheme.Questions.Insert(
                            myQuestion.OwnerTheme.Questions.IndexOf(myQuestion) + 1,
                            new QuestionViewModel(question));
                    }
                    else
                    {
                        return;
                    }
                }
            }
            else
            {
                return;
            }

            change.Commit();
        }
        catch (Exception exc)
        {
            OnError(exc);
        }
    }

    /// <summary>
    /// Creates an item copied from this or another document and imports everything it refers to: authors, sources and media.
    /// </summary>
    /// <remarks>
    /// When the document already contains a different file with the same name, the imported file is renamed together with its references.
    /// Such a file was not imported earlier, so the item silently showed wrong media.
    /// </remarks>
    /// <param name="data">Copied data.</param>
    public InfoOwner ImportItem(InfoOwnerData data)
    {
        var item = data.GetItem();
        var missingFiles = new List<string>();

        data.Images = ResolveNameConflicts(item, ContentTypes.Image, data.Images, missingFiles);
        data.Audio = ResolveNameConflicts(item, ContentTypes.Audio, data.Audio, missingFiles);
        data.Video = ResolveNameConflicts(item, ContentTypes.Video, data.Video, missingFiles);
        data.Html = ResolveNameConflicts(item, ContentTypes.Html, data.Html, missingFiles);

        ApplyData(data);

        if (missingFiles.Count > 0)
        {
            PlatformManager.Instance.ShowExclamationMessage(string.Format(Resources.PastedMediaMissing, string.Join(", ", missingFiles)));
        }

        return item;
    }

    /// <summary>
    /// Gives new names to files whose names are already used by other files of the document.
    /// </summary>
    private Dictionary<string, string> ResolveNameConflicts(InfoOwner item, string contentType, Dictionary<string, string> files, List<string> missingFiles)
    {
        var storage = GetCollectionByMediaType(contentType);
        var reservedNames = new HashSet<string>(files.Keys); // Other files of the same item
        var newNames = new Dictionary<string, string>();
        var result = new Dictionary<string, string>();

        foreach (var (name, path) in files)
        {
            var isAvailable = File.Exists(path);
            reservedNames.Remove(name);

            // The file could be already added earlier with another name.
            // If the copied file does not exist any more, the reference must not lead to another file with the same name
            var newName = FileHelper.GenerateUniqueFileName(
                MediaStorageViewModel.GetPortableName(name),
                value => reservedNames.Contains(value) || storage.GetLength(value) > -1 && (!isAvailable || !HasSameContent(storage, value, path)));

            reservedNames.Add(newName);
            newNames[name] = newName;

            if (isAvailable)
            {
                result[newName] = path;
            }
            else
            {
                missingFiles.Add(name);
            }
        }

        foreach (var contentItem in GetContent(item))
        {
            if (contentItem.IsRef && contentItem.Type == contentType && newNames.TryGetValue(contentItem.Value, out var newName))
            {
                contentItem.Value = newName;
            }
        }

        return result;
    }

    private static IEnumerable<ContentItem> GetContent(InfoOwner item) => item switch
    {
        Round round => round.Themes.SelectMany(GetContent),
        Theme theme => theme.Questions.SelectMany(GetContent),
        Question question => question.GetContent().Concat(question.GetScriptContent()),
        _ => Array.Empty<ContentItem>()
    };

    private static bool HasSameContent(MediaStorageViewModel storage, string name, string path)
    {
        try
        {
            if (storage.GetLength(name) != new FileInfo(path).Length)
            {
                return false;
            }

            var existingPath = storage.Wrap(name).Uri;

            if (existingPath == path)
            {
                return true;
            }

            using var existingStream = File.OpenRead(existingPath);
            using var stream = File.OpenRead(path);

            return System.Security.Cryptography.SHA256.HashData(existingStream).AsSpan().SequenceEqual(System.Security.Cryptography.SHA256.HashData(stream));
        }
        catch (IOException)
        {
            return false;
        }
    }

    /// <summary>
    /// Applies data from other document into current.
    /// </summary>
    /// <param name="data">Document data to import.</param>
    public void ApplyData(InfoOwnerData data)
    {
        foreach (var author in data.Authors)
        {
            if (!Authors.Collection.Any(x => x.Id == author.Id))
            {
                Authors.Collection.Add(author);
            }
        }

        foreach (var source in data.Sources)
        {
            if (!Sources.Collection.Any(x => x.Id == source.Id))
            {
                Sources.Collection.Add(source);
            }
        }

        var tempMediaDirectory = System.IO.Path.Combine(System.IO.Path.GetTempPath(), AppSettings.ProductName, AppSettings.MediaFolderName);
        Directory.CreateDirectory(tempMediaDirectory);

        ApplyMedia(Images, data.Images, tempMediaDirectory);
        ApplyMedia(Audio, data.Audio, tempMediaDirectory);
        ApplyMedia(Video, data.Video, tempMediaDirectory);
        ApplyMedia(Html, data.Html, tempMediaDirectory);
    }

    /// <summary>
    /// Adds missing media files. Files with the same names are handled by <see cref="ImportItem" />.
    /// </summary>
    private static void ApplyMedia(MediaStorageViewModel storage, Dictionary<string, string> files, string tempMediaDirectory)
    {
        foreach (var (name, path) in files)
        {
            if (storage.GetLength(name) > -1 || !File.Exists(path))
            {
                continue;
            }

            // The file can belong to another document which will be closed earlier
            var tempFile = System.IO.Path.Combine(tempMediaDirectory, Guid.NewGuid().ToString("N") + System.IO.Path.GetExtension(path));
            File.Copy(path, tempFile);
            storage.AddFile(tempFile, name);
        }
    }

    private void NextSearchResult_Executed(object? arg) => ShowSearchResult(1);

    private void PreviousSearchResult_Executed(object? arg) => ShowSearchResult(-1);

    /// <summary>
    /// Shows the next or the previous result. Nodes removed from the package after the search are skipped.
    /// </summary>
    private void ShowSearchResult(int step)
    {
        if (SearchResults is not { Results: { Count: > 0 } results } search)
        {
            return;
        }

        for (var i = 0; i < results.Count; i++)
        {
            search.Index = (search.Index + step + results.Count) % results.Count;

            if (IsInPackage(results[search.Index]))
            {
                Navigate.Execute(results[search.Index]);
                return;
            }
        }
    }

    private bool IsInPackage(IItemViewModel item)
    {
        while (item.Owner != null)
        {
            item = item.Owner;
        }

        return item == Package;
    }

    private void ClearSearchText_Executed(object? arg) => SearchText = "";

    private async void ImportSiq_Executed(object? arg)
    {
        var files = PlatformManager.Instance.ShowOpenUI();

        if (files == null)
        {
            return;
        }

        try
        {
            var rounds = new List<InfoOwnerData>();

            foreach (var file in files)
            {
                rounds.AddRange(await Task.Run(() => LoadRounds(file)));
            }

            // The document is changed when everything has been loaded
            using var change = OperationsManager.BeginComplexChange();

            foreach (var round in rounds)
            {
                Package.Rounds.Add(new RoundViewModel((Round)ImportItem(round)));
            }

            change.Commit();
        }
        catch (Exception exc)
        {
            OnError(exc);
        }
    }

    /// <summary>
    /// Loads rounds of another package unpacking their media files.
    /// </summary>
    private static InfoOwnerData[] LoadRounds(string file)
    {
        var mediaFolder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), AppSettings.ProductName, AppSettings.TempMediaFolderName, Guid.NewGuid().ToString("N"));
        var unpackedFiles = new Dictionary<(string type, string name), string?>();

        using var stream = File.OpenRead(file);
        using var document = SIDocument.Load(stream);

        return document.Package.Rounds.Select(round => new InfoOwnerData(document, round, getMediaPath)).ToArray();

        string? getMediaPath(ContentItem contentItem)
        {
            var key = (contentItem.Type, contentItem.Value);

            if (!unpackedFiles.TryGetValue(key, out var path))
            {
                unpackedFiles[key] = path = Unpack(document, contentItem, mediaFolder);
            }

            return path;
        }
    }

    private static string? Unpack(SIDocument document, ContentItem contentItem, string folder)
    {
        try
        {
            if (document.TryGetMedia(contentItem) is not { HasStream: true } media)
            {
                return null;
            }

            Directory.CreateDirectory(folder);

            // The original name is not used in the path: it can contain anything
            var path = System.IO.Path.Combine(folder, Guid.NewGuid().ToString("N") + System.IO.Path.GetExtension(contentItem.Value));

            using var mediaStream = media.Stream!;
            using var fileStream = File.Create(path);
            mediaStream.CopyTo(fileStream);

            return path;
        }
        catch (InvalidDataException exc)
        {
            throw new IOException(string.Format(Resources.DamagedMediaFile, contentItem.Value), exc);
        }
    }

    private async Task Save_Executed(object? arg)
    {
        try
        {
            if (AppSettings.Default.AskToSetTagsOnSave && Package.Tags.Count == 0)
            {
                Package.AddTags.Execute(null);
            }

            if (_path.Length > 0)
            {
                if (File.Exists(_path))
                {
                    if (!IsChangedOutside() || await ConfirmOverwritingAsync())
                    {
                        await SaveInternalAsync();
                    }
                }
                else
                {
                    await SaveAsInternalAsync(_path);
                }
            }
            else
            {
                await SaveAsAsync();
            }
        }
        catch (Exception exc)
        {
            _logger.LogError(exc, "Saving error: {error}", exc.Message);
            OnError(exc, Resources.DocumentSavingError);
        }
    }

    /// <summary>
    /// Asks what to do when the package has been changed by another program.
    /// </summary>
    /// <returns>Should the file be overwritten.</returns>
    private async Task<bool> ConfirmOverwritingAsync()
    {
        var overwrite = false;
        var saveAs = false;

        PlatformManager.Instance.ShowSelectOptionDialog(
            string.Format(Resources.FileChangedOutside, _path),
            new UserOption(Resources.SaveUnderOtherName, "", () => saveAs = true),
            new UserOption(Resources.Overwrite, "", () => overwrite = true),
            new UserOption(Resources.CancelSaving, "", () => { }));

        if (saveAs)
        {
            await SaveAsAsync();
        }

        return overwrite;
    }

    private async Task SaveAsTemplate_Executed(object? arg)
    {
        try
        {
            var templateName = PlatformManager.Instance.AskText(Resources.TemplateName);

            if (string.IsNullOrWhiteSpace(templateName))
            {
                return;
            }

            var templateFolder = IPackageTemplatesRepository.TemplateFolder;
            Directory.CreateDirectory(templateFolder);

            var templateFileName = System.IO.Path.ChangeExtension(Guid.NewGuid().ToString(), AppSettings.SiqExtension);
            var templatePath = System.IO.Path.Combine(templateFolder, templateFileName);

            await _saveLock.WithLockAsync(async () =>
            {
                // The snapshot describes changes of the current file, so the file must not be replaced until the template is written
                var snapshot = CreateSnapshot();

                await Task.Run(() => Lock.WithLockAsync(async () =>
                {
                    var tempPath = await WriteTempPackageAsync(templatePath, snapshot);
                    ReplaceFile(tempPath, templatePath);
                }).AsTask());
            });

            _packageTemplatesRepository.AddTemplate(new PackageTemplate
            {
                Name = templateName,
                FileName = templateFileName
            });
        }
        catch (Exception exc)
        {
            _logger.LogError(exc, "Saving error: {error}", exc.Message);
            OnError(exc, Resources.DocumentSavingError);
        }
    }

    #region Export

    /// <summary>
    /// Преобразовать пакет в HTML с помощью XSLT
    /// </summary>
    /// <param name="xslt">Путь к XSLT файлу</param>
    internal void TransformPackage(string xslt)
    {
        try
        {
            var transform = new XslCompiledTransform();
            transform.Load(xslt);

            string? filename = null;

            var filter = new Dictionary<string, string>
            {
                [Resources.HtmlFiles] = "html"
            };

            if (PlatformManager.Instance.ShowSaveUI(Resources.Transform, "html", filter, ref filename))
            {
                using (var ms = new MemoryStream())
                {
                    Lock.WithLock(() => Document.SaveXml(ms));
                    ms.Position = 0;

                    using var xreader = XmlReader.Create(ms);
                    using var fs = File.Open(filename, FileMode.Create, FileAccess.Write, FileShare.Write);
                    using var result = XmlWriter.Create(fs, new XmlWriterSettings { OmitXmlDeclaration = true });

                    transform.Transform(xreader, result);
                }

                Browser.Open(filename);
            }
        }
        catch (Exception exc)
        {
            OnError(exc);
        }
    }

    private void ExportPreview_Executed(object? arg)
    {
        try
        {
            PlatformManager.Instance.CreatePreview(Document);
        }
        catch (Exception exc)
        {
            OnError(exc);
        }
    }

    private void ExportBase_Executed(object? arg) => Dialog = new ExportViewModel(this, ExportFormats.Db);

    private void ExportDinabank_Executed(object? arg) => Dialog = new ExportViewModel(this, ExportFormats.Dinabank);

    private async void ExportToSteam_Executed(object? arg)
    {
        try
        {
            var validationResult = ValidateForSteam();

            if (validationResult != null)
            {
                PlatformManager.Instance.ShowExclamationMessage(validationResult);
                return;
            }

            await Save.ExecuteAsync(null);
            Dialog = new ExportToSteamViewModel(this);
        }
        catch (Exception exc)
        {
            OnError(exc);
        }
    }

    private string? ValidateForSteam()
    {
        if (!Package.HasQualityControl)
        {
            return Resources.ExportToSteamQualityControlDisabled;
        }

        if (Package.Model.Logo.Length == 0)
        {
            return string.Format(Resources.EmptyPreviewWarning);
        }

        var hasQuestions = false;

        foreach (var round in Package.Rounds)
        {
            if (round.Model.Name.Length == 0)
            {
                return $"{Resources.ExportToSteamEmptyRound}";
            }

            foreach (var theme in round.Themes)
            {
                if (theme.Model.Name.Length == 0)
                {
                    return $"{Resources.Round} {round.Model.Name}: {Resources.ExportToSteamEmptyTheme}";
                }

                foreach (var question in theme.Questions)
                {
                    if (question.Model.Price != Question.InvalidPrice)
                    {
                        hasQuestions = true;
                    }

                    var questionText = question.Model.GetText();

                    var emptyNormal = question.Model.Price == Question.InvalidPrice
                        || question.TypeName == QuestionTypes.SecretNoQuestion
                        || question.IsManagedByClient;

                    var emptyQuestion = !emptyNormal
                        && (questionText == "" || questionText == Resources.Question)
                        && !question.Model.HasQuestionMedia();

                    if (emptyQuestion)
                    {
                        return $"{Resources.Round} {round.Model.Name}: {theme.Model.Name}, {question.Model.Price}: {Resources.ExportToSteamEmptyQuestion}";
                    }

                    var noAnswer = !emptyNormal && !question.Model.HasAnswer();

                    if (noAnswer)
                    {
                        return $"{Resources.Round} {round.Model.Name}: {theme.Model.Name}, {question.Model.Price}: {Resources.ExportToSteamNoAnswer}";
                    }
                }
            }
        }

        if (!hasQuestions)
        {
            return Resources.ExportToSteamNoQuestions;
        }

        return null;
    }

    private async void ExportTable_Executed(object? arg)
    {
        string? filename = FileName.Replace(".", "-");

        var filter = new Dictionary<string, string>
        {
            [Resources.XpsFiles] = "xps"
        };

        if (PlatformManager.Instance.ShowSaveUI(Resources.ExportTableHeader, "xps", filter, ref filename))
        {
            IsProgress = true;

            try
            {
                await Task.Run(() => PlatformManager.Instance.ExportTable(Document, filename));
            }
            catch (Exception exc)
            {
                OnError(exc);
            }
            finally
            {
                IsProgress = false;
            }
        }
    }

    private void ExportYaml_Executed(object? arg)
    {
        try
        {
            string? filename = System.IO.Path.ChangeExtension(_filename, "yaml");

            var filter = new Dictionary<string, string>
            {
                [Resources.YamlFiles] = "yaml"
            };

            if (PlatformManager.Instance.ShowSaveUI(null, "yaml", filter, ref filename))
            {
                var baseFolder = System.IO.Path.GetDirectoryName(filename) ?? throw new InvalidOperationException($"Wrong filename {filename} for exporting YAML");

                using (var textWriter = new StreamWriter(filename, false, Encoding.UTF8))
                {
                    YamlSerializer.SerializePackage(textWriter, Document.Package);
                }

                ExportMediaCollection(Images, baseFolder);
                ExportMediaCollection(Audio, baseFolder);
                ExportMediaCollection(Video, baseFolder);
                ExportMediaCollection(Html, baseFolder);
            }
        }
        catch (Exception exc)
        {
            OnError(exc);
        }
    }

    private void ExportMediaCollection(MediaStorageViewModel mediaStorageViewModel, string targetFolder)
    {
        var mediaFolder = System.IO.Path.Combine(targetFolder, mediaStorageViewModel.Name);

        if (mediaStorageViewModel.Files.Count > 0)
        {
            Directory.CreateDirectory(mediaFolder);
        }

        foreach (var item in mediaStorageViewModel.Files)
        {
            try
            {
                mediaStorageViewModel.ExportFile(item.Model.Name, System.IO.Path.Combine(mediaFolder, GetSafeFileName(item.Model.Name)));
            }
            catch (FileNotFoundException exc)
            {
                _logger.LogWarning(exc, "ExportMediaCollection: {error}", exc.Message);
            }
        }
    }

    /// <summary>
    /// Makes a media name from a package safe for using in paths: it can contain folders and even point outside of the target folder.
    /// </summary>
    private static string GetSafeFileName(string name) => MediaStorageViewModel.GetPortableName(name);

    #endregion

    private void Navigate_Executed(object? arg)
    {
        if (_activeNode != null)
        {
            _activeNode.IsSelected = false;
        }

        if (arg == null)
        {
            Package.IsSelected = true;
            ActiveNode = Package;
            ActiveItem = null;
            return;
        }

        var infoOwner = (IItemViewModel)arg;

        for (var parent = infoOwner.Owner; parent != null; parent = parent.Owner) // Expanding to leaf
        {
            parent.IsExpanded = true;
        }

        ActiveItem = null;
        infoOwner.IsSelected = true;
        ActiveNode = infoOwner;
    }

    /// <summary>
    /// Contains everything that is needed for writing the package at the moment when saving has started.
    /// </summary>
    private sealed record DocumentSnapshot(
        SIDocumentSnapshot Document,
        MediaStorageSnapshot Images,
        MediaStorageSnapshot Audio,
        MediaStorageSnapshot Video,
        MediaStorageSnapshot Html,
        int ChangeCount);

    private DocumentSnapshot CreateSnapshot() => new(
        Document.CreateSnapshot(),
        Images.CreateSnapshot(),
        Audio.CreateSnapshot(),
        Video.CreateSnapshot(),
        Html.CreateSnapshot(),
        _changeCount);

    internal ValueTask SaveInternalAsync() => SaveToFileAsync(_path);

    internal ValueTask SaveAsInternalAsync(string path) => SaveToFileAsync(path);

    /// <summary>
    /// Saves the document. The user can continue editing: later changes will stay unsaved.
    /// </summary>
    private ValueTask SaveToFileAsync(string path) =>
        _saveLock.WithLockAsync(async () =>
        {
            IsSaving = true;

            try
            {
                var snapshot = CreateSnapshot();

                await Task.Run(() => Lock.WithLockAsync(() => WritePackageAsync(path, snapshot)).AsTask());

                if (path != _path)
                {
                    Path = path;
                    FileName = System.IO.Path.GetFileNameWithoutExtension(path);
                }

                _fileState = GetFileState(path);
                DeleteKeptVersion();
                AcceptSavedChanges(snapshot);
                _logger.LogInformation("SaveToFileAsync: document has been saved to {path}", path);
            }
            finally
            {
                IsSaving = false;
            }
        });

    /// <summary>
    /// Waits until the package that is being written now is completely saved.
    /// </summary>
    internal ValueTask WaitForSavingAsync() => _saveLock.WithLockAsync(() => { });

    private bool _isSaving;

    /// <summary>
    /// Is the package being written to disk.
    /// </summary>
    public bool IsSaving
    {
        get => _isSaving;
        private set
        {
            if (_isSaving != value)
            {
                _isSaving = value;
                OnPropertyChanged();
            }
        }
    }

    /// <summary>
    /// Writes the package and switches the document to the new file.
    /// </summary>
    private async Task WritePackageAsync(string path, DocumentSnapshot snapshot)
    {
        if (_isFileClosed)
        {
            // The disk disappeared during the previous attempt
            Document.ResetTo(File.OpenRead(_path));
            _isFileClosed = false;
        }

        var initialState = GetFileState(_path);

        // 1. Write to a temporary file next to the target and validate it. The current file is not touched yet
        string tempPath;

        try
        {
            tempPath = await WriteTempPackageAsync(path, snapshot);
        }
        catch (IOException exc) when (_path.Length > 0 && _fileState != null && GetFileState(_path) == _fileState)
        {
            // An opened file can become unreadable, e.g. when a network or an external disk has been connected again
            _logger.LogWarning(exc, "The package will be opened again: {error}", exc.Message);
            Document.ResetTo(File.OpenRead(_path));
            tempPath = await WriteTempPackageAsync(path, snapshot);
        }

        Images.KeepRemovedFiles(snapshot.Images);
        Audio.KeepRemovedFiles(snapshot.Audio);
        Video.KeepRemovedFiles(snapshot.Video);
        Html.KeepRemovedFiles(snapshot.Html);

        var isCurrentFile = File.Exists(path) && PathHelper.IsSameFile(path, _path);

        if (isCurrentFile)
        {
            if (initialState is { } oldState && GetFileState(_path) is { } newState && !IsSameState(newState, oldState))
            {
                // A cloud drive has replaced the file. The user will be asked what to do when the package is saved again
                TryDeleteFile(tempPath);
                throw new IOException(string.Format(Resources.FileChangedOutside, _path));
            }

            // 2. Release the current file and replace it
            Document.UpdateContainer(EmptySIPackageContainer.Instance);
            _isFileClosed = true;

            try
            {
                ReplaceFile(tempPath, path);
            }
            catch (NewVersionKeptException exc)
            {
                // The document continues to work with the kept version, so it can be saved to another place
                Document.ResetTo(File.OpenRead(exc.NewVersionPath));
                _isFileClosed = false;
                DeleteKeptVersion(); // The new one contains everything
                _keptVersionPath = exc.NewVersionPath;
                AcceptSnapshot(snapshot);
                throw;
            }
            catch
            {
                Document.ResetTo(File.OpenRead(path)); // The old version has not been changed
                _isFileClosed = false;
                throw;
            }

            // 3. Open the new version
            AcceptSnapshot(snapshot);
            Document.ResetTo(File.OpenRead(path));
            _isFileClosed = false;
        }
        else
        {
            ReplaceFile(tempPath, path);
            Document.ResetTo(File.OpenRead(path)); // The old container is closed here
            AcceptSnapshot(snapshot);
        }
    }

    /// <summary>
    /// Has the package file been closed for replacing and not opened again because its disk has disappeared.
    /// </summary>
    private bool _isFileClosed;

    /// <summary>
    /// Version of the package that could not be written to its file. The document works with it until it is saved.
    /// </summary>
    private string? _keptVersionPath;

    private void DeleteKeptVersion()
    {
        if (_keptVersionPath != null)
        {
            TryDeleteFile(_keptVersionPath);
            _keptVersionPath = null;
        }
    }

    /// <summary>
    /// Connects media storages with the opened package which has been written from the snapshot.
    /// </summary>
    private void AcceptSnapshot(DocumentSnapshot snapshot)
    {
        Images.AcceptSnapshot(snapshot.Images);
        Audio.AcceptSnapshot(snapshot.Audio);
        Video.AcceptSnapshot(snapshot.Video);
        Html.AcceptSnapshot(snapshot.Html);
    }

    /// <summary>
    /// Is thrown when the target file could be damaged and the only good version is kept in another place.
    /// </summary>
    private sealed class NewVersionKeptException(string newVersionPath, Exception reason)
        : IOException($"{reason.GetDescription()}. {string.Format(Resources.NewVersionKept, newVersionPath)}", reason)
    {
        public string NewVersionPath { get; } = newVersionPath;
    }

    /// <summary>
    /// Writes the captured document to a temporary file and checks that the file can be opened.
    /// </summary>
    private async Task<string> WriteTempPackageAsync(string targetPath, DocumentSnapshot snapshot)
    {
        var (tempPath, stream) = CreateTempFile(targetPath);

        try
        {
            await Document.WriteCopyAsync(
                stream,
                snapshot.Document,
                async copy =>
                {
                    await snapshot.Images.ApplyToAsync(copy.Images);
                    await snapshot.Audio.ApplyToAsync(copy.Audio);
                    await snapshot.Video.ApplyToAsync(copy.Video);
                    await snapshot.Html.ApplyToAsync(copy.Html);
                });

            using (var writtenDocument = SIDocument.Load(File.OpenRead(tempPath)))
            {
                var structure = SIDocumentSnapshot.GetStructure(writtenDocument.Package);

                if (structure != snapshot.Document.Structure)
                {
                    throw new InvalidDataException($"{Resources.DocumentSavingError}: {structure} / {snapshot.Document.Structure}");
                }

                snapshot.Images.Verify(writtenDocument.Images);
                snapshot.Audio.Verify(writtenDocument.Audio);
                snapshot.Video.Verify(writtenDocument.Video);
                snapshot.Html.Verify(writtenDocument.Html);
            }

            // The data must reach the disk before the previous version is replaced: a power failure must not leave a damaged file
            using (var writtenFile = File.Open(tempPath, FileMode.Open, FileAccess.ReadWrite))
            {
                writtenFile.Flush(true);
            }

            return tempPath;
        }
        catch
        {
            TryDeleteFile(tempPath);
            throw;
        }
    }

    private const int MaxTempNameLength = 60;

    private (string path, FileStream stream) CreateTempFile(string targetPath)
    {
        // The leading dot hides the file on macOS and Linux. File attributes are not used:
        // on macOS the "hidden" attribute survived the replacement and the saved package disappeared from Finder
        // The name must not become longer than the system allows
        var name = $".{System.IO.Path.GetFileNameWithoutExtension(targetPath).LeaveFirst(MaxTempNameLength)}.tmp";

        try
        {
            var path = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(targetPath) ?? "", name);

            // The file could be left there if the application has been terminated while saving
            if (File.Exists(path) && DateTime.UtcNow - File.GetLastWriteTimeUtc(path) > TimeSpan.FromDays(1))
            {
                TryDeleteFile(path);
            }

            path = FileHelper.GenerateUniqueFilePath(path);
            return (path, File.Open(path, FileMode.CreateNew, FileAccess.ReadWrite));
        }
        catch (UnauthorizedAccessException exc)
        {
            // The file itself can be writable while its folder is not
            _logger.LogWarning(exc, "Cannot create temporary file near the target: {error}", exc.Message);

            var folder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), AppSettings.ProductName, AppSettings.TempMediaFolderName, Guid.NewGuid().ToString());
            Directory.CreateDirectory(folder);

            var path = System.IO.Path.Combine(folder, name);
            return (path, File.Open(path, FileMode.CreateNew, FileAccess.ReadWrite));
        }
    }

    /// <summary>
    /// Replaces the target file with the temporary one.
    /// </summary>
    private void ReplaceFile(string tempPath, string path)
    {
        try
        {
            if (File.Exists(path))
            {
                FileMetadata.Copy(path, tempPath);
            }

            File.Move(tempPath, path, true); // Atomic on the same volume
            return;
        }
        catch (Exception exc) when ((exc is IOException or UnauthorizedAccessException) && File.Exists(path) && File.Exists(tempPath))
        {
            _logger.LogWarning(exc, "File replacing error. The content will be copied: {error}", exc.Message);
        }
        catch
        {
            TryDeleteFile(tempPath);
            throw;
        }

        // Some network volumes do not allow to replace a file. Copying is not atomic, so the previous version is kept until the end
        var backupFolder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), AppSettings.ProductName, AppSettings.TempMediaFolderName, Guid.NewGuid().ToString());
        Directory.CreateDirectory(backupFolder);
        var backupPath = System.IO.Path.Combine(backupFolder, "backup.siq");

        try
        {
            File.Copy(path, backupPath);
        }
        catch
        {
            TryDeleteFile(tempPath);
            throw;
        }

        try
        {
            File.Copy(tempPath, path, true);
        }
        catch (Exception exc)
        {
            try
            {
                File.Copy(backupPath, path, true);
            }
            catch (Exception restoringError) when (restoringError is IOException or UnauthorizedAccessException)
            {
                // The disk is not available any more and the target can be damaged: the new version is the only good one
                throw new NewVersionKeptException(KeepNewVersion(tempPath, path), exc);
            }

            TryDeleteFile(tempPath);
            TryDeleteFile(backupPath);
            throw;
        }

        TryDeleteFile(tempPath);
        TryDeleteFile(backupPath);
    }

    /// <summary>
    /// Moves a written package to the folder with user data.
    /// </summary>
    /// <returns>New path of the package.</returns>
    private static string KeepNewVersion(string tempPath, string path)
    {
        var folder = System.IO.Path.Combine(AppFolders.UserDataFolder, "Recovered");
        Directory.CreateDirectory(folder);

        var newPath = FileHelper.GenerateUniqueFilePath(System.IO.Path.Combine(folder, System.IO.Path.GetFileName(path)));
        File.Copy(tempPath, newPath);
        return newPath;
    }

    private void AcceptSavedChanges(DocumentSnapshot snapshot)
    {
        Images.UpdatePendingChanges();
        Audio.UpdatePendingChanges();
        Video.UpdatePendingChanges();
        Html.UpdatePendingChanges();

        if (_changeCount == snapshot.ChangeCount)
        {
            Changed = false;
        }

        ClearTempFolder();

        if (_incompleteAutoSave != null)
        {
            DeleteAutoSave(_incompleteAutoSave.FullName);
            _incompleteAutoSave = null;
        }

        CheckFileSize();
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception exc) when (exc is IOException or UnauthorizedAccessException)
        {
            // A temporary file is left: not a reason to report a failure
        }
    }

    public void CheckFileSize() => ErrorMessage = GetFileSizeErrorMessage();

    private string? GetFileSizeErrorMessage()
    {
        if (!AppSettings.Default.CheckFileSize && !Document.Package.HasQualityControl)
        {
            return null;
        }

        var sizeLimit = Document.Package.HasQualityControl ? GameServerFileSizeQualityLimitMB : GameServerFileSizeLimitMB;

        if (!string.IsNullOrEmpty(_path) && new FileInfo(_path).Length > sizeLimit * 1024 * 1024)
        {
            return string.Format(Resources.FileSizeLimitExceed, sizeLimit);
        }

        return null;
    }

    /// <summary>
    /// Identifies the auto-save folder.
    /// </summary>
    private readonly string _autoSaveId = Guid.NewGuid().ToString("N");

    private string AutoSaveFolder => AutoSaveStorage.GetFolder(_autoSaveId);

    /// <summary>
    /// Old auto-save that could be restored only partially, because the package itself was not available.
    /// It is deleted when the restored content is saved.
    /// </summary>
    private DirectoryInfo? _incompleteAutoSave;

    /// <summary>
    /// Deletes the auto-save of this document.
    /// </summary>
    private void ClearTempFolder()
    {
        _autoSavedChangeCount = 0; // Changes made during saving must be auto-saved again
        DeleteAutoSave(AutoSaveFolder);
    }

    private void DeleteAutoSave(string folder)
    {
        if (!Directory.Exists(folder))
        {
            return;
        }

        try
        {
            Directory.Delete(folder, true);
            _logger.LogInformation("Auto-save deleted. Folder path: {path}", folder);
        }
        catch (Exception exc)
        {
            OnError(exc);
        }
    }

    internal Task SaveAs_Executed(object? arg) => SaveAsAsync();

    private async Task SaveAsAsync()
    {
        try
        {
            string? filename = Document.Package.Name;

            var filter = new Dictionary<string, string>
            {
                [Resources.SIQuestions] = SIExtension
            };

            if (PlatformManager.Instance.ShowSaveUI(null, SIExtension, filter, ref filename))
            {
                if (IsOpenedInOtherTab?.Invoke(filename) == true)
                {
                    // Two tabs with the same file would silently overwrite each other
                    PlatformManager.Instance.ShowExclamationMessage(string.Format(Resources.FileOpenedInOtherTab, filename));
                    return;
                }

                await SaveAsInternalAsync(filename);
                AppSettings.Default.History.Add(filename);
            }
        }
        catch (Exception exc)
        {
            _logger.LogError(exc, "SavingAs error: {error}", exc.Message);
            OnError(exc);
        }
    }

    internal void Search(string query, CancellationToken token)
    {
        SearchResults = new SearchResults(query);
        var package = Package;

        if (package.Model.ContainsInfoOwner(query))
        {
            lock (_searchSync)
            {
                if (token.IsCancellationRequested)
                {
                    return;
                }

                SearchResults.Results.Add(package);
            }
        }

        foreach (var round in package.Rounds)
        {
            if (round.Model.ContainsInfoOwner(query))
            {
                lock (_searchSync)
                {
                    if (token.IsCancellationRequested)
                    {
                        return;
                    }

                    SearchResults.Results.Add(round);
                }
            }

            foreach (var theme in round.Themes)
            {
                if (theme.Model.ContainsInfoOwner(query))
                {
                    lock (_searchSync)
                    {
                        if (token.IsCancellationRequested)
                        {
                            return;
                        }

                        SearchResults.Results.Add(theme);
                    }
                }

                foreach (var quest in theme.Questions)
                {
                    if (quest.Model.Contains(query))
                    {
                        lock (_searchSync)
                        {
                            if (token.IsCancellationRequested)
                            {
                                return;
                            }

                            SearchResults.Results.Add(quest);
                        }
                    }
                }
            }
        }
    }

    protected override async Task Close_Executed(object? arg)
    {
        try
        {
            // Only after that it is known if there are unsaved changes
            await WaitForSavingAsync();

            if (NeedSave())
            {
                var message = string.Format(Resources.DoYouWantToSave, FileName);

                var result = arg == null ?
                    PlatformManager.Instance.ConfirmWithCancel(message)
                    : PlatformManager.Instance.Confirm(message);

                if (!result.HasValue)
                {
                    return;
                }

                if (result.Value)
                {
                    try
                    {
                        _logger.LogInformation("Save on exit started: {path}", _path);

                        await Save_Executed(null);

                        if (NeedSave())
                        {
                            _logger.LogInformation("Save on exit aborted: {path}", _path);
                            return;
                        }

                        _logger.LogInformation("Save on exit completed: {path}", _path);
                    }
                    catch (Exception exc)
                    {
                        OnError(exc);
                        return;
                    }
                }
            }

            await WaitForSavingAsync(); // An auto-save started while the question was shown must not appear again after closing
            OnClosed();
        }
        catch (Exception exc)
        {
            OnError(exc);
        }
    }

    private void Wikify_Executed(object? arg)
    {
        try
        {
            // It takes a fraction of a second. In background it mixed with changes made by the user at the same time
            using var change = OperationsManager.BeginComplexChange();

            WikifyPackage();
            change.Commit();
        }
        catch (Exception exc)
        {
            OnError(exc);
        }
    }

    private void WikifyPackage()
    {
        WikifyInfoOwner(Package);

        foreach (var round in Package.Rounds)
        {
            WikifyInfoOwner(round);

            foreach (var theme in round.Themes)
            {
                WikifyInfoOwner(theme);

                theme.Model.Name = theme.Model.Name.Wikify();

                foreach (var quest in theme.Questions)
                {
                    foreach (var item in quest.Model.GetContent())
                    {
                        if (item.Type == ContentTypes.Text)
                        {
                            item.Value = item.Value.Wikify();
                        }
                    }

                    for (int i = 0; i < quest.Right.Count; i++)
                    {
                        var value = quest.Right[i];
                        var newValue = value.Wikify();

                        if (newValue != value)
                        {
                            var index = i;
                            // ObservableCollection should be modified in the UI thread
                            UI.Execute(() => { quest.Right[index] = newValue; }, exc => OnError(exc));
                        }
                    }

                    for (int i = 0; i < quest.Wrong.Count; i++)
                    {
                        var value = quest.Wrong[i];
                        var newValue = value.Wikify();

                        if (newValue != value)
                        {
                            var index = i;
                            // ObservableCollection should be modified in the UI thread
                            UI.Execute(() => { quest.Wrong[index] = newValue; }, exc => OnError(exc));
                        }
                    }

                    WikifyInfoOwner(quest);
                }
            }
        }
    }

    private void WikifyInfoOwner(IItemViewModel owner)
    {
        var info = owner.Info;

        for (int i = 0; i < info.Authors.Count; i++)
        {
            var value = info.Authors[i];
            var newValue = value.Wikify().GrowFirstLetter();

            if (newValue != value)
            {
                var index = i;
                UI.Execute(() => { info.Authors[index] = newValue; }, exc => OnError(exc));
            }
        }

        for (int i = 0; i < info.Sources.Count; i++)
        {
            var value = info.Sources[i];
            var newValue = value.Wikify().GrowFirstLetter();

            if (newValue != value)
            {
                var index = i;
                UI.Execute(() => { info.Sources[index] = newValue; }, exc => OnError(exc));
            }
        }

        info.Comments.Text = info.Comments.Text.Wikify().ClearPoints();
    }

    #region Convert

    private void ConvertToCompTvSI_Executed(object? arg)
    {
        try
        {
            var allthemes = new List<ThemeViewModel>();
            using var change = OperationsManager.BeginComplexChange();

            foreach (var round in Package.Rounds)
            {
                foreach (var theme in round.Themes)
                {
                    allthemes.Add(theme);
                }
            }

            _isLinksClearingBlocked = true;

            allthemes.ForEach(theme => theme.Model.Name = theme.Model.Name.ToUpper().ClearPoints());

            foreach (var round in Package.Rounds)
            {
                round.Themes.ClearOneByOne();
            }

            Package.Rounds.ClearOneByOne();

            int ind = 0;

            for (var i = 0; i < 3; i++)
            {
                var round = new Round { Name = string.Format(Resources.RoundNameTemplate, Package.Rounds.Count + 1), Type = RoundTypes.Standart };
                var roundViewModel = new RoundViewModel(round) { IsExpanded = true };
                Package.Rounds.Add(roundViewModel);

                for (int j = 0; j < 6; j++)
                {
                    ThemeViewModel themeViewModel;

                    if (allthemes.Count == ind)
                    {
                        themeViewModel = new ThemeViewModel(new Theme());
                    }
                    else
                    {
                        themeViewModel = allthemes[ind++];
                    }

                    roundViewModel.Themes.Add(themeViewModel);

                    for (var k = 0; k < 5; k++)
                    {
                        QuestionViewModel questionViewModel;

                        if (themeViewModel.Questions.Count <= k)
                        {
                            var question = PackageItemsHelper.CreateQuestion(100 * (i + 1) * (k + 1));

                            questionViewModel = new QuestionViewModel(question);
                            themeViewModel.Questions.Add(questionViewModel);
                        }
                        else
                        {
                            questionViewModel = themeViewModel.Questions[k];
                            questionViewModel.Model.Price = (100 * (i + 1) * (k + 1));
                        }

                        if (questionViewModel.Right.Count > 0)
                        {
                            questionViewModel.Right[0] = questionViewModel.Right[0].ClearPoints().GrowFirstLetter();
                        }
                    }
                }
            }

            var finalViewModel = new RoundViewModel(new Round { Type = RoundTypes.Final, Name = Resources.Final }) { IsExpanded = true };
            Package.Rounds.Add(finalViewModel);

            for (var j = 0; j < 7; j++)
            {
                ThemeViewModel themeViewModel;

                if (allthemes.Count == ind)
                {
                    themeViewModel = new ThemeViewModel(new Theme());
                }
                else
                {
                    themeViewModel = allthemes[ind++];
                }

                finalViewModel.Themes.Add(themeViewModel);

                QuestionViewModel questionViewModel;

                if (themeViewModel.Questions.Count == 0)
                {
                    var question = PackageItemsHelper.CreateQuestion(0);

                    questionViewModel = new QuestionViewModel(question);
                    themeViewModel.Questions.Add(questionViewModel);
                }
                else
                {
                    questionViewModel = themeViewModel.Questions[0];
                    questionViewModel.Model.Price = 0;
                }

                if (questionViewModel.Right.Count > 0)
                {
                    questionViewModel.Right[0] = questionViewModel.Right[0].ClearPoints().GrowFirstLetter();
                }
            }

            if (ind < allthemes.Count)
            {
                var otherViewModel = new RoundViewModel(new Round { Type = RoundTypes.Standart, Name = Resources.Rest });
                Package.Rounds.Add(otherViewModel);

                while (ind < allthemes.Count)
                {
                    otherViewModel.Themes.Add(allthemes[ind++]);
                }
            }

            change.Commit();
        }
        catch (Exception ex)
        {
            OnError(ex, Resources.ConversionError);
        }
        finally
        {
            _isLinksClearingBlocked = false;
        }
    }

    private void ConvertToCompTvSISimple_Executed(object? arg)
    {
        using var change = OperationsManager.BeginComplexChange();

        WikifyInfoOwner(Package);

        foreach (var round in Package.Rounds)
        {
            WikifyInfoOwner(round);

            foreach (var theme in round.Themes)
            {
                var name = theme.Model.Name;

                if (name != null)
                {
                    theme.Model.Name = name.Wikify().ClearPoints();
                }

                // Возможно, стоит заменить авторов вопроса единым автором у темы
                var singleAuthor = theme.Questions.Count > 0 && theme.Questions[0].Info.Authors.Count == 1 ? theme.Questions[0].Info.Authors[0] : null;

                if (singleAuthor != null)
                {
                    var allAuthorsTheSame = true;

                    for (int i = 1; i < theme.Questions.Count; i++)
                    {
                        var authors = theme.Questions[i].Info.Authors;

                        if (authors.Count != 1 || authors[0] != singleAuthor)
                        {
                            allAuthorsTheSame = false;
                            break;
                        }
                    }

                    if (allAuthorsTheSame)
                    {
                        for (int i = 0; i < theme.Questions.Count; i++)
                        {
                            theme.Questions[i].Info.Authors.RemoveAt(0);
                        }

                        theme.Info.Authors.Add(singleAuthor);
                    }
                }

                WikifyInfoOwner(theme);

                foreach (var quest in theme.Questions)
                {
                    WikifyInfoOwner(quest);

                    for (int i = 0; i < quest.Right.Count; i++)
                    {
                        var right = quest.Right[i].Wikify().ClearPoints().GrowFirstLetter();
                        var index = right.IndexOf('/');

                        if (index > 0 && index < right.Length - 1)
                        {
                            // Расщепим ответ на два
                            quest.Right[i] = right[..index].TrimEnd();
                            quest.Right.Add(right[(index + 1)..].TrimStart());
                        }
                        else
                        {
                            quest.Right[i] = right;
                        }
                    }

                    for (int i = 0; i < quest.Wrong.Count; i++)
                    {
                        quest.Wrong[i] = quest.Wrong[i].Wikify().ClearPoints().GrowFirstLetter();
                    }

                    if (quest.Parameters != null)
                    {
                        foreach (var parameter in quest.Parameters)
                        {
                            if (parameter.Value.ContentValue != null)
                            {
                                foreach (var contentItem in parameter.Value.ContentValue)
                                {
                                    if (contentItem.Type == ContentTypes.Text)
                                    {
                                        contentItem.Model.Value = contentItem.Model.Value.Wikify().ClearPoints().GrowFirstLetter();
                                    }
                                }
                            }
                        }
                    }
                }
            }
        }

        change.Commit();
    }

    private void ConvertToSportSI_Executed(object? arg)
    {
        try
        {
            using var change = OperationsManager.BeginComplexChange();

            foreach (var round in Document.Package.Rounds)
            {
                foreach (var theme in round.Themes)
                {
                    for (int i = 0; i < theme.Questions.Count; i++)
                    {
                        if (theme.Questions[i].Price != Question.InvalidPrice)
                        {
                            theme.Questions[i].Price = 10 * (i + 1);
                        }
                    }
                }
            }

            change.Commit();
        }
        catch (Exception exc)
        {
            OnError(exc);
        }
    }

    private void ConvertToMillionaire_Executed(object? arg)
    {
        try
        {
            using var change = OperationsManager.BeginComplexChange();
            var allq = new List<QuestionViewModel>();
            _isLinksClearingBlocked = true;

            foreach (var round in Package.Rounds)
            {
                foreach (var theme in round.Themes)
                {
                    allq.AddRange(theme.Questions);

                    theme.Questions.ClearOneByOne();
                }

                round.Themes.ClearOneByOne();
            }

            Package.Rounds.ClearOneByOne();

            var ind = 0;

            var gamesCount = (int)Math.Floor((double)allq.Count / 15);

            var roundViewModel = new RoundViewModel(new Round { Type = RoundTypes.Standart, Name = Resources.ThemesCollection })
            {
                IsExpanded = true
            };

            Package.Rounds.Add(roundViewModel);

            for (int i = 0; i < gamesCount; i++)
            {
                var themeViewModel = new ThemeViewModel(new Theme { Name = string.Format(Resources.GameNumber, i + 1) });
                roundViewModel.Themes.Add(themeViewModel);

                for (int j = 0; j < 15; j++)
                {
                    int price;
                    if (j == 0) price = 500;
                    else if (j == 1) price = 1000;
                    else if (j == 2) price = 2000;
                    else if (j == 3) price = 3000;
                    else if (j == 4) price = 5000;
                    else if (j == 5) price = 10000;
                    else if (j == 6) price = 15000;
                    else if (j == 7) price = 25000;
                    else if (j == 8) price = 50000;
                    else if (j == 9) price = 100000;
                    else if (j == 10) price = 200000;
                    else if (j == 11) price = 400000;
                    else if (j == 12) price = 800000;
                    else if (j == 13) price = 1500000;
                    else price = 3000000;

                    themeViewModel.Questions.Add(allq[ind + j]);
                    allq[ind + j].Model.Price = price;
                }

                ind += 15;
            }

            if (ind < allq.Count)
            {
                var themeViewModel = new ThemeViewModel(new Theme { Name = Resources.Left });
                roundViewModel.Themes.Add(themeViewModel);

                while (ind < allq.Count)
                {
                    themeViewModel.Questions.Add(allq[ind++]);
                }
            }

            change.Commit();
        }
        catch (Exception exc)
        {
            OnError(exc);
        }
        finally
        {
            _isLinksClearingBlocked = false;
        }
    }

    #endregion

    private void SelectThemes_Executed(object? arg)
    {
        var selectThemesViewModel = new SelectThemesViewModel(this, _documentViewModelFactory);

        selectThemesViewModel.NewItem += OnNewItem;
        Dialog = selectThemesViewModel;
    }

    private void PlayQuestion_Executed(object? arg)
    {
        if (arg is not QuestionViewModel questionViewModel)
        {
            return;
        }

        Dialog = new QuestionPlayViewModel(questionViewModel, this);
    }

    internal bool CheckPackageQuality()
    {
        var errors = new List<string>();

        foreach (var round in Package.Rounds)
        {
            foreach (var theme in round.Themes)
            {
                foreach (var question in theme.Questions)
                {
                    foreach (var contentItem in GetContent(question.Model))
                    {
                        if (contentItem.Type != ContentTypes.Text)
                        {
                            if (!contentItem.IsRef)
                            {
                                errors.Add($"{round.Model.Name}:{theme.Model.Name}:{question.Model.Price}:{contentItem.Value}: {Resources.ExternalLinksAreForbidden}");
                            }
                            else
                            {
                                var collectionName = CollectionNames.TryGetCollectionName(contentItem.Type);

                                if (collectionName != null)
                                {
                                    var media = Wrap(contentItem);
                                    var maxFileSize = Quality.FileSizeMb[collectionName];

                                    if (media.StreamLength > maxFileSize * 1024 * 1024)
                                    {
                                        var errorMessage = string.Format(Resources.InvalidFileSize, contentItem.Value, maxFileSize).LeaveFirst(2000);
                                        errors.Add($"{round.Model.Name}:{theme.Model.Name}:{question.Model.Price}: {errorMessage}");
                                    }

                                    var extensions = Quality.FileExtensions[collectionName];
                                    var extension = System.IO.Path.GetExtension(contentItem.Value)?.ToLowerInvariant();

                                    if (!extensions.Contains(extension))
                                    {
                                        var errorMessage = string.Format(
                                            Resources.InvalidFileExtension,
                                            contentItem.Value,
                                            extension,
                                            string.Join(", ", extensions));

                                        errors.Add($"{round.Model.Name}:{theme.Model.Name}:{question.Model.Price}: {errorMessage}");
                                    }
                                }
                            }
                        }
                    }
                }
            }
        }

        if (errors.Count > 0)
        {
            PlatformManager.Instance.ShowExclamationMessage(
                Resources.CannotEnableQuality + Environment.NewLine + Environment.NewLine + string.Join(Environment.NewLine + Environment.NewLine, errors));

            IsSideOpened = true;
            SideIndex = 6;
            return false;
        }

        return true;
    }

    private void ExpandAll_Executed(object? arg)
    {
        var expand = Convert.ToBoolean(arg);

        Package.IsExpanded = expand;

        foreach (var round in Package.Rounds)
        {
            round.IsExpanded = expand;

            foreach (var theme in round.Themes)
            {
                theme.IsExpanded = expand;
            }
        }
    }

    private void CollapseAllMedia_Executed(object? arg) => ToggleMedia(false);

    private void ToggleMedia(bool expand)
    {
        foreach (var round in Package.Rounds)
        {
            foreach (var theme in round.Themes)
            {
                foreach (var quest in theme.Questions)
                {
                    if (quest.Parameters != null)
                    {
                        foreach (var parameter in quest.Parameters)
                        {
                            if (parameter.Key != QuestionParameterNames.Question && parameter.Key != QuestionParameterNames.Answer
                                || parameter.Value.ContentValue == null)
                            {
                                continue;
                            }

                            foreach (var item in parameter.Value.ContentValue)
                            {
                                item.IsExpanded = expand;
                            }
                        }
                    }
                }
            }
        }
    }

    private void ExpandAllMedia_Executed(object? arg) => ToggleMedia(true);

    private async void DownloadAllExternalMedia_Executed(object? arg)
    {
        if (IsDownloading)
        {
            return;
        }

        IsDownloading = true;
        var folder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), AppSettings.ProductName, AppSettings.MediaFolderName, Guid.NewGuid().ToString("N"));
        var files = new List<(QuestionViewModel question, ContentItem content, string link, string path)>();
        var errors = new List<string>();

        try
        {
            var externalContent = Package.Rounds
                .SelectMany(round => round.Themes)
                .SelectMany(theme => theme.Questions)
                .SelectMany(question => question.Model.GetContent()
                    .Where(content => !content.IsRef && TryGetCollectionByMediaType(content.Type) != null)
                    .Select(content => (question, content)))
                .ToArray();

            foreach (var (question, content) in externalContent)
            {
                if (_isDisposed)
                {
                    return; // Nobody waits for the files of a closed document
                }

                var link = content.Value;

                try
                {
                    // Files with the same name can come from different sites
                    files.Add((question, content, link, await DownloadFileAsync(link, content.Type, System.IO.Path.Combine(folder, files.Count.ToString()))));
                }
                catch (Exception exc)
                {
                    errors.Add($"{question.OwnerTheme?.OwnerRound?.Model.Name}:{question.OwnerTheme?.Model.Name}:{question.Model.Price}: {link}: {exc.GetDescription()}");
                }
            }

            if (_isDisposed)
            {
                return;
            }

            var downloadCounter = 0;

            // The document is changed when everything has been downloaded: the user can edit it meanwhile
            using (var change = OperationsManager.BeginComplexChange())
            {
                foreach (var (question, content, link, path) in files)
                {
                    if (question.OwnerTheme?.OwnerRound?.OwnerPackage == null || content.IsRef || content.Value != link)
                    {
                        continue;
                    }

                    content.Value = GetCollectionByMediaType(content.Type).AddFile(path).Name;
                    content.IsRef = true;

                    question.Info.Sources.Add(link);
                    downloadCounter++;
                }

                change.Commit();
            }

            IsDownloading = false; // Messages stop the execution
            var message = string.Format(Resources.FilesDownloaded, downloadCounter);

            if (errors.Count > 0)
            {
                PlatformManager.Instance.ShowExclamationMessage(string.Join(Environment.NewLine + Environment.NewLine, errors.Prepend(message)));
            }
            else
            {
                PlatformManager.Instance.Inform(message);
            }
        }
        catch (Exception exc)
        {
            OnError(exc);
        }
        finally
        {
            IsDownloading = false;
        }
    }

    /// <summary>
    /// A file is not downloaded when its server is silent for a longer time. Changed in tests.
    /// </summary>
    internal static TimeSpan DownloadTimeout { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Downloads a media file.
    /// </summary>
    /// <returns>Path to the downloaded file.</returns>
    private static async Task<string> DownloadFileAsync(string link, string contentType, string folder)
    {
        if (!Uri.TryCreate(link, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
        {
            throw new InvalidDataException(Resources.ErrorWrongLink);
        }

        using var cancellation = new CancellationTokenSource(DownloadTimeout);
        using var response = await HttpClient.GetAsync(link, HttpCompletionOption.ResponseHeadersRead, cancellation.Token);
        response.EnsureSuccessStatusCode();

        var mediaType = response.Content.Headers.ContentType?.MediaType ?? "";

        if (mediaType == "text/html" && contentType != ContentTypes.Html)
        {
            throw new InvalidDataException(Resources.ErrorWebPage);
        }

        // The name must not contain query parameters, and its extension is important: the game detects media format by it
        var name = GetSafeFileName(Uri.UnescapeDataString(System.IO.Path.GetFileName(uri.AbsolutePath)));
        var extension = System.IO.Path.GetExtension(name).ToLowerInvariant();

        if (!Quality.FileExtensions.Values.Any(extensions => extensions.Contains(extension)))
        {
            name = $"{System.IO.Path.GetFileNameWithoutExtension(name)}{GetExtension(mediaType, contentType)}";
        }

        Directory.CreateDirectory(folder);
        var path = System.IO.Path.Combine(folder, name);

        using var stream = await response.Content.ReadAsStreamAsync(cancellation.Token);
        using var file = File.Create(path);
        var buffer = new byte[81920];

        // The timeout of the client ends with the headers, so a server which stops sending the file would never be left
        for (int count; (count = await stream.ReadAsync(buffer, cancellation.Token)) > 0;)
        {
            await file.WriteAsync(buffer.AsMemory(0, count));
            cancellation.CancelAfter(DownloadTimeout);
        }

        return path;
    }

    private static string GetExtension(string mediaType, string contentType) => mediaType switch
    {
        "image/png" => ".png",
        "image/gif" => ".gif",
        "image/webp" => ".webp",
        "image/avif" => ".avif",
        "audio/ogg" => ".ogg",
        "audio/wav" or "audio/x-wav" => ".wav",
        "video/webm" => ".webm",
        _ => contentType switch
        {
            ContentTypes.Image => ".jpg",
            ContentTypes.Audio => ".mp3",
            ContentTypes.Video => ".mp4",
            _ => ".html"
        }
    };

    private void Delete_Executed(object? arg) => ActiveNode?.Remove?.Execute(null);

    /// <summary>
    /// Loads media files from provided folder.
    /// </summary>
    /// <param name="folder">Folder with media content.</param>
    /// <returns>Names of files which have not been found.</returns>
    internal IReadOnlyCollection<string> LoadMediaFromFolder(string folder)
    {
        var missingFiles = new HashSet<string>();

        if (!string.IsNullOrEmpty(Package.Model.Logo))
        {
            LoadLogo(folder, missingFiles);
        }

        foreach (var round in Package.Rounds)
        {
            foreach (var theme in round.Themes)
            {
                foreach (var question in theme.Questions)
                {
                    foreach (var contentItem in GetContent(question.Model))
                    {
                        if (!contentItem.IsRef || TryGetCollectionByMediaType(contentItem.Type) is not { } collection)
                        {
                            continue;
                        }

                        LoadMediaFile(collection, folder, contentItem.Value, missingFiles);
                    }
                }
            }
        }

        return missingFiles;
    }

    private void LoadLogo(string folder, HashSet<string> missingFiles)
    {
        if (Package.Model.LogoItem is { IsRef: true } logo)
        {
            LoadMediaFile(Images, folder, logo.Value, missingFiles);
        }
    }

    private void LoadMediaFile(MediaStorageViewModel mediaStorage, string folder, string name, HashSet<string> missingFiles)
    {
        if (mediaStorage.GetLength(name) > -1)
        {
            return;
        }

        var fileName = GetSafeFileName(name);

#pragma warning disable SYSLIB0013 // Names are encoded in the same way when a package is saved, so files unpacked from it have encoded names
        var encodedName = Uri.EscapeUriString(name);
#pragma warning restore SYSLIB0013

        var file = new[] { fileName, encodedName }
            .SelectMany(item => new[] { System.IO.Path.Combine(folder, item), System.IO.Path.Combine(folder, mediaStorage.Name, item) })
            .FirstOrDefault(File.Exists);

        if (file == null)
        {
            missingFiles.Add(name);
        }
        else if (mediaStorage.AddFile(file, fileName).Name is { } newName && newName != name)
        {
            RenameContentReference(CollectionNames.TryGetContentType(mediaStorage.Name) ?? mediaStorage.Name, name, newName);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (_isDisposed)
        {
            return;
        }

        Lock.WithLock(Document.Dispose); // Saving which is still running must be finished

        // An item added right before closing has not been shown. Editors of other packages would wait until somebody takes it
        ActivatedObject = null;

        // Copied items and the kept auto-save refer to the same files. In this case the files are deleted when the application is closed
        if (!_clipboardService.ContainsData(ClipboardKey) && _incompleteAutoSave == null)
        {
            Images.DeleteLocalCopies();
            Audio.DeleteLocalCopies();
            Video.DeleteLocalCopies();
            Html.DeleteLocalCopies();
        }

        _logger.LogInformation("Document closed: {path}", _path);

        ClearTempFolder();

        _isDisposed = true;

        base.Dispose(disposing);
    }

    internal IMedia Wrap(ContentItem contentItem)
    {
        var link = contentItem.Value;

        if (!contentItem.IsRef) // External link
        {
            return new Media(link);
        }

        var collection = GetCollectionByMediaType(contentItem.Type);
        return collection.Wrap(link);
    }

    /// <summary>
    /// Restores auto-saved content.
    /// </summary>
    /// <param name="folder">Auto-save folder. It is deleted after successful restoring.</param>
    /// <param name="isOriginalMissing">Is the package itself unavailable. Then the auto-save stays until the restored content is saved.</param>
    /// <param name="isOtherVersion">Has the package been changed after the auto-save.</param>
    internal async Task RestoreFromFolderAsync(DirectoryInfo folder, bool isOriginalMissing = false, bool isOtherVersion = false)
    {
        var contentFile = System.IO.Path.Combine(folder.FullName, AutoSaveStorage.ContentFileName);
        var missingFiles = new List<string>();

        using (var change = OperationsManager.BeginComplexChange())
        {
            if (File.Exists(contentFile))
            {
                RestorePackage(LoadPackage(contentFile));
            }

            if (AutoSaveStorage.TryReadChanges(folder) is { } changes)
            {
                Package.RestoreQualityControl(changes.HasQualityControl);

                Images.RestoreChanges(changes.ImagesChanges, missingFiles, isOtherVersion);
                Audio.RestoreChanges(changes.AudioChanges, missingFiles, isOtherVersion);
                Video.RestoreChanges(changes.VideoChanges, missingFiles, isOtherVersion);
                Html.RestoreChanges(changes.HtmlChanges, missingFiles, isOtherVersion);
            }

            change.Commit();
        }

        if (FileName.Length == 0)
        {
            FileName = Package.Model.Name;
        }

        Changed = true;

        // The restored content exists only in memory: the old auto-save is deleted when there is a new one
        await SaveToTempAsync();

        if (isOriginalMissing)
        {
            _incompleteAutoSave = folder; // The user has been already warned about missing files
            return;
        }

        DeleteAutoSave(folder.FullName);

        if (missingFiles.Count > 0)
        {
            PlatformManager.Instance.ShowExclamationMessage($"{Resources.MissingFile}: {string.Join(", ", missingFiles)}");
        }
    }

    private static Package LoadPackage(string contentFile)
    {
        var package = new Package();

        using var fs = File.OpenRead(contentFile);
        using var xmlReader = XmlReader.Create(fs);

        while (xmlReader.Read())
        {
            if (xmlReader.NodeType == XmlNodeType.Element && xmlReader.LocalName == "package")
            {
                package.ReadXml(xmlReader);
                break;
            }
        }

        return package;
    }

    /// <summary>
    /// Replaces the whole document content. Merging of separate properties used before lost everything that was not listed explicitly.
    /// </summary>
    private void RestorePackage(Package package)
    {
        _isLinksClearingBlocked = true;

        try
        {
            Package.Rounds.ClearOneByOne();

            foreach (var round in package.Rounds)
            {
                Package.Rounds.Add(new RoundViewModel(round) { IsExpanded = true });
            }
        }
        finally
        {
            _isLinksClearingBlocked = false;
        }

        Package.Info.Authors.Merge(package.Info.Authors);
        Package.Info.Sources.Merge(package.Info.Sources);
        Package.Info.Comments.Text = package.Info.Comments.Text;
        Package.Info.ShowmanComments.Text = package.Info.ShowmanComments?.Text ?? "";

        Package.Tags.Merge(package.Tags);

        Authors.Collection.ClearOneByOne();

        foreach (var author in package.Global.Authors)
        {
            Authors.Collection.Add(author);
        }

        Sources.Collection.ClearOneByOne();

        foreach (var source in package.Global.Sources)
        {
            Sources.Collection.Add(source);
        }

        var model = Package.Model;

        model.ID = package.ID;
        model.Name = package.Name;
        model.Language = package.Language;
        model.Publisher = package.Publisher;
        model.Date = package.Date;
        model.Difficulty = package.Difficulty;
        model.Restriction = package.Restriction;
        model.ContactUri = package.ContactUri;
        model.Logo = package.Logo;
    }

    /// <summary>
    /// Confirms and removes unused files from document.
    /// </summary>
    internal async Task RemoveUnusedFilesAsync()
    {
        var warnings = new List<WarningViewModel>();
        var errors = new List<string>();
        var recommendedSize = Quality.FileSizeMb;

        var images = FillFiles(Images, recommendedSize[CollectionNames.ImagesStorageName], warnings);
        var audio = FillFiles(Audio, recommendedSize[CollectionNames.AudioStorageName], warnings);
        var video = FillFiles(Video, recommendedSize[CollectionNames.VideoStorageName], warnings);
        var html = FillFiles(Html, recommendedSize[CollectionNames.HtmlStorageName], warnings);

        CheckCommonFiles(images, audio, video, html, errors);

        var (usedImages, usedAudio, usedVideo, usedHtml) = await CollectUsedFilesAsync(images, warnings);

        var unusedImages = images.Except(usedImages);
        var unusedAudio = audio.Except(usedAudio);
        var unusedVideo = video.Except(usedVideo);
        var unusedHtml = html.Except(usedHtml);

        var unusedFiles = new StringBuilder();

        foreach (var file in unusedImages)
        {
            if (unusedFiles.Length > 0)
            {
                unusedFiles.Append(", ");
            }

            unusedFiles.Append($"{Resources.Image}: {file}");
        }

        foreach (var file in unusedAudio)
        {
            if (unusedFiles.Length > 0)
            {
                unusedFiles.Append(", ");
            }

            unusedFiles.Append($"{Resources.Audio}: {file}");
        }

        foreach (var file in unusedVideo)
        {
            if (unusedFiles.Length > 0)
            {
                unusedFiles.Append(", ");
            }

            unusedFiles.Append($"{Resources.Video}: {file}");
        }

        foreach (var file in unusedHtml)
        {
            if (unusedFiles.Length > 0)
            {
                unusedFiles.Append(", ");
            }

            unusedFiles.Append($"{Resources.Html}: {file}");
        }

        if (unusedFiles.Length == 0)
        {
            return;
        }

        if (!PlatformManager.Instance.ConfirmExclamationWithWindow($"{Resources.ConfirmFilesRemoval}: {string.Join(", ", unusedFiles)}?"))
        {
            return;
        }

        using var change = OperationsManager.BeginComplexChange();

        foreach (var item in unusedImages)
        {
            RemoveFileByName(Images, item);
        }

        foreach (var item in unusedAudio)
        {
            RemoveFileByName(Audio, item);
        }

        foreach (var item in unusedVideo)
        {
            RemoveFileByName(Video, item);
        }

        foreach (var item in unusedHtml)
        {
            RemoveFileByName(Html, item);
        }

        change.Commit();
    }

    internal TimeSpan GetDurationByContentType(string contentType)
    {
        if (contentType == ContentTypes.Image && Settings.UseImageDuration)
        {
            return TimeSpan.FromSeconds(Settings.ImageDurationSeconds);
        }

        return TimeSpan.Zero;
    }

    /// <summary>
    /// Updates items after a media file they refer to has been added, removed or replaced.
    /// </summary>
    internal void OnMediaFileChanged(string mediaType, string name)
    {
        if (mediaType == ContentTypes.Image && Package.Model.LogoItem is { IsRef: true } logo && logo.Value == name)
        {
            Package.UpdateLogo();
        }

        foreach (var round in Package.Rounds)
        {
            foreach (var theme in round.Themes)
            {
                foreach (var question in theme.Questions)
                {
                    foreach (var contentItem in question.GetContent())
                    {
                        if (contentItem.Model.IsRef && contentItem.Model.Type == mediaType && contentItem.Model.Value == name)
                        {
                            contentItem.ReloadMedia();
                        }
                    }
                }
            }
        }
    }

    internal void RenameContentReference(string mediaType, string oldValue, string newValue)
    {
        if (mediaType == ContentTypes.Image && Package.Model.LogoItem is { IsRef: true } logo && logo.Value == oldValue)
        {
            Package.Model.Logo = $"@{newValue}";
        }

        var scriptItems = new List<ContentItem>();

        foreach (var round in Package.Rounds)
        {
            foreach (var theme in round.Themes)
            {
                foreach (var question in theme.Questions)
                {
                    foreach (var contentItem in question.Model.GetContent().Where(isReference))
                    {
                        contentItem.Value = newValue;
                    }

                    scriptItems.AddRange(question.Model.GetScriptContent().Where(isReference));
                }
            }
        }

        if (scriptItems.Count > 0)
        {
            // Scripts have no editors, so their changes are not tracked
            setScriptValues(newValue);
            OperationsManager.AddChange(new CustomChange(() => setScriptValues(oldValue), () => setScriptValues(newValue)));
        }

        bool isReference(ContentItem item) => item.IsRef && item.Type == mediaType && item.Value == oldValue;

        void setScriptValues(string value) => scriptItems.ForEach(item => item.Value = value);
    }

    /// <summary>
    /// Loads question statistics from the statistics service.
    /// </summary>
    private async Task LoadQuestionStatisticsAsync()
    {
        if (IsLoadingStatistics)
        {
            return;
        }

        IsLoadingStatistics = true;

        try
        {
            var packageStats = await _statisticsClient.GetPackageStats(new PackageStatsRequest(
                Package.Model.Name,
                "",
                Package.Model.Info.Authors.ToArray()));

            if (packageStats == null)
            {
                _logger.LogInformation("No statistics available for this package");
                return;
            }

            // Load package-level statistics
            GamesStartedCount = packageStats.TopLevelStats.StartedGameCount;
            GamesFinishedCount = packageStats.TopLevelStats.CompletedGameCount;
            GamesFinishedPercent = packageStats.TopLevelStats.StartedGameCount > 0
                ? (int)Math.Round((double)packageStats.TopLevelStats.CompletedGameCount / packageStats.TopLevelStats.StartedGameCount * 100)
                : 0;

            if (packageStats.QuestionStats == null)
            {
                _logger.LogInformation("No question statistics available for this package");
                HasQuestionStatistics = true; // Mark as loaded even if no question stats
                return;
            }

            var loadedCount = 0;

            for (var roundIndex = 0; roundIndex < Package.Rounds.Count; roundIndex++)
            {
                var round = Package.Rounds[roundIndex];

                for (var themeIndex = 0; themeIndex < round.Themes.Count; themeIndex++)
                {
                    var theme = round.Themes[themeIndex];

                    for (var questionIndex = 0; questionIndex < theme.Questions.Count; questionIndex++)
                    {
                        var question = theme.Questions[questionIndex];
                        var key = $"{roundIndex}:{themeIndex}:{questionIndex}";
                        
                        if (packageStats.QuestionStats.TryGetValue(key, out var stats))
                        {
                            var totalTries = stats.CorrectCount + stats.WrongCount;

                            question.TriesPercent = stats.ShownCount > 0 ? (int)Math.Round((double)stats.AnsweredCount / stats.ShownCount * 100) : 0;

                            question.RightPercent = totalTries > 0
                                ? (int)Math.Round((double)stats.CorrectCount / totalTries * 100)
                                : 0;

                            loadedCount++;
                        }
                    }
                }
            }

            if (loadedCount > 0)
            {
                HasQuestionStatistics = true;
                _logger.LogInformation("Loaded statistics for {count} questions", loadedCount);
            }
            else
            {
                _logger.LogInformation("No statistics available for this package");
            }
        }
        catch (Exception exc)
        {
            _logger.LogError(exc, "Failed to load question statistics: {message}", exc.Message);
            OnError(exc);
        }
        finally
        {
            IsLoadingStatistics = false;
        }
    }
}
