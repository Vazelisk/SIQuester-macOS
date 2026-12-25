using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tools.Bulk;

namespace SIQuester.Mac.Tools.Frames;

/// <summary>
/// Tells how many films are ready, added or have problems.
/// </summary>
internal sealed class FilmSummaryViewModel(IReadOnlyCollection<FilmViewModel> films) : ToolViewModel
{
    /// <summary>
    /// Number of films in every state.
    /// </summary>
    public string Text { get; private set => Set(ref field, value); } = "";

    /// <summary>
    /// Text of the button which opens failed films again. Empty if there are none.
    /// </summary>
    public string RetryText { get; private set => Set(ref field, value); } = "";

    /// <summary>
    /// Some films need another program.
    /// </summary>
    public bool NeedsEngine { get; private set => Set(ref field, value); }

    /// <summary>
    /// Explains which films cannot be opened.
    /// </summary>
    public string EngineText { get; private set => Set(ref field, value); } = "";

    /// <summary>
    /// Must be called after every change of films.
    /// </summary>
    public void Update()
    {
        var parts = new List<string> { FrameText.Films(films.Count) };

        if (films.Count(film => film.CanBeAdded) is > 0 and var readyCount)
        {
            parts.Add($"{Loc.T("готово", "ready")}: {readyCount}");
        }

        if (films.Count(film => film.IsAdded) is > 0 and var addedCount)
        {
            parts.Add($"{Loc.T("добавлено", "added")}: {addedCount}");
        }

        Text = string.Join(" · ", parts);

        var errorCount = films.Count(film => film.HasError);
        RetryText = errorCount == 0 ? "" : $"{Loc.T("Повторить для неоткрывшихся", "Try failed films again")}: {errorCount}";

        var problemCount = films.Count(film => film.HasError && film.NeedsEngine);
        NeedsEngine = problemCount > 0;
        EngineText = $"{Loc.T("Система не открывает", "The system cannot open")} {FrameText.Films(problemCount)}. {Loc.T("Поможет бесплатная программа ffmpeg", "The free program ffmpeg can help")}";
    }
}
