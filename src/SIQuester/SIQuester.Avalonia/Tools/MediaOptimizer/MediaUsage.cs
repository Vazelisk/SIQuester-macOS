using SIPackages;
using SIPackages.Core;

namespace SIQuester.Mac.Tools.MediaOptimizer;

/// <summary>
/// Finds out which media files are used by the package.
/// </summary>
internal sealed class MediaUsage
{
    private readonly HashSet<(string ContentType, string Name)> _used = [];
    private readonly HashSet<(string ContentType, string Name)> _pinned = [];

    public MediaUsage(Package package)
    {
        if (package.LogoItem is { IsRef: true } logo)
        {
            AddReference(ContentTypes.Image, logo.Value, false);
        }

        foreach (var question in package.Rounds.SelectMany(round => round.Themes).SelectMany(theme => theme.Questions))
        {
            AddReferences(question.GetContent(), false);

            // The editor shows scripts of custom questions nowhere, but their files must not be lost
            foreach (var step in question.Script?.Steps ?? [])
            {
                AddReferences(GetContent(step.Parameters), true);
            }
        }
    }

    /// <summary>
    /// Is the file used by any question or as a logo.
    /// </summary>
    public bool IsUsed(string contentType, string name) => _used.Contains((contentType, name));

    /// <summary>
    /// Is there a reference to the file which is not updated by the editor. Such a file cannot be renamed.
    /// </summary>
    public bool IsPinned(string contentType, string name) => _pinned.Contains((contentType, name));

    private void AddReferences(IEnumerable<ContentItem> items, bool isPinned)
    {
        foreach (var item in items)
        {
            if (item.Type != ContentTypes.Text)
            {
                AddReference(item.Type, item.Value, isPinned);
            }
        }
    }

    private void AddReference(string contentType, string name, bool isPinned)
    {
        _used.Add((contentType, name));

        if (isPinned)
        {
            _pinned.Add((contentType, name));
        }

        // Names inside the archive are escaped, and the game finds a file by such a name too. The editor does not know that it is the same file
        var fileName = Uri.UnescapeDataString(name);

        if (fileName != name)
        {
            _used.Add((contentType, fileName));
            _pinned.Add((contentType, fileName));
        }
    }

    private static IEnumerable<ContentItem> GetContent(StepParameters parameters) => parameters.Values.SelectMany(parameter =>
        parameter.ContentValue ?? (parameter.GroupValue != null ? GetContent(parameter.GroupValue) : []));
}
