using SIPackages.Core;
using System.Text.RegularExpressions;

namespace SIQuester.Mac.Tools.Wizards;

/// <summary>
/// Finds pictures which are shown with the right answer: "film01_poster.jpg", "Рио/постер.jpg", "Постеры/film01.jpg".
/// </summary>
internal static partial class PosterFinder
{
    private const string Words = "posters?|covers?|answers?|постеры?|обложк[аи]|ответы?";

    [GeneratedRegex("^(?:" + Words + ")$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex WordPattern { get; }

    /// <summary>
    /// "film01_poster", "Рио (постер)".
    /// </summary>
    [GeneratedRegex(@"^(?<owner>.+?)[\s_\-–—.]+\(?(?:" + Words + @")\)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NamePattern { get; }

    /// <summary>
    /// Gets the title written in the name of a poster: "RIO_poster.jpg" belongs to "RIO".
    /// </summary>
    public static string GetTitle(string path) => NamePattern.Match(Path.GetFileNameWithoutExtension(path)) is { Success: true } match ? $"{match.Groups["owner"].Value}{Path.GetExtension(path)}" : path;

    /// <summary>
    /// Finds posters and names of questions to which they belong.
    /// </summary>
    /// <remarks>
    /// A poster without other pictures of the same question is an ordinary picture: the game can be "guess the film by its poster".
    /// </remarks>
    public static Dictionary<MediaFile, string> Find(IReadOnlyCollection<MediaFile> files)
    {
        var posters = new Dictionary<MediaFile, string>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var file in files)
        {
            if (GetOwner(file) is { Length: > 0 } owner)
            {
                posters[file] = QuestionGrouper.GetComparedKey(owner);
                continue;
            }

            names.UnionWith([QuestionGrouper.GetComparedKey(FrameName.Parse(file.Title).Key), QuestionGrouper.GetComparedKey(file.Title), QuestionGrouper.GetComparedKey(file.Folders.LastOrDefault(""))]);
        }

        return posters.Where(poster => names.Contains(poster.Value)).ToDictionary();
    }

    /// <summary>
    /// Gets the name of files or of the folder to which the poster belongs. Returns null for other files.
    /// </summary>
    private static string? GetOwner(MediaFile file)
    {
        var folder = file.Folders.LastOrDefault("");

        return file.ContentType != ContentTypes.Image ? null
            : WordPattern.IsMatch(file.Title) ? folder
            : NamePattern.Match(file.Title) is { Success: true } match ? match.Groups["owner"].Value
            : WordPattern.IsMatch(folder) ? file.Title
            : null;
    }

    /// <summary>
    /// Gives posters to questions.
    /// </summary>
    /// <returns>Posters which do not belong to any question.</returns>
    public static IEnumerable<MediaFile> Attach(IReadOnlyList<MediaGroup> groups, Dictionary<MediaFile, string> posters)
    {
        foreach (var group in groups)
        {
            // Questions of different themes can have equal names: the closest poster is taken
            var title = QuestionGrouper.GetComparedKey(group.Title);
            var suitable = posters.Where(poster => poster.Value.Equals(title, StringComparison.OrdinalIgnoreCase)).Select(poster => poster.Key).ToArray();
            group.Poster = suitable.FirstOrDefault(poster => poster.Folders.SequenceEqual(group.Files[0].Folders)) ?? suitable.FirstOrDefault();

            if (group.Poster != null)
            {
                posters.Remove(group.Poster);
            }
        }

        return posters.Keys;
    }
}
