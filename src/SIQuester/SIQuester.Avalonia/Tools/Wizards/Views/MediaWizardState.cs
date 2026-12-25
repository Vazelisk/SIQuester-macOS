namespace SIQuester.Mac.Tools.Wizards.Views;

/// <summary>
/// Everything the user has entered in the media wizard. Allows to return to the last package and change something in it.
/// </summary>
/// <remarks>
/// The next wizard continues to work with the same objects, so nothing can be forgotten.
/// </remarks>
/// <param name="Paths">Selected folders and files.</param>
/// <param name="Grouping">Division into questions with corrections.</param>
/// <param name="Answers">Answers.</param>
/// <param name="Display">Options of showing.</param>
/// <param name="Structure">Rounds, themes and prices.</param>
/// <param name="Info">Description of the package.</param>
/// <param name="Pictures">Reduction of pictures.</param>
internal sealed record MediaWizardState(
    IReadOnlyList<string> Paths,
    MediaGroupingViewModel Grouping,
    MediaAnswersViewModel Answers,
    MediaDisplayViewModel Display,
    StructureViewModel Structure,
    PackageInfoViewModel Info,
    PictureOptionsViewModel Pictures)
{
    /// <summary>
    /// State of the last closed wizard. Kept until the application is closed.
    /// </summary>
    public static MediaWizardState? Last { get; set; }
}
