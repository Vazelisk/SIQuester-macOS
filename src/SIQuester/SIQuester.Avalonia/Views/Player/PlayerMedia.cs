using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Services;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Views.Player;

/// <summary>
/// Finds media files used by a question.
/// </summary>
internal sealed class PlayerMedia(QDocument document, Question question)
{
    /// <summary>
    /// Gets the path of a file or an external link. Returns null when the package has no such file.
    /// </summary>
    public string? TryGetPath(ContentItem item)
    {
        if (!item.IsRef)
        {
            return item.Value;
        }

        try
        {
            return document.TryGetCollectionByMediaType(item.Type)?.Wrap(item.Value).Uri is { } path && File.Exists(path) ? path : null;
        }
        catch (Exception exc) when (exc is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            FileLog.Write("Warning", nameof(PlayerMedia), exc.Message);
            return null;
        }
    }

    /// <summary>
    /// Gets the name which the file has in the package: files are unpacked under temporary names.
    /// </summary>
    public string GetName(string path) =>
        question.GetContent().FirstOrDefault(item => item is { IsRef: true, Type: not ContentTypes.Text } && TryGetPath(item) == path)?.Value ?? Path.GetFileName(path);

    /// <summary>
    /// Web sites which are used by links of the question.
    /// </summary>
    public IReadOnlyList<string> ExternalOrigins { get; } =
    [
        .. question.GetContent()
            .Where(item => item is { IsRef: false, Type: not ContentTypes.Text })
            .Select(item => Uri.TryCreate(item.Value, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" ? GetOrigin(uri) : null)
            .OfType<string>()
            .Distinct()
    ];

    /// <summary>
    /// Does the question contain web pages.
    /// </summary>
    public bool HasHtml { get; } = question.GetContent().Any(item => item.Type == ContentTypes.Html);

    /// <summary>
    /// Does the question contain audio or video.
    /// </summary>
    public bool HasSound { get; } = question.GetContent().Any(item => item.Type is ContentTypes.Audio or ContentTypes.Video);

    /// <summary>
    /// Gets the scheme, the host and the port of the address.
    /// </summary>
    public static string GetOrigin(Uri uri) => $"{uri.Scheme}://{uri.IdnHost}{(uri.IsDefaultPort ? "" : $":{uri.Port}")}";

    /// <summary>
    /// Unpacks files in advance, so that they are shown without a delay.
    /// </summary>
    public Task PreloadAsync()
    {
        var items = question.GetContent().Where(item => item is { IsRef: true, Type: not ContentTypes.Text }).ToArray();

        return Task.Run(() =>
        {
            foreach (var item in items)
            {
                TryGetPath(item);
            }
        });
    }
}
