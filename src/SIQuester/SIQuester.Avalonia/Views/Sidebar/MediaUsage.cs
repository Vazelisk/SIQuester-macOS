using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Tools.Validation;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Views.Sidebar;

/// <summary>
/// Place where a media file is used.
/// </summary>
/// <param name="Node">Question, or the package when the file is its logo.</param>
/// <param name="Item">Content item of the question.</param>
internal sealed record MediaUsagePlace(IItemViewModel Node, ContentItemViewModel? Item);

/// <summary>
/// Finds places where media files of the package are used.
/// </summary>
internal sealed class MediaUsage
{
    private readonly Dictionary<(string ContentType, string Name), List<MediaUsagePlace>> _places = [];

    private MediaUsage() { }

    /// <summary>
    /// Collects usage of all files. A single pass is much faster than a separate search for every file.
    /// </summary>
    public static MediaUsage Collect(QDocument document)
    {
        var usage = new MediaUsage();

        if (document.Package.Model.LogoItem is { IsRef: true } logo)
        {
            usage.Add(ContentTypes.Image, logo.Value, new MediaUsagePlace(document.Package, null));
        }

        foreach (var question in DocumentNodes.GetAll(document).OfType<QuestionViewModel>())
        {
            foreach (var item in question.GetContent())
            {
                if (item.Model.IsRef && item.Model.Type != ContentTypes.Text)
                {
                    usage.Add(item.Model.Type, item.Model.Value, new MediaUsagePlace(question, item));
                }
            }

            foreach (var item in question.Model.GetScriptContent())
            {
                if (item.IsRef && item.Type != ContentTypes.Text)
                {
                    usage.Add(item.Type, item.Value, new MediaUsagePlace(question, null));
                }
            }
        }

        return usage;
    }

    private void Add(string contentType, string name, MediaUsagePlace place)
    {
        if (!_places.TryGetValue((contentType, name), out var places))
        {
            _places[(contentType, name)] = places = [];
        }

        places.Add(place);
    }

    /// <summary>
    /// Gets places where the file is used.
    /// </summary>
    public IReadOnlyList<MediaUsagePlace> Get(MediaItemViewModel file) =>
        _places.GetValueOrDefault((CollectionNames.TryGetContentType(file.Type) ?? file.Type, file.Name)) ?? [];

    /// <summary>
    /// Selects the next place after the active one. Repeated calls show all places one by one.
    /// </summary>
    public static void NavigateNext(QDocument document, IReadOnlyList<MediaUsagePlace> places)
    {
        if (places.Count == 0)
        {
            return;
        }

        var current = -1;

        for (var i = 0; i < places.Count; i++)
        {
            if (places[i].Node == document.ActiveNode && (places[i].Item == null || places[i].Item!.Owner?.CurrentItem == places[i].Item))
            {
                current = i;
            }
        }

        var place = places[(current + 1) % places.Count];
        DocumentNavigator.GetNavigation(document, (object?)place.Item ?? place.Node)?.Invoke();
    }
}
