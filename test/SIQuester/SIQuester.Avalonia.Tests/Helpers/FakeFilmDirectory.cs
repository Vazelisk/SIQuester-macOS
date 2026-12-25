using SIQuester.Mac.Tools.Films;
using SIQuester.Mac.Tools.Frames;

namespace SIQuester.Mac.Tests.Helpers;

/// <summary>
/// Imitates the online directory of films.
/// </summary>
internal sealed class FakeFilmDirectory : IFilmDirectory
{
    public static Film Fly { get; } = new() { LocalTitle = "Муха", OriginalTitle = "The Fly", EnglishTitle = "The Fly", Year = 1986, Description = "фильм Дэвида Кроненберга", Popularity = 47 };

    public static Film OldFly { get; } = new() { LocalTitle = "Муха", OriginalTitle = "The Fly", EnglishTitle = "The Fly", Year = 1958, Description = "фильм Курта Ньюманна", Popularity = 35 };

    /// <summary>
    /// The second Russian title and the original one which nobody can type.
    /// </summary>
    public static Film Totoro { get; } = new() { LocalTitle = "Мой сосед Тоторо", OtherTitles = ["Наш сосед Тоторо", "Тоторо 3D"], EnglishTitle = "My Neighbor Totoro", Year = 1988, Description = "аниме Хаяо Миядзаки", Popularity = 60 };

    public static Film Leviathan { get; } = new() { LocalTitle = "Левиафан", OriginalTitle = "Левиафан", EnglishTitle = "Leviathan", IsNative = true, Year = 2014, Popularity = 35 };

    public List<Film> Films { get; } = [Fly, OldFly, Totoro, Leviathan];

    /// <summary>
    /// Requests in the order of sending.
    /// </summary>
    public List<(string Title, int? Year, string Language)> Requests { get; } = [];

    /// <summary>
    /// Error returned instead of films.
    /// </summary>
    public string? Error { get; set; }

    /// <summary>
    /// Answers are not returned until the task is finished.
    /// </summary>
    public Task Gate { get; set; } = Task.CompletedTask;

    public async Task<IReadOnlyList<Film>> FindAsync(string title, int? year, string language, CancellationToken cancellationToken)
    {
        Requests.Add((title, year, language));
        await Gate.WaitAsync(cancellationToken);
        await Task.Delay(10, cancellationToken);

        if (Error != null)
        {
            throw new FilmDirectoryException(Error);
        }

        var key = FilmTitle.GetKey(title);

        return
        [
            .. Films
                .Where(film => film.AllTitles.Any(item => FilmTitle.GetKey(item).Contains(key)))
                .OrderByDescending(film => film.Year == year)
        ];
    }
}
