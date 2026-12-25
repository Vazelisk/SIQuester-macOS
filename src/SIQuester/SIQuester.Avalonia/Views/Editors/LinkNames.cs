using SIQuester.Mac.Views.Sidebar;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Views.Editors;

/// <summary>
/// Shows links to authors and sources of the package.
/// </summary>
/// <remarks>
/// A link is a text "@id" or "@id#clarification", for example "@7f3#, page 15". The game and exported documents join the title and the clarification as they are.
/// </remarks>
internal static class LinkNames
{
    /// <summary>
    /// Gets a title of the link. Returns null for usual texts and for links to removed entries.
    /// </summary>
    /// <param name="links">Authors or sources of an item.</param>
    /// <param name="text">Text of the item.</param>
    /// <param name="useBrackets">Puts the title into brackets, so a link differs from a usual text.</param>
    public static string? Resolve(LinksViewModel links, string text, bool useBrackets = true)
    {
        if (LinkUsage.GetId(text, out var tail) is not { } id || links.OwnerDocument is not { Document: var document })
        {
            return null;
        }

        var title = links is AuthorsViewModel
            ? document.Authors.FirstOrDefault(author => author.Id == id)?.ToString()
            : document.Sources.FirstOrDefault(source => source.Id == id)?.ToString();

        if (title == null)
        {
            return null;
        }

        return useBrackets ? $"({title}){tail}" : title + tail;
    }

    /// <summary>
    /// Changes the clarification of the link: a page, a chapter. An empty text removes it.
    /// </summary>
    public static string Clarify(string link, string text)
    {
        var id = LinkUsage.GetId(link, out _);
        text = text.Trim();

        if (text.Length == 0)
        {
            return $"@{id}";
        }

        // The title and the clarification must not look like a single word
        return char.IsLetterOrDigit(text[0]) ? $"@{id}#, {text}" : $"@{id}#{text}";
    }

    /// <summary>
    /// Gets entries of the global list.
    /// </summary>
    public static IReadOnlyList<object> GetEntries(LinksViewModel links) => links.OwnerDocument switch
    {
        null => [],
        var document when links is AuthorsViewModel => [.. document.Authors.Collection],
        var document => [.. document.Sources.Collection]
    };
}
