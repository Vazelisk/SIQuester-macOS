using SIQuester.Mac.Services.Editing;
using SIQuester.ViewModel;
using System.Runtime.CompilerServices;

namespace SIQuester.Mac.Views.Flat;

/// <summary>
/// Finds a node to select when the selected one is not in the package any more: it was added or moved, and this has been undone.
/// Without it the editors would show a removed question and everything typed there would be lost.
/// </summary>
internal sealed class NodeTracker
{
    // A moved item is a copy of the original one, so the selection must follow from one to another in both directions
    private readonly ConditionalWeakTable<IItemViewModel, IItemViewModel> _originals = [];
    private readonly ConditionalWeakTable<IItemViewModel, IItemViewModel> _copies = [];

    private readonly List<(IItemViewModel Owner, int Index)> _path = [];

    /// <summary>
    /// Is the node a part of the document.
    /// </summary>
    public static bool IsAlive(QDocument document, IItemViewModel node) => PackageItemMover.GetDocument(node) == document;

    /// <summary>
    /// Registers a moved node.
    /// </summary>
    public void AddMove(IItemViewModel original, IItemViewModel copy)
    {
        _copies.AddOrUpdate(original, copy);
        _originals.AddOrUpdate(copy, original);
    }

    /// <summary>
    /// Remembers the position of the selected node.
    /// </summary>
    public void Remember(IItemViewModel node)
    {
        _path.Clear();

        for (; node.Owner is { } owner; node = owner)
        {
            _path.Add((owner, GetIndex(owner, node)));
        }
    }

    /// <summary>
    /// Finds a replacement for the removed node.
    /// </summary>
    public IItemViewModel FindReplacement(QDocument document, IItemViewModel node) =>
        Follow(document, node, _originals) ?? Follow(document, node, _copies) ?? FindNeighbour(document);

    private static IItemViewModel? Follow(QDocument document, IItemViewModel node, ConditionalWeakTable<IItemViewModel, IItemViewModel> links)
    {
        while (links.TryGetValue(node, out var next))
        {
            if (IsAlive(document, next))
            {
                return next;
            }

            node = next;
        }

        return null;
    }

    private IItemViewModel FindNeighbour(QDocument document)
    {
        foreach (var (owner, index) in _path)
        {
            if (IsAlive(document, owner))
            {
                return DocumentNodes.GetChildren(owner) is { Count: > 0 } children ? children[Math.Min(index, children.Count - 1)] : owner;
            }
        }

        return document.Package;
    }

    private static int GetIndex(IItemViewModel owner, IItemViewModel node) => Math.Max(0, DocumentNodes.GetChildren(owner).ToList().IndexOf(node));
}
