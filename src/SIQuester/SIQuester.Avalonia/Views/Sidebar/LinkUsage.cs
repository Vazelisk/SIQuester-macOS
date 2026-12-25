using SIPackages.Core;
using SIQuester.Mac.Helpers;
using SIQuester.ViewModel;
using System.ComponentModel;

namespace SIQuester.Mac.Views.Sidebar;

/// <summary>
/// Finds nodes which refer to authors and sources of the package directory. A reference has a format of "@id" or "@id#clarification".
/// </summary>
internal static class LinkUsage
{
    /// <summary>
    /// Gets an identifier from a link or null if the text is not a link.
    /// </summary>
    public static string? GetId(string text, out string tail)
    {
        tail = "";

        if (text.Length < 2 || text[0] != '@')
        {
            return null;
        }

        var tailIndex = text.IndexOf('#');

        if (tailIndex == -1)
        {
            return text[1..];
        }

        tail = text[(tailIndex + 1)..];
        return text[1..tailIndex];
    }

    /// <summary>
    /// Gets authors or sources of the node.
    /// </summary>
    public static LinksViewModel GetLinks(IItemViewModel node, bool isAuthors) => isAuthors ? node.Info.Authors : node.Info.Sources;

    /// <summary>
    /// Collects nodes by identifiers of authors or sources.
    /// </summary>
    public static ILookup<string, IItemViewModel> Collect(QDocument document, bool isAuthors) =>
        DocumentNodes.GetAll(document)
            .SelectMany(node => GetLinks(node, isAuthors).Select(text => (Id: GetId(text, out _), Node: node)))
            .Where(link => link.Id != null)
            .ToLookup(link => link.Id!, link => link.Node);
}

/// <summary>
/// Card of an author or a source.
/// </summary>
public sealed class TextsCard(IdOwner entry) : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>
    /// Author or source.
    /// </summary>
    public IdOwner Entry { get; } = entry;

    /// <summary>
    /// Nodes which refer to the entry.
    /// </summary>
    public IReadOnlyList<IItemViewModel> Places { get; private set; } = [];

    public bool IsUsed => Places.Count > 0;

    public string UsageText => Places.Count switch
    {
        0 => Loc.T("Не используется", "Not used"),
        1 => DocumentNodes.GetPath(Places[0]),
        var count => DocumentNodes.GetUsageText(count)
    };

    internal void Update(ILookup<string, IItemViewModel> usage)
    {
        IItemViewModel[] places = [.. usage[Entry.Id]];

        if (!places.SequenceEqual(Places))
        {
            Places = places;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsUsed)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(UsageText)));
        }
    }

    /// <summary>
    /// Selects the next node after the active one. Repeated calls show all nodes one by one.
    /// </summary>
    internal void NavigateNext(QDocument document)
    {
        if (Places.Count > 0)
        {
            var index = Places.TakeWhile(place => place != document.ActiveNode).Count();
            document.Navigate.Execute(Places[index + 1 < Places.Count ? index + 1 : 0]);
        }
    }
}
