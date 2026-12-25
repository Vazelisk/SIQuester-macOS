using SIQuester.Mac.Helpers;
using SIQuester.ViewModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace SIQuester.Mac.Services.Export;

/// <summary>
/// Theme which can be selected for a new package.
/// </summary>
internal sealed class ThemeChoice(ThemeViewModel theme, int number, QuestionStatistics statistics) : INotifyPropertyChanged
{
    private bool _isSelected;

    public event PropertyChangedEventHandler? PropertyChanged;

    public ThemeViewModel Theme { get; } = theme;

    /// <summary>
    /// Theme number in the package starting from 1.
    /// </summary>
    public int Number { get; } = number;

    public string Name => Theme.Model.Name.Length > 0 ? Theme.Model.Name : Loc.T("(без названия)", "(no name)");

    public QuestionStatistics Statistics { get; } = statistics;

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected != value)
            {
                _isSelected = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected)));
            }
        }
    }
}

/// <summary>
/// Round whose themes can be selected for a new package.
/// </summary>
internal sealed class RoundChoice : INotifyPropertyChanged
{
    public RoundChoice(string name, IReadOnlyList<ThemeChoice> themes, QuestionStatistics statistics)
    {
        Name = name;
        Themes = themes;

        Description = $"{themes.Count} {Loc.T(Loc.Plural(themes.Count, "тема", "темы", "тем"), themes.Count == 1 ? "theme" : "themes")} · {statistics}";

        foreach (var theme in themes)
        {
            theme.PropertyChanged += (_, _) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected)));
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Name { get; }

    public string Description { get; }

    public IReadOnlyList<ThemeChoice> Themes { get; }

    /// <summary>
    /// Are all themes selected. Null if only some of them are.
    /// </summary>
    public bool? IsSelected
    {
        get => Themes.All(theme => theme.IsSelected) ? true : Themes.Any(theme => theme.IsSelected) ? null : false;
        set
        {
            foreach (var theme in Themes)
            {
                theme.IsSelected = value == true;
            }
        }
    }
}

/// <summary>
/// Selection of themes for a new package.
/// </summary>
internal sealed class ThemeSelection : INotifyPropertyChanged
{
    private readonly QDocument _document;
    private bool _keepRounds;
    private bool _isChanging;

    public ThemeSelection(QDocument document)
    {
        _document = document;
        var number = 0;

        Rounds =
        [
            .. document.Package.Rounds
                .Where(round => round.Themes.Count > 0)
                .Select(round => new RoundChoice(
                    round.Model.Name,
                    [.. round.Themes.Select(theme => new ThemeChoice(theme, ++number, QuestionStatistics.Create(document, [theme])))],
                    QuestionStatistics.Create(document, round.Themes)))
        ];

        Themes = [.. Rounds.SelectMany(round => round.Themes)];

        foreach (var theme in Themes)
        {
            theme.PropertyChanged += (_, _) => OnSelectionChanged();
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public IReadOnlyList<RoundChoice> Rounds { get; }

    public IReadOnlyList<ThemeChoice> Themes { get; }

    /// <summary>
    /// Number of themes in the package.
    /// </summary>
    public int Total => Themes.Count;

    /// <summary>
    /// Selected themes in the order of the package.
    /// </summary>
    public IReadOnlyList<ThemeViewModel> SelectedThemes => [.. Themes.Where(theme => theme.IsSelected).Select(theme => theme.Theme)];

    public bool HasSelection => Themes.Any(theme => theme.IsSelected);

    /// <summary>
    /// Describes selected themes.
    /// </summary>
    public string Summary
    {
        get
        {
            var themes = SelectedThemes;

            return themes.Count == 0
                ? Loc.T("Темы не выбраны", "No themes are selected")
                : $"{Loc.T("Выбрано", "Selected")}: {themes.Count} {Loc.T(Loc.Plural(themes.Count, "тема", "темы", "тем"), themes.Count == 1 ? "theme" : "themes")} · {QuestionStatistics.Create(_document, themes)}";
        }
    }

    /// <summary>
    /// Copy rounds of selected themes. Otherwise all themes are placed into one round, as in the original editor.
    /// </summary>
    public bool KeepRounds
    {
        get => _keepRounds;
        set
        {
            _keepRounds = value;
            OnPropertyChanged();
        }
    }

    public void SelectAll(bool isSelected) => Select(_ => isSelected);

    /// <summary>
    /// Selects only themes with numbers from the range.
    /// </summary>
    public void SelectRange(int from, int to) => Select(theme => theme.Number >= Math.Min(from, to) && theme.Number <= Math.Max(from, to));

    private void Select(Func<ThemeChoice, bool> predicate)
    {
        _isChanging = true;

        try
        {
            foreach (var theme in Themes)
            {
                theme.IsSelected = predicate(theme);
            }
        }
        finally
        {
            _isChanging = false;
        }

        OnSelectionChanged();
    }

    private void OnSelectionChanged()
    {
        if (!_isChanging)
        {
            OnPropertyChanged(nameof(HasSelection));
            OnPropertyChanged(nameof(Summary));
        }
    }

    private void OnPropertyChanged([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
