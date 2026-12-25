using SIPackages.Core;
using SIQuester.Mac.Helpers;
using SIQuester.Model;

namespace SIQuester.Mac.Tools.Wizards.Views;

/// <summary>
/// Defines what the duration of pictures means.
/// </summary>
internal enum DurationMode
{
    EveryPicture,
    WholeQuestion,
}

/// <summary>
/// Defines how questions of the media wizard are shown in the game.
/// </summary>
internal sealed class MediaDisplayViewModel : WizardOptions
{
    private DurationMode _durationMode;
    private QuestionTextMode _questionTextMode;
    private AnswerPicture _answerPicture;
    private MediaFile? _sound;
    private string _questionText = "";
    private string _questionType = QuestionTypes.Default;
    private int _seconds = AppSettings.Default.ImageDurationSeconds;
    private int _answerSeconds;

    /// <summary>
    /// Duration of pictures. Zero means the time set in the game.
    /// </summary>
    public int Seconds
    {
        get => _seconds;
        set => SetOption(ref _seconds, value);
    }

    public IReadOnlyDictionary<string, string> DurationModes { get; } = EnumOptions.Create(
        (Views.DurationMode.EveryPicture, Loc.T("секунд на картинку", "seconds per picture")),
        (Views.DurationMode.WholeQuestion, Loc.T("секунд на все картинки вопроса", "seconds for all pictures of a question")));

    public string DurationMode
    {
        get => _durationMode.ToString();
        set
        {
            if (Enum.TryParse<DurationMode>(value, out var mode))
            {
                SetOption(ref _durationMode, mode);
            }
        }
    }

    public string QuestionText
    {
        get => _questionText;
        set
        {
            if (SetOption(ref _questionText, value ?? ""))
            {
                OnPropertyChanged(nameof(HasQuestionText));
            }
        }
    }

    public bool HasQuestionText => !string.IsNullOrWhiteSpace(QuestionText);

    public IReadOnlyDictionary<string, string> QuestionTextModes { get; } = EnumOptions.Create(
        (Wizards.QuestionTextMode.BeforeFiles, Loc.T("на экране перед файлами", "on the screen before files")),
        (Wizards.QuestionTextMode.Spoken, Loc.T("говорит ведущий", "said by the showman")));

    public string QuestionTextMode
    {
        get => _questionTextMode.ToString();
        set
        {
            if (Enum.TryParse<QuestionTextMode>(value, out var mode))
            {
                SetOption(ref _questionTextMode, mode);
            }
        }
    }

    /// <summary>
    /// Background sound.
    /// </summary>
    public MediaFile? Sound
    {
        get => _sound;
        set
        {
            if (SetOption(ref _sound, value))
            {
                OnPropertyChanged(nameof(HasSound));
            }
        }
    }

    public bool HasSound => Sound != null;

    public IReadOnlyDictionary<string, string> AnswerPictures { get; } = EnumOptions.Create(
        (Wizards.AnswerPicture.None, Loc.T("только текст ответа", "only the text of the answer")),
        (Wizards.AnswerPicture.LastFrame, Loc.T("последнюю картинку вопроса", "the last picture of the question")),
        (Wizards.AnswerPicture.LastFrameOnly, Loc.T("последнюю картинку, убрав из вопроса", "the last picture, not shown before")));

    public string AnswerPicture
    {
        get => _answerPicture.ToString();
        set
        {
            if (Enum.TryParse<AnswerPicture>(value, out var picture))
            {
                SetOption(ref _answerPicture, picture);
            }
        }
    }

    /// <summary>
    /// Time for the answer. Zero means the time set in the game.
    /// </summary>
    public int AnswerSeconds
    {
        get => _answerSeconds;
        set => SetOption(ref _answerSeconds, value);
    }

    public string QuestionType
    {
        get => _questionType;
        set => SetOption(ref _questionType, value);
    }

    /// <summary>
    /// Adds these options to options of the package.
    /// </summary>
    public MediaPackageOptions Apply(MediaPackageOptions options) => options with
    {
        FrameDuration = TimeSpan.FromSeconds(Seconds),
        TotalDuration = _durationMode == Views.DurationMode.WholeQuestion && Seconds > 0 ? TimeSpan.FromSeconds(Seconds) : null,
        QuestionText = QuestionText,
        QuestionTextMode = _questionTextMode,
        BackgroundSound = Sound,
        AnswerPicture = _answerPicture,
        AnswerSeconds = AnswerSeconds,
        QuestionType = QuestionType,
    };
}
