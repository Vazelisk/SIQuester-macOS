using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tools.Wizards;

namespace SIQuester.Mac.Tools.Frames;

/// <summary>
/// Operations which change many films at once. Every one of them can be reverted.
/// </summary>
/// <param name="films">All films.</param>
/// <param name="queue">Takes frames in background.</param>
/// <param name="lastOperation">Reverts the last operation.</param>
/// <param name="show">Shows a message to the user.</param>
internal sealed class FilmBatch(IReadOnlyList<FilmViewModel> films, FilmQueueViewModel queue, LastOperation lastOperation, Action<string> show)
{
    /// <summary>
    /// Takes other frames of films which are not added yet.
    /// </summary>
    public void SelectFrames()
    {
        var old = films.Where(film => film.State is FilmState.Ready or FilmState.Failed).Select(film => (Film: film, Frames: film.Frames.ToArray())).ToArray();
        queue.Repeat(old.Select(item => item.Film));

        if (old.All(item => item.Frames.Length == 0))
        {
            return;
        }

        show(Loc.T("Кадры выбираются заново", "Frames are being selected again"));

        lastOperation.Set(() =>
        {
            queue.Stop();

            foreach (var (film, frames) in old)
            {
                film.RestoreFrames(frames);
            }

            show(Loc.T("Прежние кадры возвращены", "Previous frames have been returned"));
        });
    }

    /// <summary>
    /// Sets answers from a list: a line for every film. Cells of a spreadsheet become several answers.
    /// </summary>
    public void SetTitles(string text)
    {
        var lines = AnswerList.Parse(text).Lines.Select(line => line.Answers).Where(answers => answers.Count > 0).ToArray();
        FilmViewModel[] changed = [.. films.Where(film => !film.IsAdded)];

        if (lines.Length == 0 || changed.Length == 0)
        {
            show(Loc.T("В буфере обмена нет списка названий", "There is no list of titles in the clipboard"));
            return;
        }

        var indexes = FilmTitle.Match([.. changed.Select(film => film.FileTitles)], lines);
        var foundCount = indexes.Count(index => index >= 0);

        // Names of files have nothing in common with titles, but there is a line for every film
        var isByOrder = foundCount * 2 < changed.Length && lines.Length == changed.Length;

        show(isByOrder
            ? Loc.T($"Названия вставлены по порядку: {changed.Length}", $"Titles are set by order: {changed.Length}")
            : Loc.T(
                $"Названия найдены для {foundCount} из {changed.Length}: сравнивались имена файлов",
                $"Titles are found for {foundCount} of {changed.Length}: they have been compared with file names"));

        Change(
            changed,
            isByOrder ? [.. Enumerable.Range(0, changed.Length)] : indexes,
            film => film.Answers,
            (film, answers) => film.SetAnswers(answers),
            lines,
            Loc.T("Прежние названия возвращены", "Previous titles have been returned"));
    }

    /// <summary>
    /// Distributes posters over films by their names.
    /// </summary>
    public void SetPosters(IReadOnlyList<string> pictures)
    {
        var indexes = FilmTitle.Match(
            [.. films.Select(film => (IReadOnlyList<string>)[.. film.Answers, .. film.FileTitles])],
            [.. pictures.Select(path => FilmTitle.Parse(PosterFinder.GetTitle(path)))]);

        var count = indexes.Count(index => index >= 0);
        var unusedNames = pictures.Where((_, index) => !indexes.Contains(index)).Select(Path.GetFileName).ToArray();

        show(count == 0
            ? Loc.T("Постеры не подошли: имя картинки должно совпадать с названием фильма", "Posters do not fit: the name of a picture must be equal to the title of a film")
            : Loc.T($"Постеры добавлены: {count} из {pictures.Count}", $"Posters are added: {count} of {pictures.Count}")
                + (unusedNames.Length > 0 ? $". {Loc.T("Не подошли", "Do not fit")}: {WizardText.Join(unusedNames, 3)}" : ""));

        Change(
            films,
            indexes,
            film => film.Poster,
            (film, poster) => film.Poster = poster,
            pictures,
            Loc.T("Прежние постеры возвращены", "Previous posters have been returned"));
    }

    /// <summary>
    /// Sets a value of every film.
    /// </summary>
    /// <param name="changed">Films.</param>
    /// <param name="indexes">Indexes of values for every film. A negative index means that there is no value.</param>
    /// <param name="get">Gets the current value.</param>
    /// <param name="set">Sets the value.</param>
    /// <param name="values">New values.</param>
    /// <param name="undoneText">Message which is shown after reverting.</param>
    private void Change<T>(IReadOnlyList<FilmViewModel> changed, int[] indexes, Func<FilmViewModel, T> get, Action<FilmViewModel, T> set, IReadOnlyList<T> values, string undoneText)
    {
        var changes = changed.Zip(indexes).Where(item => item.Second >= 0).Select(item => (Film: item.First, Old: get(item.First), New: values[item.Second])).ToArray();

        if (changes.Length == 0)
        {
            return;
        }

        foreach (var change in changes)
        {
            set(change.Film, change.New);
        }

        lastOperation.Set(() =>
        {
            foreach (var change in changes)
            {
                set(change.Film, change.Old);
            }

            show(undoneText);
        });
    }
}
