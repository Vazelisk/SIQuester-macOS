using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tools.Bulk;
using SIQuester.Mac.Tools.Wizards;
using SIQuester.Mac.Tools.Wizards.Views;
using SIQuester.Mac.Views.Workspaces;
using SIQuester.Model;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Tools.Frames;

/// <summary>
/// Defines where films are added.
/// </summary>
internal enum FrameTargetKind
{
    /// <summary>
    /// To the question from which the tool has been opened.
    /// </summary>
    Question,

    /// <summary>
    /// To questions whose answers are titles of films.
    /// </summary>
    Titles,

    /// <summary>
    /// To a theme and to next themes when it is full.
    /// </summary>
    Theme,

    /// <summary>
    /// To new rounds.
    /// </summary>
    NewRounds,

    /// <summary>
    /// To new themes of an existing round.
    /// </summary>
    NewThemes,

    /// <summary>
    /// New rounds replace all existing ones.
    /// </summary>
    Replace,
}

/// <summary>
/// Place offered to the user.
/// </summary>
internal sealed record FrameTargetOption(FrameTargetKind Kind, string Title, IItemViewModel? Item = null)
{
    /// <summary>
    /// Is it the same place. Its title can be changed.
    /// </summary>
    public bool IsSame(FrameTargetOption? other) => other != null && Kind == other.Kind && Item == other.Item;
}

/// <summary>
/// Selects the place for films in the package.
/// </summary>
internal sealed class FrameTargetViewModel : ToolViewModel
{
    private readonly FrameContext _context;
    private IReadOnlyList<FilmViewModel> _films = [];

    /// <summary>
    /// Question offered as a separate place.
    /// </summary>
    private QuestionViewModel? _question;

    /// <summary>
    /// Question or theme with which the user works: by default, one film is added there.
    /// </summary>
    private IItemViewModel? _activeItem;

    private bool _isList;
    private bool _isUpdating;

    /// <summary>
    /// The place has been selected by the user, so it must not be changed automatically.
    /// </summary>
    private bool _isChosen;

    /// <summary>
    /// The chosen theme was already full, so the user wants to add questions to it anyway.
    /// </summary>
    private bool _isLimitIgnored;

    public FrameTargetViewModel(FrameContext context)
    {
        _context = context;
        Structure = new StructureViewModel(AppSettings.Default.QuestionBase);
        Structure.Changed += Update;
    }

    /// <summary>
    /// Raised when the place has been changed.
    /// </summary>
    public event Action? Changed;

    /// <summary>
    /// Document which gets films.
    /// </summary>
    public QDocument? Document { get; private set; }

    /// <summary>
    /// Distribution of questions over new themes and rounds.
    /// </summary>
    public StructureViewModel Structure { get; }

    public IReadOnlyList<FrameTargetOption> Options { get; private set => Set(ref field, value); } = [];

    /// <summary>
    /// Selected place.
    /// </summary>
    public FrameTargetOption? Selected
    {
        get;
        set
        {
            // The drop-down list resets the selection while its items are being changed
            if (value != null && !_isUpdating && Set(ref field, value))
            {
                (_isChosen, _isLimitIgnored) = (true, IsFull(value.Item));
                Update();
            }
        }
    }

    /// <summary>
    /// The selected question already has a content, so it can be kept or replaced.
    /// </summary>
    public bool CanReplace { get; private set => Set(ref field, value); }

    /// <summary>
    /// Remove the old content of the question.
    /// </summary>
    public bool IsReplaced
    {
        get;
        set
        {
            if (Set(ref field, value))
            {
                Update();
            }
        }
    }

    /// <summary>
    /// The number of questions in a theme has an effect.
    /// </summary>
    public bool HasLimit => Selected?.Kind == FrameTargetKind.Theme;

    /// <summary>
    /// Maximum number of questions in a theme. Zero means no limit.
    /// </summary>
    public int QuestionsPerTheme
    {
        get => _context.Settings.QuestionsPerTheme ?? (Document == null ? 0 : FramePlaces.GetUsualQuestionCount(Document.Package));
        set
        {
            if (value != QuestionsPerTheme)
            {
                _context.Settings = _context.Settings with { QuestionsPerTheme = value };
                _isLimitIgnored = _isChosen && IsFull(Selected?.Item);
                OnPropertyChanged();
                Update();
            }
        }
    }

    /// <summary>
    /// New themes are created, so their options are available.
    /// </summary>
    public bool HasStructure => Selected?.Kind is FrameTargetKind.NewRounds or FrameTargetKind.NewThemes or FrameTargetKind.Replace;

    /// <summary>
    /// Tells what will be done.
    /// </summary>
    public string Description { get; private set => Set(ref field, value); } = "";

    /// <summary>
    /// Number of films which have a place.
    /// </summary>
    public int PlaceCount { get; private set => Set(ref field, value); }

    /// <summary>
    /// Selects another document or another place in the same document.
    /// </summary>
    /// <param name="document">Document.</param>
    /// <param name="node">Question or theme.</param>
    /// <param name="isChosen">The user has selected the place himself. Otherwise, it is only the active element of the main window.</param>
    public void SetDocument(QDocument document, IItemViewModel? node, bool isChosen)
    {
        Document = document;
        _question = node as QuestionViewModel;
        _isChosen = isChosen && node is QuestionViewModel or ThemeViewModel;
        IsReplaced = false;

        _activeItem = node switch
        {
            // An ordinary question must not be changed only because it is active
            QuestionViewModel question when !isChosen && !FramePlaces.IsBlank(question) => question.OwnerTheme,
            RoundViewModel round => round.Themes.LastOrDefault(),
            _ => node
        };

        Refresh(_activeItem, IsFull(_activeItem));
        OnPropertyChanged(nameof(QuestionsPerTheme));
    }

    private bool IsFull(IItemViewModel? item) =>
        item is ThemeViewModel theme && QuestionsPerTheme > 0 && theme.Questions.Count >= QuestionsPerTheme && !theme.Questions.Any(FramePlaces.IsBlank);

    /// <summary>
    /// Selects the most suitable place: prepared questions are filled at first, one film is added to the active theme or to the last one, many films need new rounds.
    /// </summary>
    private FrameTargetOption GetDefault(PackageViewModel package, IReadOnlyList<FrameTargetOption> options)
    {
        var titles = options.First(option => option.Kind == FrameTargetKind.Titles);

        if (_films.Count > 0 && GetPlaces(package, titles, _films).Count(place => place != null) * 2 > _films.Count)
        {
            return titles;
        }

        var active = _isList ? null : Find(options, _activeItem);

        if (active?.Kind == FrameTargetKind.Question)
        {
            return active;
        }

        var lastTheme = _isList ? null : package.Rounds.LastOrDefault(round => round.Model.Type != RoundTypes.Final && round.Themes.Count > 0)?.Themes[^1];
        var theme = active?.Item as ThemeViewModel ?? FramePlaces.FindBlankTheme(package) ?? lastTheme;

        return Find(options, theme == null ? null : GetFreeTheme(package, theme)) ?? options.First(option => option.Kind == FrameTargetKind.NewRounds);
    }

    /// <summary>
    /// Gets the closest theme which is not full. If all next themes are full, a new one will be created after the same theme.
    /// </summary>
    private ThemeViewModel GetFreeTheme(PackageViewModel package, ThemeViewModel theme) => FramePlaces.Select(package, theme, QuestionsPerTheme, 1)[0].Theme ?? theme;

    /// <summary>
    /// Finds the place in the question or in the theme.
    /// </summary>
    private static FrameTargetOption? Find(IReadOnlyList<FrameTargetOption> options, IItemViewModel? item) =>
        item == null ? null : options.FirstOrDefault(option => option.Item == item && option.Kind is FrameTargetKind.Question or FrameTargetKind.Theme);

    /// <summary>
    /// Updates places after a change of the package. The choice of the user is kept.
    /// </summary>
    public void Refresh() => Refresh(null, _isLimitIgnored);

    /// <param name="preferred">Question or theme which must be selected if the place has been chosen by the user.</param>
    /// <param name="isLimitIgnored">Add questions to the preferred theme even if it is full.</param>
    private void Refresh(IItemViewModel? preferred, bool isLimitIgnored)
    {
        if (Document?.Package is not { } package)
        {
            return;
        }

        var options = CreateOptions(package);
        var chosen = _isChosen ? Find(options, preferred) ?? options.Find(option => option.IsSame(Selected)) : null;
        var actual = chosen ?? GetDefault(package, options);
        var isChosen = _isChosen;

        // An opened drop-down list must not be disturbed without a reason
        if (!options.SequenceEqual(Options))
        {
            _isUpdating = true;
            Options = options;
            _isUpdating = false;
        }

        Selected = actual;
        (_isChosen, _isLimitIgnored) = (isChosen, chosen != null && isLimitIgnored);

        // The list has lost the selection even if the place is the same
        OnPropertyChanged(nameof(Selected));
        Update();
    }

    private List<FrameTargetOption> CreateOptions(PackageViewModel package)
    {
        var result = new List<FrameTargetOption>();

        if (_question?.OwnerTheme?.OwnerRound?.OwnerPackage == package)
        {
            result.Add(new FrameTargetOption(FrameTargetKind.Question, $"{Loc.T("В этот вопрос", "To this question")}: {DescribePlace(_question)}", _question));
        }

        result.Add(new FrameTargetOption(FrameTargetKind.Titles, Loc.T("В вопросы, где ответ — название фильма", "To questions whose answer is the film title")));

        foreach (var round in package.Rounds)
        {
            result.AddRange(round.Themes.Select(theme => new FrameTargetOption(FrameTargetKind.Theme, Loc.T(
                $"В тему «{GetName(theme)}», {round.Model.Name}",
                $"To theme \"{GetName(theme)}\", {round.Model.Name}"), theme)));
        }

        result.AddRange(package.Rounds.Where(round => round.Model.Type != RoundTypes.Final).Select(round => new FrameTargetOption(
            FrameTargetKind.NewThemes,
            Loc.T($"Новые темы в раунде «{round.Model.Name}»", $"New themes in round \"{round.Model.Name}\""),
            round)));

        result.Add(new FrameTargetOption(FrameTargetKind.NewRounds, Loc.T("Новые раунды", "New rounds")));

        if (package.Rounds.Count > 0)
        {
            result.Add(new FrameTargetOption(FrameTargetKind.Replace, Loc.T("Новые раунды вместо всех старых", "New rounds instead of all old ones")));
        }

        return result;
    }

    /// <summary>
    /// "Тема 5, 300".
    /// </summary>
    public static string DescribePlace(QuestionViewModel question) => question.OwnerTheme is { } theme ? $"{GetName(theme)}, {question.Model.Price}" : $"{question.Model.Price}";

    /// <summary>
    /// Gets the name of the theme or its number: new themes often have no names yet.
    /// </summary>
    private static string GetName(ThemeViewModel theme) => !string.IsNullOrWhiteSpace(theme.Model.Name) || theme.OwnerRound is not { } round
        ? theme.Model.Name
        : $"{Loc.T("тема", "theme")} {round.Themes.IndexOf(theme) + 1}";

    /// <summary>
    /// Sets films which will be added next.
    /// </summary>
    /// <param name="films">Films.</param>
    /// <param name="isList">Are all films added at once. Otherwise, there is only one film.</param>
    public void SetFilms(IReadOnlyList<FilmViewModel> films, bool isList)
    {
        if (_isList == isList && _films.SequenceEqual(films) && Selected is { Kind: not FrameTargetKind.Titles })
        {
            return; // A frame has been taken: it does not affect the place
        }

        (_films, _isList) = (films, isList);

        if (_isChosen)
        {
            Update();
        }
        else
        {
            Refresh();
        }
    }

    #region Plan

    private void Update()
    {
        if (_isUpdating || Document == null || Selected == null)
        {
            return;
        }

        CanReplace = Selected is { Kind: FrameTargetKind.Question, Item: QuestionViewModel question } && !FramePlaces.IsBlank(question);
        OnPropertyChanged(nameof(HasLimit));
        OnPropertyChanged(nameof(HasStructure));

        Structure.HasOneRound = Selected.Kind == FrameTargetKind.NewThemes;
        (Description, PlaceCount) = Describe();
        Changed?.Invoke();
    }

    private (string Description, int PlaceCount) Describe()
    {
        if (HasStructure)
        {
            // Real questions are not necessary to show the structure
            var draft = FrameInstaller.CreateDraft([.. _films.Select(_ => new Question())], GetStructureOptions());
            Structure.Show(draft);

            return (_films.Count == 0
                ? ""
                : $"{CountText.Rounds(draft.Rounds.Count)} · {CountText.Themes(draft.Themes.Count())} · {CountText.Questions(_films.Count)}", _films.Count);
        }

        var places = GetPlaces(Document!.Package, Selected!, _films);
        var found = places.OfType<FramePlace>().ToArray();

        if (Selected!.Kind == FrameTargetKind.Titles)
        {
            return (Loc.T(
                found.Length == 0 ? "Нет вопросов без картинок с такими ответами" : $"Найдено вопросов: {found.Length} из {_films.Count}",
                found.Length == 0 ? "There are no questions without pictures and with such answers" : $"Questions found: {found.Length} of {_films.Count}"), found.Length);
        }

        return (found.Length switch
        {
            0 => "",
            1 => DescribePlace(found[0]),
            _ => DescribePlaces(found)
        }, found.Length);
    }

    private string DescribePlace(FramePlace place) => place switch
    {
        { Question: not null } when Selected!.Kind == FrameTargetKind.Question => !CanReplace
            ? Loc.T("Пустой вопрос будет заполнен", "The blank question will be filled")
            : IsReplaced
                ? Loc.T("Старое содержимое вопроса будет удалено", "The old content of the question will be removed")
                : Loc.T("Кадры добавятся после старого содержимого", "Frames will be added after the old content"),

        { Question: { } question } => Loc.T($"Будет заполнен пустой вопрос: {DescribePlace(question)}", $"The blank question will be filled: {DescribePlace(question)}"),

        { Theme: { OwnerRound: { } round } theme } => Loc.T(
            $"Новый вопрос: {GetName(theme)}, {theme.DetectNextQuestionPrice(round)}",
            $"New question: {GetName(theme)}, {theme.DetectNextQuestionPrice(round)}"),

        _ => Loc.T("Темы заполнены: вопрос попадёт в новую тему", "Themes are full: the question will be in a new theme")
    };

    private static string DescribePlaces(FramePlace[] places)
    {
        var blankCount = places.Count(place => place.Question != null);
        var themeCount = places.Where(place => place.Theme == null).Select(place => place.NewTheme).Distinct().Count();
        var parts = new List<string>();

        if (blankCount > 0)
        {
            parts.Add(Loc.T($"заполнится пустых вопросов: {blankCount}", $"blank questions to fill: {blankCount}"));
        }

        if (blankCount < places.Length)
        {
            parts.Add(Loc.T($"новых вопросов: {places.Length - blankCount}", $"new questions: {places.Length - blankCount}"));
        }

        if (themeCount > 0)
        {
            parts.Add(Loc.T($"новых тем: {themeCount}", $"new themes: {themeCount}"));
        }

        var text = string.Join(", ", parts);
        return char.ToUpperInvariant(text[0]) + text[1..];
    }

    private IReadOnlyList<FramePlace?> GetPlaces(PackageViewModel package, FrameTargetOption option, IReadOnlyList<FilmViewModel> films) => option switch
    {
        // Other films go to the next places of the same theme
        { Item: QuestionViewModel { OwnerTheme: { } theme } question } =>
        [
            .. FramePlaces.Select(package, theme, QuestionsPerTheme, films.Count)
                .Where(place => place.Question != question)
                .Prepend(new FramePlace(theme, question))
                .Take(films.Count)
        ],
        { Item: ThemeViewModel theme } => FramePlaces.Select(package, theme, _isLimitIgnored ? 0 : QuestionsPerTheme, films.Count),
        { Kind: FrameTargetKind.Titles } => FramePlaces.Match(package, [.. films.Select(film => (IReadOnlyList<string>)[.. film.Answers, .. film.FileTitles])]),
        _ => []
    };

    private StructureOptions GetStructureOptions() =>
        FramePlaces.AdjustNumbers(Structure.CreateOptions(), Document!.Package, Selected?.Item as RoundViewModel, GetPlacement());

    private DraftPlacement GetPlacement() => Selected?.Kind switch
    {
        FrameTargetKind.NewThemes => DraftPlacement.ExistingRound,
        FrameTargetKind.Replace => DraftPlacement.Replace,
        _ => DraftPlacement.NewRounds
    };

    #endregion

    /// <summary>
    /// Adds films to the document. It is one undo step.
    /// </summary>
    /// <param name="films">Films and copies of their files.</param>
    /// <returns>Films which have got a place and their questions.</returns>
    public IReadOnlyList<(FilmViewModel Film, QuestionViewModel Question)> Add(IReadOnlyList<(FilmViewModel Film, FilmContent Content)> films)
    {
        var document = Document ?? throw new InvalidOperationException(Loc.T("Пакет закрыт", "The package is closed"));

        if (HasStructure)
        {
            var created = FrameInstaller.AddThemes(document, [.. films.Select(item => item.Content)], GetStructureOptions(), GetPlacement(), Selected?.Item as RoundViewModel);
            return [.. films.Zip(created, (item, question) => (item.Film, question))];
        }

        var placed = films.Zip(GetPlaces(document.Package, Selected!, [.. films.Select(item => item.Film)])).Where(item => item.Second != null).ToArray();
        var questions = FrameInstaller.Add(document, [.. placed.Select(item => (item.First.Content, item.Second!))], CanReplace && IsReplaced);
        return [.. placed.Zip(questions, (item, question) => (item.First.Film, question))];
    }

    /// <summary>
    /// Selects the place for the next film after one film has been added.
    /// </summary>
    /// <param name="question">Question of the added film.</param>
    public void GoNext(QuestionViewModel question)
    {
        if (Selected?.Kind == FrameTargetKind.Titles || Document == null || question.OwnerTheme is not { } theme)
        {
            Refresh();
            return;
        }

        // Next films go to the same theme while it has a place
        _question = null;
        _activeItem = _isLimitIgnored ? theme : GetFreeTheme(Document.Package, theme);
        Refresh(_activeItem, _isLimitIgnored);
    }
}
