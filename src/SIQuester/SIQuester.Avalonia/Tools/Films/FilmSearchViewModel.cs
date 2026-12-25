using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tools.Bulk;
using SIQuester.Mac.Tools.Frames;
using System.Globalization;

namespace SIQuester.Mac.Tools.Films;

/// <summary>
/// Found film.
/// </summary>
internal sealed class FilmRow(Film film) : IToolRow
{
    public Film Film { get; } = film;

    object? IToolRow.Key => Film;

    public string Title => Film.Title;

    public string Year => Film.Year?.ToString(CultureInfo.InvariantCulture) ?? "";

    /// <summary>
    /// Another title and the description: they help to choose one of films with the same title.
    /// </summary>
    public string Details => string.Join(" · ", new[] { OtherTitle, Film.Description }.Where(text => !string.IsNullOrEmpty(text)));

    private string? OtherTitle => Film.AllTitles.FirstOrDefault(title => FilmTitle.GetKey(title) != FilmTitle.GetKey(Title));

    /// <summary>
    /// Text for VoiceOver.
    /// </summary>
    public override string ToString() => RowText.Join(Title, Year, Details);
}

/// <summary>
/// Answer which the question will have.
/// </summary>
internal sealed class FilmAnswerRow(FilmAnswer answer) : ToolViewModel
{
    public string Text { get; } = answer.Text;

    /// <summary>
    /// The question does not have this answer yet.
    /// </summary>
    public bool IsNew { get; } = answer.IsNew;

    public bool IsChecked { get; set => Set(ref field, value); } = answer.IsUseful;
}

/// <summary>
/// Finds a film by the right answer and offers its other titles.
/// </summary>
internal sealed class FilmSearchViewModel : ToolViewModel
{
    private readonly IFilmDirectory _directory;
    private readonly IReadOnlyList<string> _answers;
    private readonly string _language;
    private CancellationTokenSource? _cancellation;

    /// <summary>
    /// Films with fewer articles are not known enough to be confused with others.
    /// </summary>
    private const int MinKnownPopularity = 30;

    /// <summary>
    /// The author has decided himself whether the year is necessary.
    /// </summary>
    private bool _isYearChosen;

    /// <summary>
    /// Answers which the user has turned on or off.
    /// </summary>
    private readonly Dictionary<string, bool> _choices = [];

    /// <param name="directory">Directory of films.</param>
    /// <param name="answers">Answers of the question.</param>
    /// <param name="language">Language of the package: "ru-RU". Null or an unknown one means the language of the interface.</param>
    /// <param name="query">Text to search for. By default, it is the first answer.</param>
    public FilmSearchViewModel(IFilmDirectory directory, IReadOnlyList<string> answers, string? language, string? query = null)
    {
        _directory = directory;
        _answers = answers;
        _language = GetLanguage(language);
        Query = query ?? FilmAnswers.Split(answers).FirstOrDefault() ?? "";
    }

    /// <summary>
    /// Title typed by the user.
    /// </summary>
    public string Query
    {
        get;
        set
        {
            if (Set(ref field, value ?? ""))
            {
                OnPropertyChanged(nameof(CanSearch));
            }
        }
    } = "";

    public bool CanSearch => !string.IsNullOrWhiteSpace(Query);

    /// <summary>
    /// Title for which films are shown.
    /// </summary>
    public string? FoundQuery { get; private set; }

    public bool IsSearching { get; private set => Set(ref field, value); }

    /// <summary>
    /// Text shown instead of films.
    /// </summary>
    public string? Message { get; private set => Set(ref field, value); }

    public IReadOnlyList<FilmRow> Films { get; private set => Set(ref field, value); } = [];

    public FilmRow? SelectedFilm
    {
        get;
        set
        {
            if (Set(ref field, value))
            {
                OnPropertyChanged(nameof(HasFilm));
                UpdateYear();
                UpdateAnswers();
            }
        }
    }

    public bool HasFilm => SelectedFilm != null;

    /// <summary>
    /// Add the year to the first answer.
    /// </summary>
    public bool HasYear
    {
        get;
        set
        {
            if (Set(ref field, value))
            {
                _isYearChosen = true;
                UpdateAnswers();
            }
        }
    }

    /// <summary>
    /// The year of the film is known.
    /// </summary>
    public bool CanHaveYear => SelectedFilm?.Film.Year != null;

    /// <summary>
    /// Answers which the question will have.
    /// </summary>
    public IReadOnlyList<FilmAnswerRow> Answers { get; private set => Set(ref field, value); } = [];

    public bool CanApply => Answers.Any(answer => answer.IsChecked);

    /// <summary>
    /// Answers accepted by the user.
    /// </summary>
    public IReadOnlyList<string>? Result { get; private set; }

    /// <summary>
    /// Finds films. A new search replaces the previous one.
    /// </summary>
    public async Task SearchAsync()
    {
        Cancel();

        if (!CanSearch)
        {
            return;
        }

        var cancellation = _cancellation = new CancellationTokenSource();
        var query = Query;
        (Films, SelectedFilm, FoundQuery) = ([], null, null);
        (IsSearching, Message) = (true, Loc.T("Ищу в Wikidata…", "Searching in Wikidata…"));

        try
        {
            var (title, year) = FilmAnswers.GetQuery([query]);
            var films = await _directory.FindAsync(title, year, _language, cancellation.Token);

            if (cancellation.IsCancellationRequested)
            {
                return;
            }

            (Films, FoundQuery) = ([.. films.Select(film => new FilmRow(film))], query);
            Message = films.Count > 0 ? null : GetEmptyText(title);
            SelectedFilm = Films.FirstOrDefault();
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            // Another search has been started, the title has been cleared or the window has been closed
            if (_cancellation == cancellation)
            {
                Message = null;
            }
        }
        catch (FilmDirectoryException exc)
        {
            Message = exc.Message;
        }
        finally
        {
            if (_cancellation == cancellation)
            {
                IsSearching = false;
            }
        }
    }

    /// <summary>
    /// Stops the search.
    /// </summary>
    public void Cancel() => _cancellation?.Cancel();

    /// <summary>
    /// Accepts selected answers.
    /// </summary>
    public void Apply() => Result = [.. Answers.Where(answer => answer.IsChecked).Select(answer => answer.Text)];

    private static string GetEmptyText(string title) => Loc.T(
        $"В Wikidata нет фильма «{title}». Проверьте название или введите его на другом языке.",
        $"There is no film “{title}” in Wikidata. Check the title or type it in another language.");

    /// <summary>
    /// The year is necessary when there is another known film with the same title.
    /// </summary>
    private void UpdateYear()
    {
        if (!_isYearChosen && SelectedFilm is { } selected)
        {
            var key = FilmTitle.GetKey(selected.Title);
            HasYear = FilmAnswers.GetQuery(_answers).Year != null
                || Films.Any(row => row != selected && row.Film.Popularity >= MinKnownPopularity && FilmTitle.GetKey(row.Title) == key);
            _isYearChosen = false;
        }

        OnPropertyChanged(nameof(CanHaveYear));
    }

    private void UpdateAnswers()
    {
        if (SelectedFilm == null)
        {
            _choices.Clear();
        }

        Answers = SelectedFilm is { } selected ? [.. FilmAnswers.Create(_answers, selected.Film, HasYear).Select(CreateRow)] : [];
        OnPropertyChanged(nameof(CanApply));

        FilmAnswerRow CreateRow(FilmAnswer answer)
        {
            var row = new FilmAnswerRow(answer);
            row.IsChecked = _choices.GetValueOrDefault(row.Text, row.IsChecked);

            row.PropertyChanged += (_, _) =>
            {
                _choices[row.Text] = row.IsChecked;
                OnPropertyChanged(nameof(CanApply));
            };

            return row;
        }
    }

    /// <summary>
    /// Gets the language in which titles are required.
    /// </summary>
    private static string GetLanguage(string? language) =>
        language is { Length: 2 } or [_, _, '-', ..] ? language[..2].ToLowerInvariant() : Loc.IsRussian ? "ru" : "en";
}
