using SIQuester.Mac.Views.Tree;
using SIQuester.ViewModel;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;

namespace SIQuester.Mac.Views;

/// <summary>
/// Remembers all nodes of a package in order to find the place changed by undo or redo.
/// </summary>
internal sealed partial class DocumentStates
{
    private static readonly XmlWriterSettings Settings = new() { CheckCharacters = false, OmitXmlDeclaration = true };

    private readonly Dictionary<IItemViewModel, (string Content, IItemViewModel[] Children)> _states = [];

    public DocumentStates(PackageViewModel package) => Remember(package);

    private void Remember(IItemViewModel node)
    {
        var children = GetChildren(node);
        _states[node] = (GetContent(node), children);
        Array.ForEach(children, Remember);
    }

    /// <summary>
    /// Finds the first node which differs from the remembered one. The place of a removed node is represented by its neighbour or its owner.
    /// </summary>
    /// <returns>
    /// The node, and is its change hidden: tiles show only names and prices, so a corrected answer is not visible there.
    /// </returns>
    public (IItemViewModel Node, bool IsHidden)? FindChange(IItemViewModel node)
    {
        if (!_states.TryGetValue(node, out var state))
        {
            return (node, false);
        }

        var children = GetChildren(node);

        for (var i = 0; i < Math.Max(children.Length, state.Children.Length); i++)
        {
            if (children.ElementAtOrDefault(i) is var child && child != state.Children.ElementAtOrDefault(i))
            {
                return (child ?? children.LastOrDefault() ?? node, false);
            }
        }

        if (children.Select(FindChange).FirstOrDefault(change => change != null) is { } change)
        {
            return change;
        }

        var content = GetContent(node);

        if (content == state.Content)
        {
            return null;
        }

        var title = node is QuestionViewModel ? Price() : Name();
        return (node, title.Replace(content, "", 1) != title.Replace(state.Content, "", 1));
    }

    /// <summary>
    /// Moving inserts a copy and removes the original. Undo returns the original and removes the copy which is still active.
    /// Finds the node which has appeared instead of the active one.
    /// </summary>
    public IItemViewModel? FindReplacement(PackageViewModel package, IItemViewModel lost)
    {
        if (!_states.TryGetValue(lost, out var state))
        {
            return null;
        }

        var nodes = Enumerate(package).Where(node => node.GetType() == lost.GetType() && !_states.ContainsKey(node)).ToArray();

        // Prices belong to places, so they can be different
        var content = Price().Replace(state.Content, "");
        return nodes.FirstOrDefault(node => Price().Replace(GetContent(node), "") == content) ?? nodes.FirstOrDefault() ?? FindOriginal(lost, content);
    }

    /// <summary>
    /// A duplicate has been removed: the user goes on with the node it has been made of, which stands right before it.
    /// </summary>
    private IItemViewModel? FindOriginal(IItemViewModel duplicate, string content)
    {
        var siblings = _states.Values.Select(state => state.Children).FirstOrDefault(children => children.Contains(duplicate));
        var index = siblings == null ? -1 : Array.IndexOf(siblings, duplicate);

        return index > 0 && Price().Replace(_states[siblings![index - 1]].Content, "") == content ? siblings[index - 1] : null;
    }

    private static IEnumerable<IItemViewModel> Enumerate(IItemViewModel node) => GetChildren(node).SelectMany(Enumerate).Prepend(node);

    private static IItemViewModel[] GetChildren(IItemViewModel node) => [.. NodeCommands.GetChildren(node)?.Cast<IItemViewModel>() ?? []];

    private static string GetContent(IItemViewModel node)
    {
        var content = new StringBuilder();

        using (var writer = XmlWriter.Create(content, Settings))
        {
            node.GetModel().WriteXml(writer);
        }

        return content.ToString();
    }

    [GeneratedRegex(@" price=""[^""]*""")]
    private static partial Regex Price();

    [GeneratedRegex(@" name=""[^""]*""")]
    private static partial Regex Name();
}
