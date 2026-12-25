using SIQuester.Mac.Tools.Bulk;
using SIQuester.Mac.Views;
using SIQuester.ViewModel;
using Resources = SIQuester.Properties.Resources;

namespace SIQuester.Mac.Tools.Replace;

/// <summary>
/// Found fragment with its context.
/// </summary>
public sealed class ReplaceRow : ToolViewModel, IToolRow
{
    /// <summary>
    /// Number of characters shown before and after the fragment.
    /// </summary>
    private const int ContextLength = 60;

    internal TextMatch Match { get; }

    /// <summary>
    /// Identifies the same fragment after the search has been repeated.
    /// </summary>
    internal object Key => (Match.Text.Owner, Match.Text.Title, Match.Source, Match.Start);

    object? IToolRow.Key => Key;

    /// <summary>
    /// Must the fragment be replaced.
    /// </summary>
    public bool IsChecked { get; set => Set(ref field, value); } = true;

    /// <summary>
    /// Title of the package item: "1-й раунд › Тема 1 › 100".
    /// </summary>
    public string Place { get; }

    /// <summary>
    /// Kind of the text: a name, an answer, a comment...
    /// </summary>
    public string Title => Match.Text.Title;

    public string Before { get; }

    public string Fragment { get; }

    public string Replacement { get; }

    public string After { get; }

    internal ReplaceRow(TextMatch match)
    {
        Match = match;
        Place = GetPlace(match.Text.Owner);

        var (start, end) = (match.Start, match.Start + match.Length);
        var before = match.Source[..start];
        var after = match.Source[end..];

        Before = (before.Length > ContextLength ? "…" : "") + ToSingleLine(before.Length > ContextLength ? before[^ContextLength..] : before);
        Fragment = ToSingleLine(match.Source[start..end]);
        Replacement = ToSingleLine(match.Replacement);
        After = ToSingleLine(after.Length > ContextLength ? after[..ContextLength] : after) + (after.Length > ContextLength ? "…" : "");
    }

    /// <summary>
    /// Unlike titles, the context keeps spaces around the fragment.
    /// </summary>
    private static string ToSingleLine(string text) => text.ReplaceLineEndings(" ");

    /// <summary>
    /// Gets titles of the item and its owners without the package.
    /// </summary>
    private static string GetPlace(IItemViewModel item)
    {
        var titles = new List<string>();

        for (var node = item; node is { Owner: { } owner }; node = owner)
        {
            titles.Insert(0, ToSingleLine(DocumentNodes.GetTitle(node)));
        }

        return titles.Count > 0 ? string.Join(" › ", titles) : Resources.Package;
    }

    public override string ToString() => RowText.Join($"{Before}{Fragment}{After}", Title, Place, RowText.GetState(IsChecked));
}
