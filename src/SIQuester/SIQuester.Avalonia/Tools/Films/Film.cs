namespace SIQuester.Mac.Tools.Films;

/// <summary>
/// Film, cartoon or series found in the directory.
/// </summary>
internal sealed record Film
{
    /// <summary>
    /// Title in the language of the package.
    /// </summary>
    public string? LocalTitle { get; init; }

    /// <summary>
    /// Title under which the film was shown in its own country. Null if players cannot type it: for example, it is Japanese.
    /// </summary>
    public string? OriginalTitle { get; init; }

    public string? EnglishTitle { get; init; }

    /// <summary>
    /// Less known titles. There are strange ones among them: "ГП 5", "Рио 3D".
    /// </summary>
    public IReadOnlyList<string> OtherTitles { get; init; } = [];

    /// <summary>
    /// Has the film been made in the language of the package. Nobody will answer with its English title.
    /// </summary>
    public bool IsNative { get; init; }

    /// <summary>
    /// Year of the first show.
    /// </summary>
    public int? Year { get; init; }

    /// <summary>
    /// Short description: "фильм Джорджа Лукаса (1977)".
    /// </summary>
    public string? Description { get; init; }

    /// <summary>
    /// Number of encyclopedia articles about the film in different languages.
    /// </summary>
    public int Popularity { get; init; }

    /// <summary>
    /// Main title.
    /// </summary>
    public string Title => LocalTitle ?? OriginalTitle ?? EnglishTitle ?? OtherTitles.FirstOrDefault() ?? "";

    /// <summary>
    /// All titles. The most useful answers are the first.
    /// </summary>
    public IEnumerable<string> AllTitles => new[] { LocalTitle, OriginalTitle, EnglishTitle }.OfType<string>().Concat(OtherTitles);
}

/// <summary>
/// Finds films by their titles.
/// </summary>
internal interface IFilmDirectory
{
    /// <summary>
    /// Finds films with a similar title. The most suitable one is the first.
    /// </summary>
    /// <param name="title">Title in any language.</param>
    /// <param name="year">Year which distinguishes films with the same title or null.</param>
    /// <param name="language">Language of the package: "ru".</param>
    /// <param name="cancellationToken">Cancels the search.</param>
    /// <exception cref="FilmDirectoryException">The directory is not available.</exception>
    Task<IReadOnlyList<Film>> FindAsync(string title, int? year, string language, CancellationToken cancellationToken);
}

/// <summary>
/// The directory is not available. The message is shown to the user.
/// </summary>
internal sealed class FilmDirectoryException(string message, Exception? innerException = null) : Exception(message, innerException);
