using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Helpers;
using SIQuester.ViewModel;
using SIQuester.ViewModel.Helpers;

namespace SIQuester.Mac.Views.Flat;

/// <summary>
/// Defines what is unfinished in a question.
/// </summary>
[Flags]
internal enum QuestionIssues
{
    None = 0,
    NoContent = 1,
    NoAnswer = 2,
    MissingFile = 4,
}

/// <summary>
/// Names of media files stored in the package. Allows to check references without access to the disk.
/// </summary>
internal sealed class PackageFiles
{
    private readonly HashSet<(string Type, string Name)> _files = [];

    public static PackageFiles Empty { get; } = new();

    private PackageFiles() { }

    public PackageFiles(QDocument document)
    {
        foreach (var type in new[] { ContentTypes.Image, ContentTypes.Audio, ContentTypes.Video, ContentTypes.Html })
        {
            foreach (var file in document.GetCollectionByMediaType(type).Files)
            {
                _files.Add((type, file.Model.Name));
            }
        }
    }

    /// <summary>
    /// Does the content item refer to a file which the package does not contain. External links are not checked.
    /// </summary>
    public bool IsMissing(ContentItem item) => item.IsRef && item.Type != ContentTypes.Text && !_files.Contains((item.Type, item.Value));
}

/// <summary>
/// Finds and describes unfinished parts of questions. Everything is taken from the model, so all tiles can be checked after every change.
/// </summary>
internal static class QuestionIssueFinder
{
    /// <summary>
    /// Number of missing files listed in a description.
    /// </summary>
    private const int MaximumFiles = 3;

    public static string NoContentText => Loc.T("Нет содержимого вопроса", "The question has no content");

    public static string NoAnswerText => Loc.T("Нет правильного ответа", "There is no right answer");

    /// <summary>
    /// Finds unfinished parts of the question. An empty question is always finished.
    /// </summary>
    public static QuestionIssues Find(Question question, PackageFiles files)
    {
        if (question.Price == Question.InvalidPrice)
        {
            return QuestionIssues.None;
        }

        var issues = QuestionIssues.None;

        if (!question.IsNormallyEmpty())
        {
            issues |= question.HasContent() ? 0 : QuestionIssues.NoContent;
            issues |= question.HasAnswer() ? 0 : QuestionIssues.NoAnswer;
        }

        return question.GetContent().Any(files.IsMissing) ? issues | QuestionIssues.MissingFile : issues;
    }

    /// <summary>
    /// Describes unfinished parts of the question.
    /// </summary>
    public static IEnumerable<string> Describe(Question question, PackageFiles files)
    {
        var issues = Find(question, files);

        if (issues.HasFlag(QuestionIssues.NoContent))
        {
            yield return NoContentText;
        }

        if (issues.HasFlag(QuestionIssues.NoAnswer))
        {
            yield return NoAnswerText;
        }

        if (issues.HasFlag(QuestionIssues.MissingFile))
        {
            yield return DescribeMissingFiles(question, files);
        }
    }

    /// <summary>
    /// Lists files which are used by the question but do not exist in the package.
    /// </summary>
    public static string DescribeMissingFiles(Question question, PackageFiles files)
    {
        var names = question.GetContent().Where(files.IsMissing).Select(item => item.Value).Distinct().ToArray();
        var list = string.Join(", ", names.Take(MaximumFiles)) + (names.Length > MaximumFiles ? "…" : "");
        return $"{Loc.T("Нет в пакете", "Not in the package")}: {list}";
    }

    /// <summary>
    /// Counts questions of the theme which have unfinished parts.
    /// </summary>
    /// <returns>Description or null when everything is ready.</returns>
    public static string? Describe(ThemeViewModel theme, PackageFiles files)
    {
        var issues = theme.Questions.Select(question => Find(question.Model, files)).ToArray();

        var lines = new[]
        {
            (QuestionIssues.NoContent, Loc.T("Вопросов без содержимого", "Questions without content")),
            (QuestionIssues.NoAnswer, Loc.T("Вопросов без ответа", "Questions without an answer")),
            (QuestionIssues.MissingFile, Loc.T("Вопросов с отсутствующими файлами", "Questions with missing files")),
        }
        .Select(((QuestionIssues Issue, string Title) line) => (line.Title, Count: issues.Count(item => item.HasFlag(line.Issue))))
        .Where(line => line.Count > 0)
        .Select(line => $"{line.Title}: {line.Count}")
        .ToArray();

        return lines.Length == 0 ? null : string.Join(Environment.NewLine, lines);
    }
}
