using SIQuester.Mac.Helpers;

namespace SIQuester.Mac.Tools.Bulk;

/// <summary>
/// Creates descriptions of list rows: VoiceOver reads them instead of separate columns.
/// </summary>
internal static class RowText
{
    /// <summary>
    /// Joins values of columns.
    /// </summary>
    public static string Join(params IEnumerable<string?> columns) => string.Join(", ", columns.Where(column => !string.IsNullOrEmpty(column)));

    /// <summary>
    /// Describes the check box of the row.
    /// </summary>
    public static string GetState(bool? isChecked) => isChecked switch
    {
        true => Loc.T("отмечено", "selected"),
        false => Loc.T("не отмечено", "not selected"),
        null => Loc.T("отмечено частично", "partly selected")
    };
}
