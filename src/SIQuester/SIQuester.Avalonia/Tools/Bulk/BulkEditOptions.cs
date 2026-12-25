using SIPackages.Core;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services.Spelling;
using SIQuester.Model;
using Resources = SIQuester.Properties.Resources;

namespace SIQuester.Mac.Tools.Bulk;

/// <summary>
/// Operation on authors, sources or comments selected by the user.
/// </summary>
public sealed class InfoFieldOptions : ToolViewModel
{
    internal InfoFieldOptions(InfoField field, string title)
    {
        Field = field;
        Title = title;
    }

    internal InfoField Field { get; }

    public string Title { get; }

    /// <summary>
    /// Actions in the order of <see cref="InfoAction" /> values.
    /// </summary>
    public IReadOnlyList<string> Actions { get; } = [Resources.Add, Loc.T("Заменить на", "Replace with"), Loc.T("Удалить все", "Remove all")];

    public bool IsEnabled { get; set => Set(ref field, value); }

    public int Action
    {
        get;
        set
        {
            if (Set(ref field, value))
            {
                OnPropertyChanged(nameof(HasText));
            }
        }
    }

    public string Text { get; set => Set(ref field, value ?? ""); } = "";

    /// <summary>
    /// Is a value required for the selected action.
    /// </summary>
    public bool HasText => (InfoAction)Action != InfoAction.Clear;

    /// <summary>
    /// Names of authors and sources are not checked.
    /// </summary>
    public SpellingKind Spelling => Field is InfoField.Comments or InfoField.ShowmanComments ? SpellingKind.Text : SpellingKind.None;
}

/// <summary>
/// Operations selected by the user and their parameters.
/// </summary>
public sealed class BulkEditOptions : ToolViewModel
{
    public BulkEditOptions()
    {
        foreach (var field in InfoFields)
        {
            field.PropertyChanged += (_, _) => OnPropertyChanged(nameof(InfoFields));
        }
    }

    #region Order

    public bool IsOrderEnabled { get; set => Set(ref field, value); }

    /// <summary>
    /// 0 - sort by price, 1 - shuffle.
    /// </summary>
    public int OrderMode
    {
        get;
        set
        {
            if (Set(ref field, value))
            {
                OnPropertyChanged(nameof(IsShuffle));
            }
        }
    }

    public bool IsShuffle => OrderMode == 1;

    /// <summary>
    /// Initial value of random sequences. It is changed only on request, so the preview shows the real result.
    /// </summary>
    public int Seed { get; private set => Set(ref field, value); } = Random.Shared.Next();

    /// <summary>
    /// Creates another random order.
    /// </summary>
    public void Reshuffle() => Seed = Random.Shared.Next();

    #endregion

    #region Price

    public bool IsPriceEnabled { get; set => Set(ref field, value); }

    /// <summary>
    /// 0 - progression, 1 - multiply and add, 2 - the same value.
    /// </summary>
    public int PriceMode
    {
        get;
        set
        {
            if (Set(ref field, value))
            {
                OnPropertyChanged(nameof(IsProgression));
                OnPropertyChanged(nameof(IsPriceFormula));
                OnPropertyChanged(nameof(IsPriceValue));
            }
        }
    }

    public bool IsProgression => PriceMode == 0;

    public bool IsPriceFormula => PriceMode == 1;

    public bool IsPriceValue => PriceMode == 2;

    public int FirstPrice { get; set => Set(ref field, value); } = AppSettings.Default.QuestionBase;

    public int PriceStep { get; set => Set(ref field, value); } = AppSettings.Default.QuestionBase;

    public bool MultiplyByRound { get; set => Set(ref field, value); } = true;

    public string PriceFactor { get; set => Set(ref field, value ?? ""); } = "2";

    public int PriceAddend { get; set => Set(ref field, value); }

    public int Price { get; set => Set(ref field, value); } = AppSettings.Default.QuestionBase;

    #endregion

    #region Question type

    public bool IsQuestionTypeEnabled { get; set => Set(ref field, value); }

    public string QuestionType
    {
        get;
        set
        {
            if (Set(ref field, value ?? ""))
            {
                OnPropertyChanged(nameof(QuestionTypeHint));
            }
        }
    } = QuestionTypes.Default;

    /// <summary>
    /// Explains how questions of the selected type are played.
    /// </summary>
    public string QuestionTypeHint => QuestionType switch
    {
        QuestionTypes.Default => Loc.T("Обычный вопрос в таблице, вопрос для всех со ставкой в финале", "A usual question in a table, a question for all with stakes in the final"),
        QuestionTypes.Simple => Resources.QuestionTypeSimpleHint,
        QuestionTypes.Stake => Resources.QuestionTypeStakeHint,
        QuestionTypes.StakeAll => Resources.QuestionTypeStakeAllHint,
        QuestionTypes.Secret => Resources.QuestionTypeSecretHint,
        QuestionTypes.SecretPublicPrice => Resources.QuestionTypeSecretPublicPriceHint,
        QuestionTypes.SecretNoQuestion => Resources.QuestionTypeSecretNoQuestionHint,
        QuestionTypes.NoRisk => Resources.QuestionTypeNoRiskHint,
        QuestionTypes.ForAll => Resources.QuestionTypeForAllHint,
        _ => ""
    };

    #endregion

    #region Answers

    public bool IsAnswerTypeEnabled { get; set => Set(ref field, value); }

    public string AnswerType
    {
        get;
        set
        {
            if (Set(ref field, value ?? StepParameterValues.SetAnswerTypeType_Text))
            {
                OnPropertyChanged(nameof(AnswerTypeHint));
            }
        }
    } = StepParameterValues.SetAnswerTypeType_Text;

    /// <summary>
    /// Explains what happens to existing answers.
    /// </summary>
    public string AnswerTypeHint => AnswerType switch
    {
        StepParameterValues.SetAnswerTypeType_Select => Loc.T(
            "Первый правильный ответ станет вариантом A. Остальные ответы удаляются, варианты B, C, D нужно заполнить",
            "The first right answer becomes option A. Other answers are removed, options B, C, D must be filled in"),
        StepParameterValues.SetAnswerTypeType_Number => Loc.T(
            "Остаётся только первый ответ. Если это не целое число, он станет нулём",
            "Only the first answer is kept. If it is not an integer, it becomes zero"),
        StepParameterValues.SetAnswerTypeType_Point => Loc.T(
            "Точку на изображении нужно указать в каждом вопросе отдельно",
            "The point on the image must be selected in every question separately"),
        StepParameterValues.SetAnswerTypeType_ManagedByClient => Loc.T(
            "Ответы удаляются: правильность проверяет мини-игра",
            "Answers are removed: the mini-game checks them itself"),
        _ => Loc.T(
            "Правильный вариант станет текстом ответа, остальные варианты удаляются",
            "The right option becomes the answer text, other options are removed")
    };

    public bool IsOptionsEnabled { get; set => Set(ref field, value); }

    /// <summary>
    /// 0 - shuffle, 1 - sort.
    /// </summary>
    public int OptionsMode
    {
        get;
        set
        {
            if (Set(ref field, value))
            {
                OnPropertyChanged(nameof(IsOptionsShuffle));
            }
        }
    }

    public bool IsOptionsShuffle => OptionsMode == 0;

    public bool IsVariantsEnabled { get; set => Set(ref field, value); }

    public bool SeparateAnswers { get; set => Set(ref field, value); } = true;

    public bool AnswersWithoutYear { get; set => Set(ref field, value); } = true;

    public bool AnswersWithoutSubtitle { get; set => Set(ref field, value); }

    public bool AnswersWithoutYo { get; set => Set(ref field, value); }

    public bool IsAnswerTimeEnabled { get; set => Set(ref field, value); }

    /// <summary>
    /// 0 - set, 1 - remove.
    /// </summary>
    public int AnswerTimeMode
    {
        get;
        set
        {
            if (Set(ref field, value))
            {
                OnPropertyChanged(nameof(HasAnswerTime));
            }
        }
    }

    public bool HasAnswerTime => AnswerTimeMode == 0;

    public int AnswerTime { get; set => Set(ref field, value); } = 30;

    #endregion

    #region Content

    public bool HasImages { get; set => Set(ref field, value); } = true;

    public bool HasTexts { get; set => Set(ref field, value); }

    public bool HasAudio { get; set => Set(ref field, value); }

    public bool HasVideo { get; set => Set(ref field, value); }

    public bool HasHtml { get; set => Set(ref field, value); }

    public bool IncludeAnswer { get; set => Set(ref field, value); }

    public bool IsDurationEnabled
    {
        get;
        set
        {
            if (Set(ref field, value))
            {
                OnPropertyChanged(nameof(IsContentEnabled));
            }
        }
    }

    /// <summary>
    /// Are content types used by any selected operation.
    /// </summary>
    public bool IsContentEnabled => IsDurationEnabled || IsWaitEnabled;

    /// <summary>
    /// 0 - the same duration for each item, 1 - distribute the total time, 2 - multiply, 3 - remove.
    /// </summary>
    public int DurationMode
    {
        get;
        set
        {
            if (Set(ref field, value))
            {
                OnPropertyChanged(nameof(IsDurationValue));
                OnPropertyChanged(nameof(IsDurationTotal));
                OnPropertyChanged(nameof(IsDurationFactor));
                OnPropertyChanged(nameof(IsDurationRemoved));
            }
        }
    }

    public bool IsDurationValue => DurationMode == 0;

    public bool IsDurationTotal => DurationMode == 1;

    public bool IsDurationFactor => DurationMode == 2;

    public bool IsDurationRemoved => DurationMode == 3;

    public int Duration { get; set => Set(ref field, value); } = 5;

    public int TotalDuration { get; set => Set(ref field, value); } = 30;

    public string DurationMultiplier { get; set => Set(ref field, value ?? ""); } = "2";

    public bool IsPlacementEnabled { get; set => Set(ref field, value); }

    /// <summary>
    /// 0 - on the screen, 1 - spoken by the showman, 2 - audio in background.
    /// </summary>
    public int PlacementMode { get; set => Set(ref field, value); }

    public bool IsWaitEnabled
    {
        get;
        set
        {
            if (Set(ref field, value))
            {
                OnPropertyChanged(nameof(IsContentEnabled));
            }
        }
    }

    /// <summary>
    /// 0 - wait for the end, 1 - show together with the next item.
    /// </summary>
    public int WaitMode { get; set => Set(ref field, value); }

    #endregion

    #region Information

    /// <summary>
    /// Items in the order of <see cref="Bulk.InfoTarget" /> values.
    /// </summary>
    public IReadOnlyList<string> InfoTargets { get; } =
    [
        Loc.T("В вопросах", "In questions"),
        Loc.T("В темах", "In themes"),
        Loc.T("В раундах", "In rounds")
    ];

    public int InfoTarget { get; set => Set(ref field, value); }

    public IReadOnlyList<InfoFieldOptions> InfoFields { get; } =
    [
        new(InfoField.Authors, Resources.Authors),
        new(InfoField.Sources, Resources.Sources),
        new(InfoField.Comments, Resources.Comments),
        new(InfoField.ShowmanComments, Resources.ShowmanComments)
    ];

    #endregion

    #region Texts

    public bool IsCleanupEnabled { get; set => Set(ref field, value); }

    public bool CleanNames { get; set => Set(ref field, value); } = true;

    public bool CleanQuestions { get; set => Set(ref field, value); } = true;

    public bool CleanAnswers { get; set => Set(ref field, value); } = true;

    public bool CleanComments { get; set => Set(ref field, value); }

    /// <summary>
    /// Remove extra spaces: around the text and between words.
    /// </summary>
    public bool FixSpaces { get; set => Set(ref field, value); } = true;

    public bool FixTypography { get; set => Set(ref field, value); } = true;

    public bool RemoveFinalDot { get; set => Set(ref field, value); }

    public bool CapitalLetter { get; set => Set(ref field, value); }

    #endregion

    #region Rounds and themes

    public static string ThemeTemplateHint { get; } = Loc.T(
        $"{NameTemplate.Number} — номер, {NameTemplate.RoundNumber} — номер раунда, {NameTemplate.Name} — прежнее название",
        $"{NameTemplate.Number} is the number, {NameTemplate.RoundNumber} is the round number, {NameTemplate.Name} is the previous name");

    public static string RoundTemplateHint { get; } = Loc.T(
        $"{NameTemplate.Number} — номер раунда, {NameTemplate.Name} — прежнее название",
        $"{NameTemplate.Number} is the round number, {NameTemplate.Name} is the previous name");

    public bool IsThemeNamesEnabled { get; set => Set(ref field, value); }

    public string ThemeTemplate { get; set => Set(ref field, value ?? ""); } = $"{Resources.Theme} {NameTemplate.Number}";

    public bool RestartThemes { get; set => Set(ref field, value); }

    public int ThemeStart { get; set => Set(ref field, value); } = 1;

    public bool IsRoundNamesEnabled { get; set => Set(ref field, value); }

    public string RoundTemplate { get; set => Set(ref field, value ?? ""); } = string.Format(ViewModel.Properties.Resources.RoundNameTemplate, NameTemplate.Number);

    public bool SkipFinal { get; set => Set(ref field, value); } = true;

    public int RoundStart { get; set => Set(ref field, value); } = 1;

    public bool IsRoundTypeEnabled { get; set => Set(ref field, value); }

    public string RoundType { get; set => Set(ref field, value ?? RoundTypes.Standart); } = RoundTypes.Standart;

    #endregion

    /// <summary>
    /// Turns off all operations. Parameters are kept.
    /// </summary>
    public void Reset()
    {
        IsOrderEnabled = IsPriceEnabled = IsQuestionTypeEnabled = IsAnswerTypeEnabled = IsOptionsEnabled = IsVariantsEnabled = IsAnswerTimeEnabled = false;
        IsDurationEnabled = IsPlacementEnabled = IsWaitEnabled = IsCleanupEnabled = false;
        IsThemeNamesEnabled = IsRoundNamesEnabled = IsRoundTypeEnabled = false;

        foreach (var field in InfoFields)
        {
            field.IsEnabled = false;
        }
    }
}
