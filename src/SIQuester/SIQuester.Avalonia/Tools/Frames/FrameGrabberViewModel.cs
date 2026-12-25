using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tools.Bulk;
using SIQuester.Mac.Tools.Frames.Sources;
using SIQuester.Mac.Views.Workspaces;
using SIQuester.ViewModel;
using System.Collections.ObjectModel;
using System.ComponentModel;

namespace SIQuester.Mac.Tools.Frames;

/// <summary>
/// Creates questions from films: takes frames from video files, lets the user look through them and adds them to the package.
/// </summary>
/// <remarks>
/// The object lives longer than the window: films and frames are not lost when the window is closed.
/// </remarks>
internal sealed class FrameGrabberViewModel : ToolViewModel
{
    private readonly FrameContext _context = new();
    private QDocument? _document;
    private bool _isOwnChange;

    public FrameGrabberViewModel()
    {
        Options = new FrameOptionsViewModel(_context);
        Target = new FrameTargetViewModel(_context);
        LastOperation = new LastOperation(_context);
        Queue = new FilmQueueViewModel(Films, _context, () => CurrentFilm);
        Batch = new FilmBatch(Films, Queue, LastOperation, text => Message = text);
        Summary = new FilmSummaryViewModel(Films);

        Target.Changed += ShowPlan;
        Preview.PropertyChanged += Preview_PropertyChanged;
        Films.CollectionChanged += (_, _) => UpdateFilms();
        UpdateFilms();
    }

    /// <summary>
    /// Options of frames and pictures.
    /// </summary>
    public FrameOptionsViewModel Options { get; }

    /// <summary>
    /// Place for questions.
    /// </summary>
    public FrameTargetViewModel Target { get; }

    /// <summary>
    /// Films whose frames are taken in background.
    /// </summary>
    public FilmQueueViewModel Queue { get; }

    /// <summary>
    /// Operations with all films.
    /// </summary>
    public FilmBatch Batch { get; }

    /// <summary>
    /// Number of films in every state.
    /// </summary>
    public FilmSummaryViewModel Summary { get; }

    /// <summary>
    /// Moment of the current film selected by the user.
    /// </summary>
    public FilmPreviewViewModel Preview { get; } = new();

    /// <summary>
    /// Size of the package after adding.
    /// </summary>
    public PackageSizeViewModel PackageSize { get; } = new();

    /// <summary>
    /// Last operation which can be reverted.
    /// </summary>
    public LastOperation LastOperation { get; }

    /// <summary>
    /// Tells what has happened.
    /// </summary>
    public string Message { get; set => Set(ref field, value); } = "";

    #region Window

    /// <summary>
    /// Window title: several packages can be opened.
    /// </summary>
    public string Title
    {
        get
        {
            var name = Loc.T("Кадры из видео", "Frames from video");
            return _document == null ? name : $"{name} — {_document.FileName}";
        }
    }

    /// <summary>
    /// Starts the work after the window has been opened.
    /// </summary>
    /// <param name="engine">Opens videos.</param>
    public void Start(IFrameEngine engine)
    {
        _context.Open(engine);
        ShowCurrentFilm();
        _ = Queue.StartAsync();
    }

    /// <summary>
    /// Stops the work before the window is closed. Films and frames are kept.
    /// </summary>
    public void Stop()
    {
        Queue.Stop();
        Preview.SetFilm(null);
        CurrentFilm?.Storyboard.Stop();
        _context.Close();
        _context.Settings.Save();
        SetDocument(null);
        LastOperation.Forget();
        Message = "";

        // Next time the user starts with films which have not been used yet
        foreach (var film in Films.Where(film => film.IsAdded).ToArray())
        {
            TakeOut(film);
            film.Dispose();
        }
    }

    /// <summary>
    /// Document which gets questions.
    /// </summary>
    public QDocument? Document => _document;

    /// <summary>
    /// Selects the document which gets questions.
    /// </summary>
    /// <param name="document">Document or null if the window is closed.</param>
    /// <param name="node">Question or theme.</param>
    /// <param name="isChosen">The user has selected the place himself. Otherwise, it is only the active element of the main window.</param>
    public void SetDocument(QDocument? document, IItemViewModel? node = null, bool isChosen = true)
    {
        if (_document != document)
        {
            _document?.OperationsManager.Changed -= OnDocumentChanged;
            _document?.PropertyChanged -= Document_PropertyChanged;
            document?.OperationsManager.Changed += OnDocumentChanged;
            document?.PropertyChanged += Document_PropertyChanged;

            _document = document;
            PackageSize.SetDocument(document);
            LastOperation.ForgetDocument();
            OnPropertyChanged(nameof(Title));
        }

        if (document != null)
        {
            Target.SetDocument(document, node, isChosen);
        }
    }

    private void Document_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(QDocument.FileName))
        {
            OnPropertyChanged(nameof(Title));
        }
    }

    private void OnDocumentChanged()
    {
        PackageSize.SetDocument(_document);

        if (!_isOwnChange)
        {
            LastOperation.ForgetDocument(); // Otherwise the button would revert a change made in the main window
            Target.Refresh();
        }
    }

    #endregion

    #region Films

    public ObservableCollection<FilmViewModel> Films { get; } = [];

    public bool HasFilms => Films.Count > 0;

    /// <summary>
    /// The list is useful only when there are several films.
    /// </summary>
    public bool HasSeveralFilms => Films.Count > 1;

    /// <summary>
    /// Show all films. Otherwise, the current film is shown in detail.
    /// </summary>
    public bool IsList
    {
        get;
        set
        {
            if (Set(ref field, value))
            {
                OnPropertyChanged(nameof(IsDetail));
                ShowCurrentFilm();
                UpdateFilms();
            }
        }
    }

    public bool IsDetail => !IsList && HasFilms;

    /// <summary>
    /// Film which is being edited or selected in the list.
    /// </summary>
    public FilmViewModel? CurrentFilm
    {
        get;
        set
        {
            var old = field;

            if (Set(ref field, value))
            {
                old?.PropertyChanged -= CurrentFilm_PropertyChanged;
                value?.PropertyChanged += CurrentFilm_PropertyChanged;
                old?.Storyboard.Stop();
                old?.SelectedFrame = null;
                ShowCurrentFilm();
                UpdateFilms();
            }
        }
    }

    /// <summary>
    /// Position of the current film: "3 из 88".
    /// </summary>
    public string PositionText => CurrentFilm == null ? "" : Loc.T($"{Films.IndexOf(CurrentFilm) + 1} из {Films.Count}", $"{Films.IndexOf(CurrentFilm) + 1} of {Films.Count}");

    /// <summary>
    /// Why the current film cannot be shown.
    /// </summary>
    public string PreviewError { get; private set => Set(ref field, value); } = "";

    /// <summary>
    /// Next film in the folder of the last film.
    /// </summary>
    public string? NextFile
    {
        get;
        private set
        {
            if (Set(ref field, value))
            {
                OnPropertyChanged(nameof(NextFileText));
            }
        }
    }

    public string NextFileText => NextFile == null ? "" : $"{Loc.T("Дальше в папке", "Next in the folder")}: {Path.GetFileName(NextFile)}";

    /// <summary>
    /// Adds films to the list and starts taking frames.
    /// </summary>
    /// <param name="paths">Video files and folders.</param>
    public async Task OpenAsync(IReadOnlyList<string> paths)
    {
        var files = await Task.Run(() => VideoFiles.Find(paths));

        if (files.Count == 0)
        {
            Message = Loc.T("Здесь нет видеофайлов", "There are no video files here");
            return;
        }

        Message = files.Count < VideoFiles.MaxCount
            ? ""
            : Loc.T($"Видеофайлов слишком много, добавлены первые {files.Count}", $"There are too many video files, the first {files.Count} are added");

        _context.Settings = _context.Settings with { Folder = Path.GetDirectoryName(files[0]) };
        var added = files.Select(file => Films.FirstOrDefault(film => film.Path == file) ?? AddFilm(file)).ToArray();

        // One film is opened at once, several films are shown together
        IsList = added.Length > 1 || IsList && Films.Count > 1;
        CurrentFilm = added[0];
        await Queue.StartAsync();
    }

    private FilmViewModel AddFilm(string path)
    {
        var film = new FilmViewModel(path, _context);
        film.FramesChanged += UpdateCommands;
        film.PropertyChanged += Film_PropertyChanged;
        film.ProblemFound += text => Message = text;
        Films.Add(film);
        return film;
    }

    private void Film_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(FilmViewModel.State) or nameof(FilmViewModel.Answers))
        {
            UpdateSummary();
            UpdateCommands();
        }
    }

    /// <summary>
    /// Removes the film from the list. The file stays on the disk.
    /// </summary>
    public void Remove(FilmViewModel film)
    {
        var (index, wasList) = (Films.IndexOf(film), IsList);

        if (index < 0)
        {
            return;
        }

        TakeOut(film);

        if (film.IsWorking)
        {
            film.Dispose(); // The queue must go to the next film
            return;
        }

        Message = $"{Loc.T("Убран из списка", "Removed from the list")}: {film.FileName}";

        LastOperation.Set(
            () =>
            {
                Films.Insert(Math.Min(index, Films.Count), film);
                CurrentFilm = film;
                IsList = wasList;
                Message = "";
                _ = Queue.StartAsync(); // It could wait for its frames
            },
            film.Dispose);
    }

    private void TakeOut(FilmViewModel film)
    {
        if (CurrentFilm == film)
        {
            var index = Films.IndexOf(film);
            CurrentFilm = Films.ElementAtOrDefault(index + 1) ?? Films.ElementAtOrDefault(index - 1);
        }

        Films.Remove(film);
        IsList &= HasSeveralFilms;
    }

    /// <summary>
    /// Goes to the next or the previous film.
    /// </summary>
    public void GoTo(int offset)
    {
        if (CurrentFilm != null && Films.ElementAtOrDefault(Films.IndexOf(CurrentFilm) + offset) is { } film)
        {
            CurrentFilm = film;
        }
        else if (offset > 0 && NextFile != null)
        {
            _ = OpenAsync([NextFile]);
        }
    }

    private void ShowCurrentFilm()
    {
        // The film is opened only if it is seen: the engine has other work. A failed film is opened again only when the user wants it
        Preview.SetFilm(IsList || !_context.IsOpened || CurrentFilm is not { HasError: false } film ? null : film);
        ShowProblem();
        LoadStoryboard();
    }

    private void ShowProblem() => PreviewError = (CurrentFilm, Preview.Problem) switch
    {
        ({ HasError: true } film, _) => film.ErrorText,
        ({ } film, { } problem) => FrameText.Error(problem, film.Path, Options.HasFfmpeg),
        _ => ""
    };

    private void Preview_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(FilmPreviewViewModel.Problem))
        {
            ShowProblem();
        }
    }

    private void CurrentFilm_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(FilmViewModel.State))
        {
            ShowProblem();
            LoadStoryboard();
        }
    }

    /// <summary>
    /// Small pictures are loaded when frames of the question are ready.
    /// </summary>
    private void LoadStoryboard()
    {
        if (!IsList && _context.IsOpened && CurrentFilm is { State: FilmState.Ready or FilmState.Added } film)
        {
            _ = film.Storyboard.LoadAsync();
        }
    }

    private void UpdateFilms()
    {
        OnPropertyChanged(nameof(HasFilms));
        OnPropertyChanged(nameof(HasSeveralFilms));
        OnPropertyChanged(nameof(IsDetail));
        OnPropertyChanged(nameof(PositionText));
        UpdateSummary();
        _ = FindNextFileAsync();
        UpdateCommands();
    }

    private void UpdateSummary()
    {
        Summary.Update();
        Queue.Update();
    }

    /// <summary>
    /// Looks for the next film in the folder. The disk can be slow, so the interface does not wait for it.
    /// </summary>
    private async Task FindNextFileAsync()
    {
        var film = CurrentFilm;
        var known = Films.Select(item => item.Path).ToHashSet();
        var next = film != null && film == Films.LastOrDefault() ? await Task.Run(() => VideoFiles.FindNext(film.Path, known)) : null;

        if (film == CurrentFilm && (next == null || Films.All(item => item.Path != next)))
        {
            NextFile = next;
        }
    }

    /// <summary>
    /// Takes frames of the film again with current options.
    /// </summary>
    public void SelectAgain(FilmViewModel film) => Queue.Repeat([film]);

    /// <summary>
    /// Repeats opening of films which could not be opened: another engine is available now.
    /// </summary>
    public void Retry()
    {
        Queue.Repeat(Films.Where(film => film.HasError));
        ShowCurrentFilm();
    }

    /// <summary>
    /// Sets answers from a list: a line for every film.
    /// </summary>
    public void SetTitles(string text)
    {
        Batch.SetTitles(text);
        Target.Refresh(); // Questions with these answers can be already prepared in the package
    }

    /// <summary>
    /// Sets posters: a single picture belongs to the film, several pictures are distributed by their names.
    /// </summary>
    /// <param name="pictures">Picture files.</param>
    /// <param name="film">Film over which pictures have been dropped.</param>
    public void SetPosters(IReadOnlyList<string> pictures, FilmViewModel? film)
    {
        film ??= IsList ? null : CurrentFilm;

        if (!HasFilms)
        {
            Message = Loc.T("Сначала откройте фильм, потом добавьте к нему постер", "Open a film first, then add a poster to it");
        }
        else if (pictures.Count == 1 && film != null)
        {
            film.Poster = pictures[0];
        }
        else
        {
            Batch.SetPosters(pictures);
        }
    }

    /// <summary>
    /// Creates a file for a picture pasted from the clipboard.
    /// </summary>
    public string CreatePicturePath() => _context.Storage.CreatePath(".png");

    #endregion

    #region Adding

    /// <summary>
    /// Films which will be added by the main button.
    /// </summary>
    private FilmViewModel[] ActualFilms => IsList ? [.. Films.Where(film => film.CanBeAdded)] : CurrentFilm is { CanBeAdded: true } film ? [film] : [];

    public bool CanAdd { get; private set => Set(ref field, value); }

    /// <summary>
    /// Text of the main button.
    /// </summary>
    public string AddText { get; private set => Set(ref field, value); } = "";

    /// <summary>
    /// Files are being prepared.
    /// </summary>
    public bool IsAdding
    {
        get;
        private set
        {
            if (Set(ref field, value))
            {
                UpdateCommands();
            }
        }
    }

    private void UpdateCommands()
    {
        if (!_isOwnChange)
        {
            Target.SetFilms(ActualFilms, IsList);
            ShowPlan();
        }
    }

    private void ShowPlan()
    {
        CanAdd = !IsAdding && Target.PlaceCount > 0;
        AddText = GetAddText();
        PackageSize.Update(ActualFilms);
    }

    private string GetAddText()
    {
        if (IsList)
        {
            return $"{Loc.T("Добавить", "Add")} {CountText.Questions(Target.PlaceCount)}";
        }

        return Target.Selected?.Kind is FrameTargetKind.Question or FrameTargetKind.Titles
            ? Loc.T("Добавить в вопрос", "Add to the question")
            : Loc.T("Добавить вопрос", "Add question");
    }

    /// <summary>
    /// Adds the current film or all films to the package.
    /// </summary>
    public async Task AddAsync()
    {
        var films = ActualFilms;

        if (!CanAdd || films.Length == 0)
        {
            return;
        }

        IsAdding = true;

        try
        {
            await Task.WhenAll(films.Select(film => film.FinishTakingAsync()));
            var contents = films.Select(film => film.CreateContent()).ToArray();
            var format = _context.Settings.Format;
            var prepared = await Task.Run(() => FilmContent.PrepareAsync(contents, format));

            EditCommands.Flush();
            ShowAdded(ChangeDocument(() => Target.Add([.. films.Zip(prepared)])));
        }
        finally
        {
            IsAdding = false;
        }
    }

    /// <summary>
    /// Changes the document so that the change is not taken for a work of the user in the main window.
    /// </summary>
    private T ChangeDocument<T>(Func<T> change)
    {
        _isOwnChange = true;

        try
        {
            return change();
        }
        finally
        {
            _isOwnChange = false;
        }
    }

    private void ShowAdded(IReadOnlyList<(FilmViewModel Film, QuestionViewModel Question)> added)
    {
        if (added.Count == 0)
        {
            return;
        }

        foreach (var (film, question) in added)
        {
            film.SetAdded(FrameTargetViewModel.DescribePlace(question));
        }

        var last = added[^1].Question;
        Added?.Invoke(added[0].Question);
        Target.GoNext(last);

        FilmViewModel[] films = [.. added.Select(item => item.Film)];
        LastOperation.Set(() => UndoAdding(films), isInDocument: true);

        Message = added.Count == 1
            ? $"{Loc.T("Добавлено", "Added")}: {FrameTargetViewModel.DescribePlace(last)}"
            : $"{Loc.T("Добавлено вопросов", "Questions added")}: {added.Count}";

        // The next film which is not ready yet is also suitable: the user will see how its frames appear
        if (!IsList && Films.SkipWhile(film => film != CurrentFilm).Concat(Films).FirstOrDefault(film => !film.IsAdded && !film.HasError) is { } next)
        {
            CurrentFilm = next;
        }
    }

    /// <summary>
    /// Raised when questions have been added: the first of them is shown in the main window.
    /// </summary>
    public event Action<QuestionViewModel>? Added;

    private void UndoAdding(FilmViewModel[] films)
    {
        if (_document?.OperationsManager.Undo is not { } undo || !undo.CanExecute(null))
        {
            return;
        }

        ChangeDocument(() =>
        {
            undo.Execute(null);
            return true;
        });

        foreach (var film in films)
        {
            film.SetNotAdded();
        }

        if (films.Length == 1 && !IsList && Films.Contains(films[0]))
        {
            CurrentFilm = films[0];
        }

        Message = Loc.T("Добавление отменено", "Adding has been reverted");
        Target.Refresh();
    }

    /// <summary>
    /// Reverts the last action: a change of frames of the current film or an operation with other films.
    /// </summary>
    /// <returns>Has something been reverted.</returns>
    public bool Undo()
    {
        if (CurrentFilm is { CanUndo: true, IsWorking: false } film && (!LastOperation.CanUndo || film.LastChange > LastOperation.Number))
        {
            film.Undo();
            return true;
        }

        if (!LastOperation.CanUndo)
        {
            return false;
        }

        LastOperation.Undo();
        return true;
    }

    #endregion

    protected override void Dispose(bool disposing)
    {
        Stop();

        foreach (var film in Films)
        {
            film.Dispose();
        }

        _context.Dispose();
        base.Dispose(disposing);
    }
}
