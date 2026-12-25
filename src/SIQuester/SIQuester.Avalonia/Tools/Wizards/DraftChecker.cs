using SIPackages.Core;
using SIPackages.Models;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tools.MediaOptimizer;
using SIQuester.Mac.Views.Workspaces;

namespace SIQuester.Mac.Tools.Wizards;

/// <summary>
/// Collects problems of a package draft and checks limits of the game.
/// </summary>
internal sealed class DraftChecker(bool hasQualityControl, bool reducePictures = false)
{
    private const int MaxPackageSize = 100;
    private const int MaxPackageSizeWithQualityControl = 150;
    private const long Megabyte = 1024 * 1024;

    private static readonly PackageLimits Limits = new();

    private readonly List<WizardProblem> _problems = [];

    /// <summary>
    /// Size of media files which the target package already has.
    /// </summary>
    public long ExistingLength { get; init; }

    /// <summary>
    /// Found problems. The most important ones go first.
    /// </summary>
    public IReadOnlyList<WizardProblem> Problems => [.. _problems.OrderByDescending(problem => problem.Severity)];

    public void Add(WizardProblem problem) => _problems.Add(problem);

    public void Add(ProblemSeverity severity, string message, DraftQuestion? question = null) => Add(new WizardProblem(severity, message, question));

    /// <summary>
    /// Limits of quality control are strict, without it they are only recommendations.
    /// </summary>
    private void AddFileProblem(string message) =>
        Add(new WizardProblem(hasQualityControl ? ProblemSeverity.Error : ProblemSeverity.Warning, message) { IsBlocking = hasQualityControl });

    /// <summary>
    /// Is the file bigger than quality control allows.
    /// </summary>
    public static bool IsTooBig(MediaFile file) => file.Length > MediaFormats.GetRecommendedLength(file.ContentType);

    /// <summary>
    /// Checks size and format of files.
    /// </summary>
    public void CheckMedia(DraftMedia media)
    {
        foreach (var group in media.Files.Select(file => file.Source).GroupBy(file => file.ContentType))
        {
            var isReduced = reducePictures && group.Key == ContentTypes.Image;
            var limit = FileSize.Format(MediaFormats.GetRecommendedLength(group.Key));
            var bigFiles = group.Where(IsTooBig).OrderByDescending(file => file.Length).ToArray();

            if (bigFiles.Length > 0 && !isReduced)
            {
                AddFileProblem(Loc.T(
                    $"Больше {(hasQualityControl ? "допустимого" : "рекомендуемого")} размера {limit}: {WizardText.Files(bigFiles.Length)}: {Describe(bigFiles)}{GetAdvice(group.Key)}",
                    $"Exceed the {(hasQualityControl ? "allowed" : "recommended")} size {limit}: {WizardText.Files(bigFiles.Length)}: {Describe(bigFiles)}{GetAdvice(group.Key)}"));
            }

            var unusualFiles = group.Where(file => !MediaFormats.IsRecommended(DraftMedia.GetSafeName(file.Name), group.Key)).ToArray();

            if (unusualFiles.Length > 0)
            {
                AddFileProblem(Loc.T(
                    $"Формат не относится к рекомендуемым, игра может его не воспроизвести: {WizardText.Join(unusualFiles.Select(file => file.Name).ToArray(), 4)}",
                    $"The format is not recommended, the game may fail to play it: {WizardText.Join(unusualFiles.Select(file => file.Name).ToArray(), 4)}"));
            }
        }

        var convertedCount = media.Files.Count(file => PictureConverter.IsConvertible(Path.GetExtension(file.Source.Name).ToLowerInvariant()));

        if (convertedCount > 0)
        {
            Add(
                ProblemSeverity.Information,
                Loc.T($"Будет преобразовано в JPEG: {WizardText.Files(convertedCount)}", $"Will be converted to JPEG: {WizardText.Files(convertedCount)}"));
        }

        var newLength = media.Files.Where(file => !file.Source.IsPackageFile).Sum(file => file.Source.Length);
        var totalLength = ExistingLength > 0 ? ExistingLength + newLength : media.Files.Sum(file => file.Source.Length);
        var maxPackageSize = hasQualityControl ? MaxPackageSizeWithQualityControl : MaxPackageSize;

        if (totalLength > maxPackageSize * Megabyte)
        {
            Add(
                ProblemSeverity.Warning,
                Loc.T(
                    $"{(ExistingLength > 0 ? "Вместе с файлами пакета получится" : "Файлы занимают")} {FileSize.Format(totalLength)}, а игровой сервер принимает пакеты до {maxPackageSize} МБ{GetAdvice(ContentTypes.Image)}",
                    $"{(ExistingLength > 0 ? "All files of the package will take" : "Files take")} {FileSize.Format(totalLength)}, game server accepts packages up to {maxPackageSize} MB{GetAdvice(ContentTypes.Image)}"));
        }
    }

    private string GetAdvice(string contentType) =>
        contentType == ContentTypes.Image && !reducePictures ? Loc.T(". Включите уменьшение картинок", ". Turn on reducing of pictures") : "";

    private static string Describe(IReadOnlyCollection<MediaFile> files) =>
        WizardText.Join(files.Select(file => $"{file.Name} ({FileSize.Format(file.Length)})").ToArray(), 3);

    /// <summary>
    /// Checks numbers of rounds, themes and questions.
    /// </summary>
    public void CheckStructure(IReadOnlyList<DraftRound> rounds)
    {
        if (rounds.Count > Limits.RoundCount)
        {
            Add(ProblemSeverity.Warning, Loc.T($"Раундов больше {Limits.RoundCount}", $"More than {Limits.RoundCount} rounds"));
        }

        foreach (var round in rounds)
        {
            if (round.Themes.Count > Limits.ThemeCount)
            {
                Add(
                    ProblemSeverity.Warning,
                    Loc.T(
                        $"{round.Model.Name}: {CountText.Themes(round.Themes.Count)}, рекомендуется не больше {Limits.ThemeCount}",
                        $"{round.Model.Name}: {CountText.Themes(round.Themes.Count)}, no more than {Limits.ThemeCount} are recommended"),
                    round.Themes[0].Questions.FirstOrDefault());
            }

            foreach (var theme in round.Themes.Where(theme => theme.Questions.Count > Limits.QuestionCount))
            {
                Add(
                    ProblemSeverity.Warning,
                    Loc.T(
                        $"{theme.Model.Name}: {CountText.Questions(theme.Questions.Count)}, рекомендуется не больше {Limits.QuestionCount}",
                        $"{theme.Model.Name}: {CountText.Questions(theme.Questions.Count)}, no more than {Limits.QuestionCount} are recommended"),
                    theme.Questions[0]);
            }
        }

        foreach (var question in rounds.SelectMany(round => round.Themes).SelectMany(theme => theme.Questions))
        {
            var count = question.Model.GetContent().Count();

            if (count > Limits.ContentItemCount)
            {
                Add(
                    ProblemSeverity.Warning,
                    Loc.T(
                        $"Вопрос {question.Number}: {WizardText.Files(count)}, игра поддерживает не больше {Limits.ContentItemCount}",
                        $"Question {question.Number}: {WizardText.Files(count)}, the game supports no more than {Limits.ContentItemCount}"),
                    question);
            }
        }
    }
}
