using SIQuester.ViewModel;
using SIQuester.ViewModel.Helpers;
using System.Text.RegularExpressions;

namespace SIQuester.Mac.Tools.Bulk;

/// <summary>
/// Defines additional information of a package item.
/// </summary>
internal enum InfoField
{
    Authors,
    Sources,
    Comments,
    ShowmanComments
}

/// <summary>
/// Defines what must be done with the information.
/// </summary>
internal enum InfoAction
{
    Add,
    Replace,
    Clear
}

/// <summary>
/// Defines package items which own the information.
/// </summary>
internal enum InfoTarget
{
    Questions,
    Themes,
    Rounds
}

/// <summary>
/// Adds, replaces or clears authors, sources and comments.
/// </summary>
/// <param name="Field">Changed list or text.</param>
/// <param name="Action">What to do with the previous value.</param>
/// <param name="Target">Changed items.</param>
/// <param name="Text">New value. Several authors or sources are separated by a semicolon.</param>
internal sealed partial record InfoOperation(InfoField Field, InfoAction Action, InfoTarget Target, string Text = "") : BulkOperation
{
    public override BulkStage Stage => BulkStage.Info;

    public override void Apply(BulkSelection selection, BulkNotes notes)
    {
        IEnumerable<IItemViewModel> items = Target switch
        {
            InfoTarget.Questions => selection.Questions,
            InfoTarget.Themes => selection.Themes,
            _ => selection.Rounds
        };

        foreach (var item in items)
        {
            switch (Field)
            {
                case InfoField.Authors:
                    ChangeList(item.Info.Authors);
                    break;

                case InfoField.Sources:
                    ChangeList(item.Info.Sources);
                    break;

                case InfoField.Comments:
                    item.Info.Comments.Text = ChangeText(item.Info.Comments.Text);
                    break;

                case InfoField.ShowmanComments:
                    var comments = item.Info.ShowmanComments;
                    var text = ChangeText(comments.Text);

                    if (text != comments.Text)
                    {
                        comments.Text = text;
                    }

                    break;
            }
        }
    }

    private void ChangeList(ItemsViewModel<string> list)
    {
        var values = Action == InfoAction.Clear ? [] : SplitValues(Text);

        if (Action != InfoAction.Add)
        {
            if (!list.SequenceEqual(values))
            {
                list.ClearOneByOne();

                foreach (var value in values)
                {
                    list.Add(value);
                }
            }

            return;
        }

        foreach (var value in values.Where(value => !list.Contains(value)))
        {
            // An empty item is a field which has not been filled yet
            var emptyIndex = list.IndexOf("");

            if (emptyIndex > -1)
            {
                list[emptyIndex] = value;
            }
            else
            {
                list.Add(value);
            }
        }
    }

    private string ChangeText(string text) => Action switch
    {
        InfoAction.Clear => "",
        InfoAction.Replace => Text,
        _ => string.IsNullOrWhiteSpace(text)
            ? Text
            : text.Split('\n').Any(line => line.Trim() == Text.Trim()) ? text : $"{text.TrimEnd()}\n{Text}"
    };

    /// <summary>
    /// Splits the typed text to values. A semicolon inside an address is not a separator because there is no space after it.
    /// </summary>
    internal static string[] SplitValues(string text) =>
        [.. SeparatorRegex().Split(text).Select(value => value.Trim()).Where(value => value.Length > 0).Distinct()];

    [GeneratedRegex(@";\s+|;$|[\r\n]+")]
    private static partial Regex SeparatorRegex();
}
