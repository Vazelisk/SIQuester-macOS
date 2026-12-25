using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services;
using SIQuester.ViewModel;
using SIQuester.ViewModel.Contracts;
using SIQuester.ViewModel.Model;

namespace SIQuester.Mac.Views.Workspaces.Online;

/// <summary>
/// Shows tours of the online question database. Nothing is requested until the page is opened.
/// </summary>
public sealed class TourDatabaseModel : ModelViewBase
{
    public const string ServiceName = "db.chgk.info";

    /// <summary>
    /// Root of tours with questions grouped by themes.
    /// </summary>
    private const string RootKey = "SVOYAK";

    private readonly MainViewModel _main;
    private readonly IDocumentViewModelFactory _documentFactory;
    private readonly CancellationTokenSource _cancellation = new();
    private readonly HashSet<DBNode> _expandingNodes = [];

    private DBNode[] _allTours = [];
    private IReadOnlyList<DBNode> _tours = [];
    private DBNode? _selected;
    private string _filter = "";
    private int _requestCount;
    private string? _errorMessage;

    internal TourDatabaseModel(ImportDBStorageViewModel source, MainViewModel main, IDocumentViewModelFactory documentFactory)
    {
        Source = source;
        _main = main;
        _documentFactory = documentFactory;
        _ = LoadAsync();
    }

    /// <summary>
    /// View model of the original page.
    /// </summary>
    public ImportDBStorageViewModel Source { get; }

    /// <summary>
    /// Tournaments which correspond to the filter.
    /// </summary>
    public IReadOnlyList<DBNode> Tours
    {
        get => _tours;
        private set
        {
            _tours = value;
            OnPropertyChanged();
        }
    }

    public DBNode? Selected
    {
        get => _selected;
        set
        {
            if (_selected != value)
            {
                _selected = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(CanImport));
            }
        }
    }

    /// <summary>
    /// Can the selected node be imported or opened.
    /// </summary>
    public bool CanImport => _selected?.Key != null;

    /// <summary>
    /// Part of a tournament name.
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
                ApplyFilter();
            }
        }
    }

    public bool IsLoading => _requestCount > 0;

    /// <summary>
    /// Has the list of tournaments been loaded.
    /// </summary>
    public bool IsLoaded => _allTours.Length > 0;

    public string? ErrorMessage
    {
        get => _errorMessage;
        private set
        {
            _errorMessage = value;
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// Loads the list of tournaments.
    /// </summary>
    public async Task LoadAsync()
    {
        if (await RequestAsync(RootKey) is { } tours)
        {
            _allTours = tours;
            OnPropertyChanged(nameof(IsLoaded));
            ApplyFilter();
        }
    }

    private void ApplyFilter() => Tours = _filter.Trim() is { Length: > 0 } text
        ? [.. _allTours.Where(tour => tour.Name?.Contains(text, StringComparison.CurrentCultureIgnoreCase) == true)]
        : _allTours;

    /// <summary>
    /// Loads tours of the tournament when it is expanded.
    /// </summary>
    public async Task ExpandAsync(DBNode node)
    {
        if (node.ChildrenLoaded)
        {
            node.IsExpanded = true;
            return;
        }

        if (!_expandingNodes.Add(node))
        {
            return; // Tours of the tournament are already being loaded
        }

        if (await RequestAsync(node.Key) is { } children)
        {
            node.Children = children;
            node.ChildrenLoaded = true;
            node.IsExpanded = children.Length > 0;
        }
        else
        {
            node.IsExpanded = false; // The user can try again
        }

        _expandingNodes.Remove(node);
    }

    private async Task<DBNode[]?> RequestAsync(string key)
    {
        ErrorMessage = null;
        _requestCount++;
        OnPropertyChanged(nameof(IsLoading));

        try
        {
            return await Source.LoadNodesAsync(key, _cancellation.Token);
        }
        catch (OperationCanceledException) when (_cancellation.IsCancellationRequested)
        {
            return null; // The page has been closed
        }
        catch (Exception exc)
        {
            FileLog.Write("Warning", nameof(TourDatabaseModel), exc.ToString());
            ErrorMessage = OnlineError.Describe(exc, ServiceName);
            return null;
        }
        finally
        {
            _requestCount--;
            OnPropertyChanged(nameof(IsLoading));
        }
    }

    /// <summary>
    /// Imports the selected tour as a new package. A tournament is expanded instead.
    /// </summary>
    public async Task ImportAsync()
    {
        if (Selected is not { Key: not null } node)
        {
            return;
        }

        if (!node.ChildrenLoaded)
        {
            await ExpandAsync(node);
        }

        if (!node.ChildrenLoaded || node.Children.Length > 0)
        {
            node.IsExpanded = node.ChildrenLoaded;
            return;
        }

        var loader = new DocumentLoaderViewModel(node.Name);
        _main.DocList.Add(loader);

        try
        {
            await loader.LoadAsync(cancellationToken => CreateDocumentAsync(node, cancellationToken));
        }
        catch (Exception exc)
        {
            FileLog.Write("Warning", nameof(TourDatabaseModel), exc.ToString()); // The message is shown on the loading page
        }
    }

    private async Task<QDocument> CreateDocumentAsync(DBNode node, CancellationToken cancellationToken)
    {
        try
        {
            var document = _documentFactory.CreateViewModelFor(await Source.SelectAsync(node, cancellationToken));
            document.Changed = true;
            return document;
        }
        catch (Exception exc) when (exc is ArgumentException or IndexOutOfRangeException or NullReferenceException or FormatException)
        {
            throw new InvalidDataException(Loc.T("вопросы этого тура записаны в базе в нестандартном виде", "questions of this tour are stored in a non-standard form"), exc);
        }
    }

    protected override void Dispose(bool disposing)
    {
        _cancellation.Cancel();
        _cancellation.Dispose();
        base.Dispose(disposing);
    }
}
