using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Tools.Wizards;
using SIQuester.Model;
using SIQuester.ViewModel;
using SIQuester.ViewModel.Helpers;

namespace SIQuester.Mac.Tools.Frames;

/// <summary>
/// Everything that is added to the package for one film.
/// </summary>
/// <param name="Answers">Titles of the film. The first one is the main answer.</param>
/// <param name="Pictures">Paths to frames in the order of showing.</param>
/// <param name="FrameDuration">Time of showing a frame.</param>
internal sealed record FilmContent(IReadOnlyList<string> Answers, IReadOnlyList<string> Pictures, TimeSpan FrameDuration)
{
    /// <summary>
    /// Picture which is shown with the right answer.
    /// </summary>
    public string? Poster { get; init; }

    /// <summary>
    /// Show the title together with the poster.
    /// </summary>
    public bool HasTitle { get; init; }

    /// <summary>
    /// Name for files of the film.
    /// </summary>
    private string FileTitle => Path.GetFileNameWithoutExtension(DraftMedia.GetSafeName((Answers.FirstOrDefault() ?? "film") + ".jpg"));

    /// <summary>
    /// Creates copies of all files. The document becomes their owner and deletes them itself.
    /// </summary>
    /// <remarks>
    /// Pictures of the tool are kept: the user can revert the operation and repeat it.
    /// </remarks>
    /// <param name="films">Content of films.</param>
    /// <param name="format">Format of posters which are too big for a package.</param>
    /// <exception cref="InvalidDataException">A poster cannot be read.</exception>
    public static async Task<FilmContent[]> PrepareAsync(IReadOnlyList<FilmContent> films, FrameFormat format)
    {
        var result = new FilmContent[films.Count];
        var options = new ParallelOptions { MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount / 2, 1, 4) };
        await Parallel.ForEachAsync(films.Index(), options, async (item, token) => result[item.Index] = await item.Item.PrepareAsync(format, token));
        return result;
    }

    private async Task<FilmContent> PrepareAsync(FrameFormat format, CancellationToken cancellationToken)
    {
        var folder = Path.Combine(Path.GetTempPath(), AppSettings.ProductName, AppSettings.MediaFolderName, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);

        return this with
        {
            Pictures = [.. Pictures.Select(path => PosterFile.Copy(path, folder))],
            Poster = Poster == null ? null : await PosterFile.PrepareAsync(Poster, folder, format, cancellationToken)
        };
    }

    /// <summary>
    /// Adds pictures to the document and creates content of a question: "Рио_1.jpg", "Рио_2.jpg"...
    /// </summary>
    public List<ContentItem> CreateBody(QDocument document) =>
    [
        .. Pictures.Select((path, index) => CreatePicture(document, path, $"{FileTitle}_{index + 1}", FrameDuration))
    ];

    /// <summary>
    /// Adds the poster to the document and creates content of the answer. Returns an empty list when there is no poster.
    /// </summary>
    public List<ContentItem> CreateAnswer(QDocument document)
    {
        if (Poster == null)
        {
            return [];
        }

        var poster = CreatePicture(document, Poster, $"{FileTitle}_poster", TimeSpan.Zero);

        if (!HasTitle || Answers.Count == 0)
        {
            return [poster];
        }

        poster.WaitForFinish = false; // The title is shown together with the poster
        return [poster, new ContentItem { Type = ContentTypes.Text, Value = GetTitle() }];
    }

    /// <summary>
    /// Gets the Russian and the original title: "Рио / RIO".
    /// </summary>
    private string GetTitle()
    {
        var main = Answers[0];
        var other = Answers.FirstOrDefault(answer => FilmTitle.HasCyrillic(answer) != FilmTitle.HasCyrillic(main) && FilmTitle.GetKey(answer) != FilmTitle.GetKey(main));
        return other == null ? main : $"{main} / {other}";
    }

    private static ContentItem CreatePicture(QDocument document, string path, string title, TimeSpan duration)
    {
        // Names must differ not only by letter case: such packages cannot be unpacked on Windows
        var name = FileHelper.GenerateUniqueFileName(
            title + Path.GetExtension(path),
            value => document.Images.Files.Any(file => string.Equals(file.Model.Name, value, StringComparison.OrdinalIgnoreCase)));

        return new ContentItem
        {
            Type = ContentTypes.Image,
            IsRef = true,
            Value = document.Images.AddFile(path, name).Model.Name,
            Placement = ContentPlacements.Screen,
            Duration = duration,
        };
    }
}
