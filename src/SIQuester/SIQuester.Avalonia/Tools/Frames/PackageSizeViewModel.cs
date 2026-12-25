using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tools.Bulk;
using SIQuester.Mac.Tools.MediaOptimizer;
using SIQuester.Mac.Tools.Validation;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Tools.Frames;

/// <summary>
/// Shows how big the package becomes after films are added.
/// </summary>
internal sealed class PackageSizeViewModel : ToolViewModel
{
    private QDocument? _document;

    /// <summary>
    /// Size of all media files of the package. It is calculated only after a change: there can be hundreds of files.
    /// </summary>
    private long? _length;

    /// <summary>
    /// Size of new pictures and of the whole package.
    /// </summary>
    public string Text { get; private set => Set(ref field, value); } = "";

    /// <summary>
    /// The package will be too big for the game server.
    /// </summary>
    public bool IsTooBig { get; private set => Set(ref field, value); }

    /// <summary>
    /// Selects the package. Must be also called after its changes.
    /// </summary>
    public void SetDocument(QDocument? document) => (_document, _length) = (document, null);

    /// <summary>
    /// Shows the size.
    /// </summary>
    /// <param name="films">Films which are going to be added.</param>
    public void Update(IReadOnlyCollection<FilmViewModel> films)
    {
        if (_document == null || films.Count == 0)
        {
            (Text, IsTooBig) = ("", false);
            return;
        }

        var added = films.Sum(film => film.Length);
        var total = added + (_length ??= GetLength(_document));
        var limit = PackageTotals.GetSizeLimit(_document.Package.HasQualityControl);
        var frames = $"{FrameText.Frames(films.Sum(film => film.Frames.Count))}, {FileSize.Format(added)}";

        IsTooBig = total > limit * 1024L * 1024;

        Text = Loc.T(
            $"{frames}. Пакет станет {FileSize.Format(total)}{(IsTooBig ? $" — больше предела игрового сервера ({limit} МБ)" : "")}",
            $"{frames}. The package will take {FileSize.Format(total)}{(IsTooBig ? $", more than the game server accepts ({limit} MB)" : "")}");
    }

    private static long GetLength(QDocument document) =>
        new[] { document.Images, document.Audio, document.Video, document.Html }.Sum(storage => storage.Files.Sum(file => Math.Max(0, storage.GetLength(file.Model.Name))));
}
