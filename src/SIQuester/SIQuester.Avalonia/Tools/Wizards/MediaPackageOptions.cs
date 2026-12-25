using SIPackages.Core;
using SIQuester.Mac.Helpers;

namespace SIQuester.Mac.Tools.Wizards;

/// <summary>
/// Defines how the question text is shown together with files.
/// </summary>
internal enum QuestionTextMode
{
    /// <summary>
    /// On the screen before files.
    /// </summary>
    BeforeFiles,

    /// <summary>
    /// Said by the showman while the first file is on the screen.
    /// </summary>
    Spoken,
}

/// <summary>
/// Defines a picture which is shown with the right answer.
/// </summary>
internal enum AnswerPicture
{
    None,

    /// <summary>
    /// The last picture of the question.
    /// </summary>
    LastFrame,

    /// <summary>
    /// The last picture. It is not shown in the question.
    /// </summary>
    LastFrameOnly,
}

/// <summary>
/// Options of a package created from media files.
/// </summary>
internal sealed record MediaPackageOptions
{
    public StructureOptions Structure { get; init; } = new();

    /// <summary>
    /// Take answers from names of files or folders.
    /// </summary>
    public bool UseNamesAsAnswers { get; init; }

    public AnswerMatching Matching { get; init; }

    /// <summary>
    /// Create questions for answers without files.
    /// </summary>
    public bool CreateWithoutFiles { get; init; } = true;

    /// <summary>
    /// Text of questions without files.
    /// </summary>
    public string MissingFilesText { get; init; } = DefaultMissingFilesText;

    /// <summary>
    /// Show pictures in the reverse order.
    /// </summary>
    public bool ReverseFrames { get; init; }

    /// <summary>
    /// Duration of every picture.
    /// </summary>
    public TimeSpan FrameDuration { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Duration of all pictures of a question. Used instead of <see cref="FrameDuration" />.
    /// </summary>
    public TimeSpan? TotalDuration { get; init; }

    /// <summary>
    /// Text which is the same for all questions: "Назовите фильм".
    /// </summary>
    public string QuestionText { get; init; } = "";

    public QuestionTextMode QuestionTextMode { get; init; }

    /// <summary>
    /// Sound which is played while pictures are shown.
    /// </summary>
    public MediaFile? BackgroundSound { get; init; }

    public AnswerPicture AnswerPicture { get; init; }

    /// <summary>
    /// Time for the answer in seconds. Zero means the time set in the game.
    /// </summary>
    public int AnswerSeconds { get; init; }

    public string QuestionType { get; init; } = QuestionTypes.Default;

    /// <summary>
    /// Will the package have quality control: limits of file size and format become strict.
    /// </summary>
    public bool HasQualityControl { get; init; }

    /// <summary>
    /// Pictures will be reduced, so their current size is not important.
    /// </summary>
    public bool ReducePictures { get; init; }

    /// <summary>
    /// Size of media files which the package already has.
    /// </summary>
    public long ExistingLength { get; init; }

    public static string DefaultMissingFilesText => Loc.T("Кадры ещё не добавлены", "Frames have not been added yet");
}
