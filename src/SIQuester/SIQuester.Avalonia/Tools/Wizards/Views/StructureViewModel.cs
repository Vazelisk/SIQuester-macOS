using SIPackages.Core;
using SIQuester.Mac.Helpers;
using Utils.Commands;

namespace SIQuester.Mac.Tools.Wizards.Views;

/// <summary>
/// Options of rounds, themes and prices.
/// </summary>
/// <remarks>
/// Numbers are selected automatically until the user changes them. The fields always show what will be created.
/// </remarks>
internal sealed class StructureViewModel : WizardOptions
{
    private bool _hasSourceThemes;
    private bool _hasSourceRounds;
    private bool _useSourceThemes = true;
    private bool _useSourceRounds = true;
    private int _ownQuestionsPerTheme;
    private int _ownRoundCount;
    private string _ownThemesPerRound = "";
    private int _actualQuestionsPerTheme = 5;
    private int _actualRoundCount = 1;
    private string _actualThemesPerRound = "";
    private int _finalQuestionCount;
    private string _themeTemplate = StructureOptions.DefaultThemeTemplate;
    private string _roundTemplate = StructureOptions.DefaultRoundTemplate;
    private bool _isShuffled;
    private int _shuffleSeed = 1;
    private int _basePrice;
    private int _priceStep;
    private bool _multiplyByRound = true;
    private string _priceSample = "";
    private bool _hasOneRound;

    /// <param name="basePrice">Price of the first question from application settings.</param>
    public StructureViewModel(int basePrice)
    {
        _basePrice = _priceStep = basePrice;

        ShuffleAgain = new SimpleCommand(_ =>
        {
            ShuffleSeed++;
            IsShuffled = true;
        });

        Reset = new SimpleCommand(_ =>
        {
            (_ownQuestionsPerTheme, _ownRoundCount, _ownThemesPerRound) = (0, 0, "");
            OnPropertyChanged(nameof(HasOwnNumbers));
            OnChanged();
        });
    }

    #region Themes and rounds

    /// <summary>
    /// The source contains names of themes.
    /// </summary>
    public bool HasSourceThemes
    {
        get => _hasSourceThemes;
        private set
        {
            if (Set(ref _hasSourceThemes, value))
            {
                OnPropertyChanged(nameof(AreThemesCreated));
            }
        }
    }

    /// <summary>
    /// The source contains names of rounds.
    /// </summary>
    public bool HasSourceRounds
    {
        get => _hasSourceRounds;
        private set
        {
            if (Set(ref _hasSourceRounds, value))
            {
                OnPropertyChanged(nameof(AreRoundsCreated));
            }
        }
    }

    public bool UseSourceThemes
    {
        get => _useSourceThemes;
        set
        {
            if (SetOption(ref _useSourceThemes, value))
            {
                OnPropertyChanged(nameof(AreThemesCreated));
            }
        }
    }

    public bool UseSourceRounds
    {
        get => _useSourceRounds;
        set
        {
            if (SetOption(ref _useSourceRounds, value))
            {
                OnPropertyChanged(nameof(AreRoundsCreated));
            }
        }
    }

    /// <summary>
    /// Themes are created by the wizard, so their options are available.
    /// </summary>
    public bool AreThemesCreated => !(HasSourceThemes && UseSourceThemes);

    /// <summary>
    /// Rounds are created by the wizard, so their options are available.
    /// </summary>
    public bool AreRoundsCreated => !(HasSourceRounds && UseSourceRounds) && !HasOneRound;

    /// <summary>
    /// Themes are added to an existing round.
    /// </summary>
    public bool HasOneRound
    {
        get => _hasOneRound;
        set
        {
            if (Set(ref _hasOneRound, value))
            {
                OnPropertyChanged(nameof(AreRoundsCreated));
            }
        }
    }

    public int QuestionsPerTheme
    {
        get => _ownQuestionsPerTheme > 0 ? _ownQuestionsPerTheme : _actualQuestionsPerTheme;
        set
        {
            if (value > 0 && value != QuestionsPerTheme)
            {
                _ownQuestionsPerTheme = value;
                OnOwnNumberChanged();
            }
        }
    }

    public int RoundCount
    {
        get => _ownRoundCount > 0 ? _ownRoundCount : _actualRoundCount;
        set
        {
            if (value > 0 && value != RoundCount)
            {
                (_ownRoundCount, _ownThemesPerRound) = (value, "");
                OnOwnNumberChanged();
            }
        }
    }

    /// <summary>
    /// Numbers of themes in rounds: "6, 6, 5, 5".
    /// </summary>
    public string ThemesPerRound
    {
        get => _actualThemesPerRound;
        set
        {
            if (value == _actualThemesPerRound)
            {
                return;
            }

            // A wrong or empty text returns the automatic distribution
            _ownThemesPerRound = QuestionDistribution.TryParseSizes(value) == null ? "" : value;
            _ownRoundCount = _ownThemesPerRound.Length > 0 ? 0 : _ownRoundCount;
            _actualThemesPerRound = value;
            OnOwnNumberChanged();
        }
    }

    private void OnOwnNumberChanged()
    {
        OnPropertyChanged(nameof(HasOwnNumbers));
        OnChanged();
    }

    /// <summary>
    /// Has the user changed numbers which are selected automatically.
    /// </summary>
    public bool HasOwnNumbers => _ownQuestionsPerTheme > 0 || _ownRoundCount > 0 || _ownThemesPerRound.Length > 0;

    /// <summary>
    /// Returns automatic numbers.
    /// </summary>
    public SimpleCommand Reset { get; }

    public int FinalQuestionCount
    {
        get => _finalQuestionCount;
        set => SetOption(ref _finalQuestionCount, value);
    }

    public string ThemeTemplate
    {
        get => _themeTemplate;
        set => SetOption(ref _themeTemplate, value);
    }

    public string RoundTemplate
    {
        get => _roundTemplate;
        set => SetOption(ref _roundTemplate, value);
    }

    #endregion

    #region Order

    public bool IsShuffled
    {
        get => _isShuffled;
        set => SetOption(ref _isShuffled, value);
    }

    /// <summary>
    /// Number of the random order. The same number always gives the same order.
    /// </summary>
    public int ShuffleSeed
    {
        get => _shuffleSeed;
        set => SetOption(ref _shuffleSeed, value);
    }

    public SimpleCommand ShuffleAgain { get; }

    #endregion

    #region Prices

    public int BasePrice
    {
        get => _basePrice;
        set => SetOption(ref _basePrice, value);
    }

    public int PriceStep
    {
        get => _priceStep;
        set => SetOption(ref _priceStep, value);
    }

    public bool MultiplyByRound
    {
        get => _multiplyByRound;
        set => SetOption(ref _multiplyByRound, value);
    }

    /// <summary>
    /// Prices of all rounds.
    /// </summary>
    public string PriceSample
    {
        get => _priceSample;
        private set => Set(ref _priceSample, value);
    }

    #endregion

    /// <summary>
    /// Sets what the source contains.
    /// </summary>
    public void SetSource(bool hasThemes, bool hasRounds) => (HasSourceThemes, HasSourceRounds) = (hasThemes, hasRounds);

    /// <summary>
    /// Creates options.
    /// </summary>
    public StructureOptions CreateOptions() => new()
    {
        UseSourceThemes = UseSourceThemes,
        UseSourceRounds = UseSourceRounds && !HasOneRound,
        QuestionsPerTheme = _ownQuestionsPerTheme,
        RoundCount = HasOneRound ? 1 : _ownRoundCount,
        ThemesPerRound = HasOneRound ? null : QuestionDistribution.TryParseSizes(_ownThemesPerRound),
        FinalQuestionCount = HasOneRound ? 0 : FinalQuestionCount,
        ThemeTemplate = string.IsNullOrWhiteSpace(ThemeTemplate) ? StructureOptions.DefaultThemeTemplate : ThemeTemplate,
        RoundTemplate = string.IsNullOrWhiteSpace(RoundTemplate) ? StructureOptions.DefaultRoundTemplate : RoundTemplate,
        ShuffleSeed = IsShuffled ? ShuffleSeed : null,
        BasePrice = BasePrice,
        PriceStep = PriceStep,
        MultiplyByRound = MultiplyByRound,
    };

    /// <summary>
    /// Shows real numbers of the draft.
    /// </summary>
    public void Show(PackageDraft draft)
    {
        var rounds = draft.Rounds.Where(round => round.Model.Type != RoundTypes.Final).ToArray();

        _actualQuestionsPerTheme = rounds.SelectMany(round => round.Themes).Select(theme => theme.Questions.Count).DefaultIfEmpty(5).Max();
        _actualRoundCount = Math.Max(1, rounds.Length);
        _actualThemesPerRound = QuestionDistribution.FormatSizes(rounds.Select(round => round.Themes.Count));

        OnPropertyChanged(nameof(QuestionsPerTheme));
        OnPropertyChanged(nameof(RoundCount));
        OnPropertyChanged(nameof(ThemesPerRound));

        PriceSample = string.Join('\n', rounds.Where(round => round.Themes.Count > 0).Take(6).Select(round => $"{round.Model.Name}: {GetPrices(round.Themes[0])}"));
    }

    /// <summary>
    /// "100, 200, 300, 400".
    /// </summary>
    private static string GetPrices(DraftTheme theme) => WizardText.Join(theme.Questions.Select(question => question.Model.Price).ToArray(), 7);

    /// <summary>
    /// Explains places in templates.
    /// </summary>
    public static string TemplateHint => Loc.T(
        "{n} — номер по порядку, {r} — номер раунда",
        "{n} is the number, {r} is the number of the round");
}
